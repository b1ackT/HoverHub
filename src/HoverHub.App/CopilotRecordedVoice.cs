using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;
public partial class MainWindow
{
    private RecordedVoicePack? recordedVoicePack;
    private string copilotPlaybackBackend="none";
    private string copilotRecordingError="";
    private void InitializeRecordedVoice(StackPanel parent)
    {
        recordedVoicePack=RecordedVoicePack.Load(Path.Combine(AppContext.BaseDirectory,"Assets","VoicePacks","bm-george"));
        if(preferences.CopilotAudioMode is not("recordings-first" or "recordings-only" or "system-tts"))preferences.CopilotAudioMode="recordings-first";
        var body=new StackPanel();body.Children.Add(new TextBlock{Text=$"沉稳英式男声 · George：{recordedVoicePack.Count} 段固定音频。游戏中只播放 WAV，不运行语音模型。动态数值／云端对话可回退系统 TTS；严格录音模式则只显示没有对应录音的文本。",TextWrapping=TextWrapping.Wrap});
        var modes=new[]{new{Id="recordings-first",Name="优先固定录音，动态内容回退 TTS"},new{Id="recordings-only",Name="只用录音；其他内容仅显示文字"},new{Id="system-tts",Name="全部使用系统 TTS"}};
        var mode=new ComboBox{ItemsSource=modes,DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=preferences.CopilotAudioMode,Margin=new Thickness(0,6,0,6)};mode.SelectionChanged+=(_,_)=>{preferences.CopilotAudioMode=mode.SelectedValue as string??"recordings-first";preferences.Save();};body.Children.Add(mode);
        var message=new TextBlock{TextWrapping=TextWrapping.Wrap};var preview=new Button{Content="试听沉稳男声：Let's hunt some wild dogs."};preview.Click+=(_,_)=>
        {if(!preferences.CopilotEnabled){message.Text="请先开启本地僚机。";return;}var cue=voiceBank.Create("combat.engaging","en-US",DateTimeOffset.UtcNow,true)!;copilotQueue.Submit(cue with{Text="Let's hunt some wild dogs.",Caption="音色试听 · Let's hunt some wild dogs.",PlayerRequest=true,RequiresTelemetry=false,Channel="speech-test",Contextual=false});message.Text="试听已提交到统一语音队列。";};body.Children.Add(preview);
        var voices=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Name",Margin=new Thickness(0,6,0,6)};body.Children.Add(voices);
        var refresh=new Button{Content="读取系统备用音色（优先选沉稳男声）"};refresh.Click+=async(_,_)=>
        {try{if(copilotSpeech is ICopilotVoiceOptions options){var items=await Task.Run(options.GetVoices);voices.ItemsSource=items;voices.SelectedValue=preferences.CopilotSystemVoice;message.Text="备用系统音色仅用于 TTS 回退；录音音色保持 George。";}}catch(Exception ex)when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException){message.Text=ex.Message;}};body.Children.Add(refresh);
        voices.SelectionChanged+=(_,_)=>{if(voices.SelectedValue is string name){preferences.CopilotSystemVoice=name;preferences.Save();}};
        body.Children.Add(new TextBlock{Text="系统备用语速（−4…2）"});var rate=new Slider{Minimum=-4,Maximum=2,TickFrequency=1,IsSnapToTickEnabled=true,Value=Math.Clamp(preferences.CopilotSpeechRate,-4,2)};rate.ValueChanged+=(_,_)=>{preferences.CopilotSpeechRate=(int)rate.Value;preferences.Save();};body.Children.Add(rate);body.Children.Add(message);
        if(recordedVoicePack.Error.Length>0)body.Children.Add(new TextBlock{Text=recordedVoicePack.Error,TextWrapping=TextWrapping.Wrap});
        parent.Children.Add(new Expander{Header="播报声音 · 固定录音／备用音色",Content=body,Margin=new Thickness(0,6,0,6)});
        router.Register("copilot.audio.status","录音包／语音后端状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"播报声音",new{mode=preferences.CopilotAudioMode,pack=recordedVoicePack.Name,clips=recordedVoicePack.Count,packError=recordedVoicePack.Error,playbackError=copilotRecordingError,backend=copilotPlaybackBackend,systemVoice=preferences.CopilotSystemVoice,rate=preferences.CopilotSpeechRate}),ct));
        router.Register("copilot.audio.mode","选择录音／TTS 回退策略",(r,ct)=>OnUi(r,()=>{string? value=r.String("value");if(value is not("recordings-first" or "recordings-only" or "system-tts"))return CommandResult.Fail(r,"invalid_arguments","value 为 recordings-first / recordings-only / system-tts");preferences.CopilotAudioMode=value;mode.SelectedValue=value;preferences.Save();return CommandResult.Ok(r,"播报策略已更新");},ct));
        router.Register("copilot.audio.preview","试听英式固定录音，不改变交战状态",(r,ct)=>OnUi(r,()=>{preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return CommandResult.Ok(r,"音色试听已提交");},ct));
    }
    private async Task<bool> PlayRecordedCue(CopilotCue cue,CancellationToken ct)
    {
        if(FileLog.TestDirectoryOverride!=null)return false;
        if(cue.AudioPath==null&&preferences.CopilotAudioMode=="system-tts")return false;
        string? path=cue.AudioPath??recordedVoicePack?.Resolve(cue);if(path==null)return false;
        if(cue.AudioPath!=null)CopilotAuthoring.ValidateWave(path);
        ct.ThrowIfCancellationRequested();
        var player=new MediaPlayer();var opened=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.MediaOpened+=(_,_)=>opened.TrySetResult();player.MediaEnded+=(_,_)=>done.TrySetResult();player.MediaFailed+=(_,e)=>{var error=new IOException("固定录音播放失败",e.ErrorException);if(opened.Task.IsCompletedSuccessfully)done.TrySetException(error);else opened.TrySetException(error);};
        try
        {
            player.Volume=Math.Clamp(cue.AudioVolume??preferences.CopilotVolume,0,100)/100d;player.Open(new Uri(path));await opened.Task.WaitAsync(TimeSpan.FromSeconds(5),ct);ct.ThrowIfCancellationRequested();player.Position=TimeSpan.Zero;player.SpeedRatio=cue.PhraseId=="flight.high_g"?1:cue.Priority>=90?1.18:cue.Priority>=80?1.1:1;player.Play();copilotPlaybackBackend=cue.AudioPath==null?"recording/bm_george":"recording/custom";
            await done.Task.WaitAsync(TimeSpan.FromSeconds(35),ct);copilotRecordingError="";return true;
        }
        finally{player.Stop();player.Close();}
    }
}
