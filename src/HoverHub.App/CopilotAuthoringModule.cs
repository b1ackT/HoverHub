using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;
public partial class MainWindow
{
    private readonly object authoringGate=new();
    private CopilotAuthoringPackage authoringPackage=new();
    private CustomStateRuntime customStates=new([]);
    private string AuthoringPath=>Path.Combine(FileLog.DirectoryPath,"copilot-authoring.json");
    private string[] ValidateAuthoring(CopilotAuthoringPackage p)=>CopilotAuthoring.Validate(p,behaviorBoard,behaviorActions.Definitions,behaviorDefinition);
    private CopilotAuthoringPackage ReadAuthoring(string path)
    {
        if(!Path.IsPathFullyQualified(path)||new FileInfo(path).Length>CopilotAuthoring.MaximumBytes)throw new InvalidDataException("需要不超过 1 MiB 的 JSON 绝对路径");
        return CopilotAuthoring.Parse(File.ReadAllText(path));
    }
    private void ApplyAuthoring(CopilotAuthoringPackage package,bool persist=true)
    {
        lock(authoringGate)
        {
            var next=CopilotAuthoring.Parse(CopilotAuthoring.Serialize(package with{Tree=(package.Tree??behaviorDefinition).Copy()}));
            var errors=ValidateAuthoring(next);if(errors.Length>0)throw new InvalidDataException(string.Join("\n",errors.Take(20)));
            if(persist){Directory.CreateDirectory(FileLog.DirectoryPath);File.WriteAllText(AuthoringPath+".tmp",CopilotAuthoring.Serialize(next));File.Move(AuthoringPath+".tmp",AuthoringPath,true);}
            behaviorBoard.ReplaceCustom(CopilotAuthoring.Definitions(next.Machines));
            if(!behaviorRuntime!.Replace(next.Tree!,out errors))throw new InvalidOperationException(string.Join("\n",errors));
            copilotQueue.CancelCustomChannels();
            behaviorDefinition=next.Tree!;authoringPackage=next;customStates=new(next.Machines);BehaviorLog("已加载自定义配置："+next.Name);
        }
    }
    private void InitializeCopilotAuthoring(StackPanel parent)
    {
        if(File.Exists(AuthoringPath))try{ApplyAuthoring(ReadAuthoring(AuthoringPath),false);}catch(Exception e)when(e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException or ArgumentException){BehaviorLog("自定义配置未加载，保留原行为树："+e.Message);}
        var body=new StackPanel();var info=new TextBlock{Text="DeepSeek 可通过 hover.exe 的 copilot.authoring.* 接口编写状态机、行为树和台词。仅扩展 custom.*；不执行脚本或游戏输入。",TextWrapping=TextWrapping.Wrap};body.Children.Add(info);
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap};
        var import=new Button{Content="校验并导入行为／状态配置"};import.Click+=(_,_)=>
        {
            var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Copilot 配置|*.json"};if(dialog.ShowDialog()!=true)return;
            try{ApplyAuthoring(ReadAuthoring(dialog.FileName));status.Text="已加载，运行／暂停状态保持不变。";}
            catch(Exception e)when(e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException or ArgumentException){status.Text="导入失败，原配置保留："+e.Message;}
        };body.Children.Add(import);
        var export=new Button{Content="导出当前行为／状态配置"};export.Click+=(_,_)=>
        {
            var dialog=new Microsoft.Win32.SaveFileDialog{Filter="Copilot 配置|*.json",FileName="copilot-authoring.json"};if(dialog.ShowDialog()!=true)return;
            try{lock(authoringGate)File.WriteAllText(dialog.FileName,CopilotAuthoring.Serialize(authoringPackage with{Tree=behaviorDefinition.Copy()}));status.Text="已导出。";}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){status.Text=e.Message;}
        };body.Children.Add(export);body.Children.Add(status);parent.Children.Add(new Expander{Header="行为／状态编写接口",Content=body});
        object Capabilities()=>new{schemaVersion=1,transport="HoverHub existing named pipe via hover.exe",variables=behaviorBoard.Definitions,actions=behaviorActions.Definitions.Values,nodeTypes=Enum.GetNames<BehaviorNodeType>(),phraseIds=CopilotVoiceBank.Phrases.Where(p=>p.Available).Select(p=>p.Id),machCallouts=new{from=MachCallouts.MinimumStep/10d,to=MachCallouts.MaximumStep/10d,step=.1,confirmationSeconds=.5,rearmMargin=.03,cooldownSeconds=60,coalescing="latest crossed level"},customStatePrefix="custom.",speechPriorityMax=79,packagePath=AuthoringPath};
        router.Register("copilot.authoring.capabilities","行为／状态接口能力",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"编写能力",Capabilities()),ct));
        router.Register("copilot.authoring.export","导出当前行为／状态 JSON",(r,ct)=>OnUi(r,()=>
        {
            lock(authoringGate){var p=authoringPackage with{Tree=behaviorDefinition.Copy()};if(r.String("path") is{} path){if(!Path.IsPathFullyQualified(path))return CommandResult.Fail(r,"invalid_path","需要绝对路径");File.WriteAllText(path,CopilotAuthoring.Serialize(p));return CommandResult.Ok(r,"已导出当前配置",new{path,p.Name});}return CommandResult.Ok(r,"当前配置",p);}
        },ct));
        foreach(string command in new[]{"validate","apply"})
        {
            string operation=command;
            router.Register("copilot.authoring."+operation,"校验或加载配置文件",(r,ct)=>OnUi(r,()=>
            {
                try{var p=ReadAuthoring(r.String("path")??"");var errors=ValidateAuthoring(p);if(errors.Length>0)return CommandResult.Fail(r,"validation_failed",string.Join("\n",errors.Take(20)));if(operation=="apply")ApplyAuthoring(p);return CommandResult.Ok(r,operation=="apply"?"已加载；运行状态保持不变":"校验通过",new{p.Name,machines=p.Machines.Length,speech=p.Speech.Length,running=behaviorEnabled});}
                catch(Exception e)when(e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException or ArgumentException){return CommandResult.Fail(r,"invalid_package",e.Message);}
            },ct));
        }
        router.Register("copilot.authoring.run","运行／暂停当前行为树",(r,ct)=>OnUi(r,()=>
        {
            string? value=r.String("value");if(value is not("on" or "off"))return CommandResult.Fail(r,"invalid_value","value 为 on/off");
            lock(authoringGate){if(value=="on"&&!behaviorRuntime!.Replace(behaviorDefinition,out var errors))return CommandResult.Fail(r,"invalid_tree",string.Join("\n",errors));Volatile.Write(ref behaviorEnabled,value=="on");if(value=="off")behaviorRuntime!.Pause();}
            return CommandResult.Ok(r,value=="on"?"行为树已运行":"行为树已暂停，核心监控继续");
        },ct));
        router.Register("copilot.authoring.state","设置声明过的自定义状态",(r,ct)=>OnUi(r,()=>
        {
            lock(authoringGate){var b=Volatile.Read(ref behaviorSnapshot);if(b==null||!customStates.Force(r.String("machine")??"",r.String("value")??"",b,Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency))return CommandResult.Fail(r,"unavailable","状态未声明或所需遥测无效");}
            return CommandResult.Ok(r,"自定义状态已设置，下次 Tick 可见；仍按转换规则更新");
        },ct));
        router.Register("copilot.authoring.speak","提交已声明的自定义语音",(r,ct)=>OnUi(r,()=>
        {
            CustomSpeech? speech;lock(authoringGate)speech=authoringPackage.Speech.FirstOrDefault(s=>s.Id==r.String("id"));
            if(speech==null)return CommandResult.Fail(r,"unknown_speech","台词未声明");
            if(!preferences.CopilotEnabled||preferences.CopilotMuted||preferences.InformationQuiet)return CommandResult.Fail(r,"muted","语音关闭或静音");
            if(speech.RequiresTelemetry&&Volatile.Read(ref behaviorSnapshot)?.Bool("telemetry.valid")!=true)return CommandResult.Fail(r,"telemetry_invalid","实时遥测不可用");
            copilotQueue.Submit(speech.Cue(DateTimeOffset.UtcNow));return CommandResult.Ok(r,"已提交现有语音队列；遵守静默、冷却、去重与优先级");
        },ct));
    }
}
