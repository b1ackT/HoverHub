using System.Speech.Recognition;
using System.Speech.Synthesis;
using HoverHub.Core;

namespace HoverHub.App;

public interface ICopilotSpeech
{
    Task SpeakAsync(string text,int volume,CancellationToken ct);
    Task<string> ListenAsync(CancellationToken released);
}
public sealed record CopilotTranscript(string Text,double Confidence);
public interface ILocalCommandSpeech
{
    Task<CopilotTranscript> ListenCommandAsync(string locale,CancellationToken released);
    Task SpeakLocalizedAsync(string text,string locale,int volume,CancellationToken ct);
}
public sealed record CopilotVoiceInfo(string Name,string Locale,string Gender)
{public string Label=>Name+" · "+Locale+" · "+Gender;}
public interface ICopilotVoiceOptions
{
    void Configure(string name,int rate);
    CopilotVoiceInfo[] GetVoices();
}
internal sealed class CopilotSpeech : ICopilotSpeech,ILocalCommandSpeech,ICopilotVoiceOptions
{
    private string selectedVoice="";private int rate=-1;
    public void Configure(string name,int rate){Volatile.Write(ref selectedVoice,name);Volatile.Write(ref this.rate,Math.Clamp(rate,-4,2));}
    public CopilotVoiceInfo[] GetVoices(){using var v=new SpeechSynthesizer();return v.GetInstalledVoices().Where(x=>x.Enabled).Select(x=>new CopilotVoiceInfo(x.VoiceInfo.Name,x.VoiceInfo.Culture.Name,x.VoiceInfo.Gender.ToString())).ToArray();}
    public Task SpeakAsync(string text,int volume,CancellationToken ct)=>SpeakLocalizedAsync(text,"zh-CN",volume,ct);
    public Task SpeakLocalizedAsync(string text,string locale,int volume,CancellationToken ct)=>Task.Run(async ()=>
    {
        ct.ThrowIfCancellationRequested();
        using var voice=new SpeechSynthesizer();
        var installed=voice.GetInstalledVoices().Where(x=>x.Enabled&&x.VoiceInfo.Culture.TwoLetterISOLanguageName==locale[..2]).ToArray();string requested=Volatile.Read(ref selectedVoice);
        var chinese=installed.FirstOrDefault(x=>x.VoiceInfo.Name==requested)??installed.FirstOrDefault(x=>x.VoiceInfo.Gender==VoiceGender.Male)??installed.FirstOrDefault();
        if(chinese==null)throw new InvalidOperationException("未安装所选语言的本地语音，请先安装 Windows 语音包。");
        voice.SelectVoice(chinese.VoiceInfo.Name);
        voice.Volume=Math.Clamp(volume,0,100);voice.Rate=Volatile.Read(ref rate); voice.SetOutputToDefaultAudioDevice();
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        voice.SpeakCompleted+=(_,e)=> { if(e.Error!=null) done.TrySetException(e.Error); else done.TrySetResult(); };
        using var registration=ct.Register(()=>voice.SpeakAsyncCancelAll());
        ct.ThrowIfCancellationRequested(); voice.SpeakAsync(text);
        await done.Task.WaitAsync(ct).ConfigureAwait(false);
    },ct);
    public Task<CopilotTranscript> ListenCommandAsync(string locale,CancellationToken released)=>Task.Run(async()=>
    {
        var info=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(x=>x.Culture.Name==locale)
            ??throw new InvalidOperationException("未安装所选语言的本地语音识别引擎，请使用文本指令。");
        using var engine=new SpeechRecognitionEngine(info);
        var aliases=LocalVoiceCommandRouter.Aliases.Values.SelectMany(x=>x).Where(x=>locale=="en-US"?x.All(c=>c<128):x.Any(c=>c>127)).ToArray();
        var grammar=new GrammarBuilder{Culture=info.Culture};grammar.Append(new Choices(aliases));engine.LoadGrammar(new Grammar(grammar));
        CopilotTranscript result=new("",0);var gate=new object();var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.SpeechRecognized+=(_,e)=>{lock(gate)result=new(e.Result.Text,e.Result.Confidence);};engine.RecognizeCompleted+=(_,_)=>done.TrySetResult();
        released.ThrowIfCancellationRequested();engine.SetInputToDefaultAudioDevice();engine.RecognizeAsync(RecognizeMode.Multiple);
        using var registration=released.Register(()=>engine.RecognizeAsyncStop());
        try{await done.Task.WaitAsync(TimeSpan.FromSeconds(30));}catch(TimeoutException){engine.RecognizeAsyncCancel();}
        lock(gate)return result;
    });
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
