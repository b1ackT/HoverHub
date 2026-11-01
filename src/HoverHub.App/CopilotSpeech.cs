using System.Speech.Recognition;
using System.Speech.Synthesis;

namespace HoverHub.App;

public interface ICopilotSpeech
{
    Task SpeakAsync(string text,int volume,CancellationToken ct);
    Task<string> ListenAsync(CancellationToken released);
}
internal sealed class CopilotSpeech : ICopilotSpeech
{
    public Task SpeakAsync(string text,int volume,CancellationToken ct)=>Task.Run(async ()=>
    {
        ct.ThrowIfCancellationRequested();
        using var voice=new SpeechSynthesizer();
        var chinese=voice.GetInstalledVoices().FirstOrDefault(x=>x.Enabled && x.VoiceInfo.Culture.TwoLetterISOLanguageName=="zh");
        if(chinese!=null) voice.SelectVoice(chinese.VoiceInfo.Name);
        voice.Volume=Math.Clamp(volume,0,100); voice.SetOutputToDefaultAudioDevice();
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        voice.SpeakCompleted+=(_,e)=> { if(e.Error!=null) done.TrySetException(e.Error); else done.TrySetResult(); };
        using var registration=ct.Register(()=>voice.SpeakAsyncCancelAll());
        ct.ThrowIfCancellationRequested(); voice.SpeakAsync(text);
        await done.Task.WaitAsync(ct).ConfigureAwait(false);
    },ct);
    public Task<string> ListenAsync(CancellationToken released)=>Task.Run(async ()=>
    {
        var installed=SpeechRecognitionEngine.InstalledRecognizers();
        var info=installed.FirstOrDefault(x=>x.Culture.TwoLetterISOLanguageName=="zh")??installed.FirstOrDefault();
        if(info==null) throw new InvalidOperationException("未安装本地语音识别引擎，请使用文本问答。");
        using var engine=new SpeechRecognitionEngine(info);
        engine.LoadGrammar(new DictationGrammar());
        var phrases=new List<string>(); object gate=new();
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.SpeechRecognized+=(_,e)=> { if(e.Result.Confidence>=.55) lock(gate) phrases.Add(e.Result.Text); };
        engine.RecognizeCompleted+=(_,_)=>done.TrySetResult();
        engine.SetInputToDefaultAudioDevice();
        engine.RecognizeAsync(RecognizeMode.Multiple);
        using var registration=released.Register(()=>engine.RecognizeAsyncStop());
        try { await done.Task.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false); }
        catch(TimeoutException) { engine.RecognizeAsyncCancel(); }
        lock(gate) return string.Join("",phrases).Trim();
    });
}
internal sealed class SilentCopilotSpeech : ICopilotSpeech
{
    public Task SpeakAsync(string text,int volume,CancellationToken ct)=>Task.CompletedTask;
    public Task<string> ListenAsync(CancellationToken released)=>Task.FromResult("");
}
