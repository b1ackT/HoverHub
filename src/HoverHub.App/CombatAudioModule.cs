using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;
namespace HoverHub.App;
internal static class CombatAudioFiles
{
    internal static double Duration(string path)
    {
        CopilotAuthoring.ValidateWave(path);using var stream=File.OpenRead(path);using var reader=new BinaryReader(stream);stream.Position=12;int rate=0;long bytes=0;bool format=false;
        for(int count=0;stream.Position+8<=stream.Length&&count<64;count++)
        {
            string id=System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));uint size=reader.ReadUInt32();long end=stream.Position+size;if(end>stream.Length)throw new InvalidDataException("WAV 数据截断");
            if(id=="fmt ")
            {
                if(size<16)throw new InvalidDataException("无效 WAV 格式");int code=reader.ReadUInt16(),channels=reader.ReadUInt16(),frequency=reader.ReadInt32();rate=reader.ReadInt32();int align=reader.ReadUInt16(),bits=reader.ReadUInt16();
                if(code==3&&bits!=32||code is not(1 or 3)||channels is<1 or>2||frequency is<8000 or>96000||bits is not(8 or 16 or 24 or 32)||align!=channels*bits/8||rate!=frequency*align)throw new InvalidDataException("请选择单声道或双声道 PCM／浮点 WAV");format=true;
            }
            if(id=="data")bytes+=size;stream.Position=Math.Min(stream.Length,end+(size%2));
        }
        if(!format||rate<=0||bytes<=0)throw new InvalidDataException("WAV 没有有效音频数据");return bytes/(double)rate;
    }
    internal static string Import(string path,bool effect)
    {
        double seconds=Duration(path);if(seconds>(effect?2:12))throw new InvalidDataException(effect?"短音效最长 2 秒":"自定义击杀语音最长 12 秒");
        byte[] bytes=File.ReadAllBytes(path);string folder=Path.Combine(FileLog.DirectoryPath,"combat-audio");Directory.CreateDirectory(folder);string target=Path.Combine(folder,Convert.ToHexStringLower(SHA256.HashData(bytes))+".wav");if(!File.Exists(target))File.WriteAllBytes(target,bytes);return target;
    }
}
public partial class MainWindow
{
    private string combatAudioError="";
    private DateTimeOffset lastCombatAudioDispatch;
    private CombatAudioOptions CombatAudio=>preferences.CombatAudio is{} p&&CombatAudioOptions.Validate(p).Length==0?p with{EffectStyle=CombatAudioOptions.NormalizeStyle(p.EffectStyle)}:new();
    private void QueueCombatAudio(CombatFeedback? feedback,string eventKey,bool preview=false,string? forcedGrade=null)
    {
        var audio=CombatAudio;if(!preferences.CopilotEnabled||preferences.CopilotMuted||preferences.InformationQuiet||!audio.VoiceEnabled&&!audio.EffectsEnabled)return;
        string grade=forcedGrade??CombatVoiceSelector.Grade(feedback);var cue=voiceBank.Create(CombatVoiceSelector.Phrase(grade),preferences.CopilotVoiceLocale,DateTimeOffset.UtcNow,preview);
        if(cue==null)return;audio.VoiceFiles.TryGetValue(grade,out string? voice);audio.EffectFiles.TryGetValue(grade,out string? effect);
        effect??=Path.Combine(AppContext.BaseDirectory,"Assets","CombatEffects",audio.EffectStyle+".wav");
        string caption=(preview?"试听 · ":"")+(voice!=null?"自定义击杀语音 · "+grade:cue.Text)+(feedback!=null?" · "+feedback.StreakLabel:"");
        copilotQueue.Submit(cue with{Channel=preview?"speech-test":"kill",RequiresTelemetry=false,PlayerRequest=preview,Caption=caption,AudioPath=voice,EffectPath=audio.EffectsEnabled?effect:null,SuppressSpeech=!audio.VoiceEnabled,DedupKey=eventKey,CooldownSeconds=60,StartBy=DateTimeOffset.UtcNow.AddSeconds(preview?10:5),Expires=DateTimeOffset.UtcNow.AddSeconds(22)});
        if(!preview)lastCombatAudioDispatch=DateTimeOffset.UtcNow;
    }
    private void InitializeCombatAudio(StackPanel parent)
    {
        var body=new StackPanel();var status=new TextBlock{TextWrapping=TextWrapping.Wrap};var grade=new ComboBox{ItemsSource=CombatVoiceSelector.Grades.Select((g,i)=>new{Id=g,Label=new[]{"普通击杀","双杀","三杀","四杀","五次以上多杀","确认五连杀","确认十连杀"}[i]}).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedIndex=0};
        var voice=new CheckBox{Content="击杀等级语音（普通／双杀／三杀／更高评价）",IsChecked=CombatAudio.VoiceEnabled};var effect=new CheckBox{Content="击杀短音效（先播放短提示，再播放语音）",IsChecked=CombatAudio.EffectsEnabled};
        var style=new ComboBox{ItemsSource=new[]{new{Id="ding",Name="叮 · 清脆提示"},new{Id="cod",Name="COD · MWIII 击杀（社区样本）"},new{Id="bf1",Name="战地 1 · 爆头确认（社区样本）"}},DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=CombatAudio.EffectStyle};
        bool Save(CombatAudioOptions next)
        {
            var errors=CombatAudioOptions.Validate(next);if(errors.Length>0){status.Text=string.Join("；",errors);return false;}
            var previous=preferences.CombatAudio;preferences.CombatAudio=next;if(!preferences.TrySave()){preferences.CombatAudio=previous;status.Text="保存失败";return false;}
            voice.IsChecked=next.VoiceEnabled;effect.IsChecked=next.EffectsEnabled;status.Text="设置已保存；自定义音频仅保存在本机。";return true;
        }
        voice.Click+=(_,_)=>Save(CombatAudio with{VoiceEnabled=voice.IsChecked==true});effect.Click+=(_,_)=>Save(CombatAudio with{EffectsEnabled=effect.IsChecked==true});style.SelectionChanged+=(_,_)=>{if(style.SelectedValue is string value){Save(CombatAudio with{EffectStyle=value});}};
        body.Children.Add(voice);body.Children.Add(effect);body.Children.Add(new TextBlock{Text="音效：叮 / COD / 战地 1"});body.Children.Add(style);
        body.Children.Add(new TextBlock{Text="音效音量（语音音量沿用 Copilot 设置）"});var volume=new Slider{Minimum=0,Maximum=100,Value=CombatAudio.EffectVolume,TickFrequency=5,IsSnapToTickEnabled=true};volume.ValueChanged+=(_,_)=>Save(CombatAudio with{EffectVolume=volume.Value});body.Children.Add(volume);
        body.Children.Add(new TextBlock{Text="选择自定义等级：normal 普通、double 双杀、triple 三杀、fury 四杀、multi 五次以上多杀、streak5／10 已确认连杀里程碑",TextWrapping=TextWrapping.Wrap});body.Children.Add(grade);
        var paths=new TextBlock{TextWrapping=TextWrapping.Wrap};void Refresh(){string g=grade.SelectedValue?.ToString()??"normal";paths.Text="语音："+(CombatAudio.VoiceFiles.TryGetValue(g,out var v)?Path.GetFileName(v):"内置台词")+"\n音效："+(CombatAudio.EffectFiles.TryGetValue(g,out var f)?Path.GetFileName(f):"内置 "+CombatAudio.EffectStyle);}grade.SelectionChanged+=(_,_)=>Refresh();Refresh();body.Children.Add(paths);
        style.SelectionChanged+=(_,_)=>Refresh();
        var buttons=new WrapPanel();
        foreach(bool sfx in new[]{false,true})
        {
            var browse=new Button{Content=sfx?"导入该等级音效 WAV":"导入该等级语音 WAV",Margin=new Thickness(0,4,4,4)};
            browse.Click+=(_,_)=>{var picker=new Microsoft.Win32.OpenFileDialog{Filter="WAV 音频|*.wav"};if(picker.ShowDialog()!=true)return;try{string path=CombatAudioFiles.Import(picker.FileName,sfx);string g=grade.SelectedValue?.ToString()??"normal";var files=new Dictionary<string,string>(sfx?CombatAudio.EffectFiles:CombatAudio.VoiceFiles){[g]=path};Save(sfx?CombatAudio with{EffectFiles=files,EffectsEnabled=true}:CombatAudio with{VoiceFiles=files,VoiceEnabled=true});Refresh();}catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){status.Text=e.Message;}};buttons.Children.Add(browse);
        }
        var reset=new Button{Content="该等级恢复内置",Margin=new Thickness(0,4,4,4)};reset.Click+=(_,_)=>{string g=grade.SelectedValue?.ToString()??"normal";var v=new Dictionary<string,string>(CombatAudio.VoiceFiles);var e=new Dictionary<string,string>(CombatAudio.EffectFiles);v.Remove(g);e.Remove(g);Save(CombatAudio with{VoiceFiles=v,EffectFiles=e});Refresh();};buttons.Children.Add(reset);
        var preview=new Button{Content="试听该等级",Margin=new Thickness(0,4,4,4)};preview.Click+=(_,_)=>{if(!preferences.CopilotEnabled||preferences.CopilotMuted||preferences.InformationQuiet||!CombatAudio.VoiceEnabled&&!CombatAudio.EffectsEnabled){status.Text="请开启 Copilot、解除静音并选择语音或音效";return;}QueueCombatAudio(null,"kill-preview:"+Guid.NewGuid().ToString("N"),true,grade.SelectedValue?.ToString()??"normal");};buttons.Children.Add(preview);body.Children.Add(buttons);
        body.Children.Add(new TextBlock{Text="需开启 Copilot。本机 WAV 最大 4 MiB；短音效最长 2 秒，语音最长 12 秒。陆战、空战共用，队列可被重要警告打断。多杀按战报时间间隔 ≤8 秒计算；不为旧记录或重复战报播放。",TextWrapping=TextWrapping.Wrap});body.Children.Add(status);
        parent.Children.Add(new Expander{Header="击杀声音 · 等级台词／音效／自定义",Content=body,Margin=new Thickness(0,6,0,6)});
        router.Register("hud.combat.audio.status","击杀语音与音效配置",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"击杀声音",new{options=CombatAudio,error=combatAudioError}),ct));
        router.Register("hud.combat.audio.configure","配置击杀声音或导入当前等级 WAV",(r,ct)=>OnUi(r,()=>
        {
            try
            {
                string g=r.String("grade")??"normal";if(!CombatVoiceSelector.Grades.Contains(g))throw new InvalidDataException("不支持的击杀等级");
                bool Flag(string name,bool fallback)=>r.String(name) is{} flag?flag switch{"on"=>true,"off"=>false,_=>throw new InvalidDataException(name+" 为 on/off")}:fallback;
                var next=CombatAudio with{VoiceEnabled=Flag("voiceEnabled",CombatAudio.VoiceEnabled),EffectsEnabled=Flag("effectsEnabled",CombatAudio.EffectsEnabled),EffectStyle=r.String("style")??CombatAudio.EffectStyle};
                var v=new Dictionary<string,string>(next.VoiceFiles);var f=new Dictionary<string,string>(next.EffectFiles);
                if(r.String("voice") is{} vp)v[g]=CombatAudioFiles.Import(vp,false);if(r.String("effect") is{} ep)f[g]=CombatAudioFiles.Import(ep,true);
                if(Flag("clear",false)){v.Remove(g);f.Remove(g);}next=next with{VoiceFiles=v,EffectFiles=f};return Save(next)?CommandResult.Ok(r,"击杀声音已保存",next):CommandResult.Fail(r,"invalid_audio",status.Text);
            }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){return CommandResult.Fail(r,"invalid_audio",e.Message);}
        },ct));
        router.Register("hud.combat.audio.preview","试听等级声音，不计战果",(r,ct)=>OnUi(r,()=>{if(!preferences.CopilotEnabled||preferences.CopilotMuted||preferences.InformationQuiet||!CombatAudio.VoiceEnabled&&!CombatAudio.EffectsEnabled)return CommandResult.Fail(r,"audio_disabled","请开启 Copilot、解除静音并选择语音或音效");string g=r.String("grade")??"normal";if(!CombatVoiceSelector.Grades.Contains(g))return CommandResult.Fail(r,"invalid_grade","不支持的等级");QueueCombatAudio(null,"kill-preview:"+Guid.NewGuid().ToString("N"),true,g);return CommandResult.Ok(r,"试听已提交");},ct));
    }
}
