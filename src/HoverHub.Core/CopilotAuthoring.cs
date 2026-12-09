using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HoverHub.Core;

public sealed record CustomTransition
{
    public string From {get;init;}="*";
    public string To {get;init;}="";
    public double ConfirmSeconds {get;init;}
    public BehaviorNode[] All {get;init;}=[];
}
public sealed record CustomMachine
{
    public string Id {get;init;}="";
    public string Name {get;init;}="";
    public string Initial {get;init;}="";
    public string[] States {get;init;}=[];
    public bool RequiresTelemetry {get;init;}=true;
    public CustomTransition[] Transitions {get;init;}=[];
}
public sealed record CustomSpeech
{
    public string Id {get;init;}="";
    public string Text {get;init;}="";
    public string Locale {get;init;}="en-US";
    public string? AudioPath {get;init;}
    public int Priority {get;init;}=40;
    public double CooldownSeconds {get;init;}=30;
    public double TtlSeconds {get;init;}=15;
    public bool RequiresTelemetry {get;init;}=true;
    public CopilotCue Cue(DateTimeOffset now)=>new(Guid.NewGuid().ToString("N"),"custom:"+Id,Text,Priority,now.AddSeconds(TtlSeconds))
    {Locale=Locale,RequiresTelemetry=RequiresTelemetry,CooldownSeconds=CooldownSeconds,DedupKey="custom:"+Id,MaySpeakInGame=true,AudioPath=AudioPath,AllowSystemFallback=true};
}
public sealed record CopilotAuthoringPackage
{
    public int SchemaVersion {get;init;}=1;
    public string Name {get;init;}="Custom Copilot";
    public CustomMachine[] Machines {get;init;}=[];
    public CustomSpeech[] Speech {get;init;}=[];
    public BehaviorTreeDefinition? Tree {get;init;}
}
public static class CopilotAuthoring
{
    public const int MaximumBytes=1024*1024;
    public static readonly JsonSerializerOptions Json=new(BehaviorTreeDefinition.Json){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    public static string Serialize(CopilotAuthoringPackage package)=>JsonSerializer.Serialize(package,Json);
    public static CopilotAuthoringPackage Parse(string text)
    {
        if(System.Text.Encoding.UTF8.GetByteCount(text)>MaximumBytes)throw new InvalidDataException("配置超过 1 MiB");
        return JsonSerializer.Deserialize<CopilotAuthoringPackage>(text,Json)??throw new InvalidDataException("空配置");
    }
    public static IEnumerable<BoardDefinition> Definitions(IEnumerable<CustomMachine> machines)
        =>machines.SelectMany(m=>new[]{new BoardDefinition("custom."+m.Id+".state",BoardType.Text,m.Name,"","自定义规则状态，非游戏原始事实"),new BoardDefinition("custom."+m.Id+".seconds",BoardType.Number,m.Name+"持续时间","s","单调时钟"),new BoardDefinition("custom."+m.Id+".reason",BoardType.Text,m.Name+"转换原因","","规则编号／外部手动设置")});
    public static BlackboardRegistry Registry(BlackboardRegistry source,CustomMachine[] machines)
    {
        var board=new BlackboardRegistry();foreach(var d in source.Definitions.Where(d=>!d.Key.StartsWith("custom.",StringComparison.Ordinal)))board.Register(d);
        foreach(var d in Definitions(machines))board.Register(d);return board;
    }
    public static string[] Validate(CopilotAuthoringPackage p,BlackboardRegistry source,IReadOnlyDictionary<string,CopilotActionDefinition> actions,BehaviorTreeDefinition fallback)
    {
        var errors=new List<string>();bool Id(string? s)=>s!=null&&Regex.IsMatch(s,"\u005e[a-z][a-z0-9_]{0,47}\\z");
        if(p.SchemaVersion!=1||string.IsNullOrWhiteSpace(p.Name)||p.Name.Length>120)errors.Add("schemaVersion 必须为 1，并需要有效名称");
        if(p.Machines is not{Length:<=32}||p.Speech is not{Length:<=256})return [..errors,"machines 上限 32、speech 上限 256，不能为 null"];
        var machineIds=new HashSet<string>();var speechIds=new HashSet<string>();
        foreach(var m in p.Machines)
        {
            if(m==null||!Id(m.Id)||!machineIds.Add(m.Id)||string.IsNullOrWhiteSpace(m.Name)||m.Name.Length>120||m.States is not{Length:>0 and<=32}||m.States.Any(s=>!Id(s))||m.States.Distinct().Count()!=m.States.Length||!m.States.Contains(m.Initial)||m.Transitions is not{Length:<=128}){errors.Add("状态机 ID／名称／状态／初始值／转换数量无效");continue;}
            foreach(var t in m.Transitions)
                if(t==null||t.From!="*"&&!m.States.Contains(t.From)||!m.States.Contains(t.To)||!double.IsFinite(t.ConfirmSeconds)||t.ConfirmSeconds is<0 or>86400||t.All is not{Length:>0 and<=16}||t.All.Any(n=>n==null||n.Type is not(BehaviorNodeType.Compare or BehaviorNodeType.Condition or BehaviorNodeType.StateEquals or BehaviorNodeType.IsValid)))errors.Add(m.Id+": 转换／条件无效");
        }
        foreach(var s in p.Speech)
        {
            if(s==null||!Id(s.Id)||!speechIds.Add(s.Id)||string.IsNullOrWhiteSpace(s.Text)||s.Text.Length>600||s.Locale is not("en-US" or "zh-CN")||s.Priority is<0 or>79||!double.IsFinite(s.CooldownSeconds)||s.CooldownSeconds is<1 or>86400||!double.IsFinite(s.TtlSeconds)||s.TtlSeconds is<1 or>60){errors.Add("台词 ID／正文／语言／优先级（0–79）／冷却／TTL 无效");continue;}
            if(s.AudioPath!=null)try{ValidateWave(s.AudioPath);}catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){errors.Add(s.Id+": "+e.Message);}
        }
        if(errors.Count>0)return errors.ToArray();
        var board=Registry(source,p.Machines);
        foreach(var m in p.Machines)foreach(var t in m.Transitions)
        {
            var conditions=t.All.Select((n,i)=>new BehaviorNode{Id="condition"+i,Type=n.Type,Name=n.Name,Parameters=n.Parameters,Children=n.Children,Position=n.Position}).ToList();
            var all=new BehaviorNode{Id="all",Type=BehaviorNodeType.AND,Children=conditions.Select(n=>n.Id).ToList()};
            errors.AddRange(BehaviorTreeValidator.Validate(new(){Nodes=[new(){Id="root",Type=BehaviorNodeType.Root,Children=["all"]},all,..conditions]},board,actions).Select(e=>m.Id+": "+e));
        }
        var tree=p.Tree??fallback;errors.AddRange(BehaviorTreeValidator.Validate(tree,board,actions));
        if(errors.Count>0)return errors.Distinct().ToArray();
        void Inspect(BehaviorTreeDefinition d,int depth)
        {
            if(depth>16)return;
            foreach(var n in d.Nodes??[])if(n?.Type==BehaviorNodeType.Action&&n.Text("action")=="SpeakCustom"&&!speechIds.Contains(n.Text("speech")))errors.Add(n.Id+": 不存在的自定义 speech ID");
            foreach(var sub in d.Subtrees?.Values.AsEnumerable()??[])if(sub!=null)Inspect(sub,depth+1);
        }
        Inspect(tree,0);return errors.Distinct().ToArray();
    }
    public static void ValidateWave(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith("\\\\",StringComparison.Ordinal)||!path.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("音频必须是本机绝对路径 WAV，不接受网络地址");
        using var stream=File.OpenRead(path);if(stream.Length is<44 or>4*1024*1024)throw new InvalidDataException("WAV 大小须为 44 字节至 4 MiB");
        Span<byte> header=stackalloc byte[12];stream.ReadExactly(header);
        if(!header[..4].SequenceEqual("RIFF"u8)||!header[8..12].SequenceEqual("WAVE"u8))throw new InvalidDataException("不是 RIFF/WAVE 音频");
    }
    public static bool Condition(BehaviorNode n,BoardSnapshot snapshot)
    {
        var v=snapshot.Get(n.Text("variable"));bool valid=v is{Validity:BoardValidity.Valid,Value:not null};string op=n.Type==BehaviorNodeType.IsValid?"IsValid":n.Text("operator");
        if(op=="IsValid")return valid;if(op=="IsInvalid")return !valid;if(!valid)return false;
        if(op is "IsTrue" or "IsFalse")return v!.Value is bool b&&b==(op=="IsTrue");
        if(v!.Value is double x)return op switch{"GreaterThan"=>x>n.Number("value"),"LessThan"=>x<n.Number("value"),"Range"=>x>=n.Number("value")&&x<=n.Number("max"),"Equal"=>x==n.Number("value"),"NotEqual"=>x!=n.Number("value"),_=>false};
        if(!n.Parameters.TryGetValue("value",out var desired))return false;
        object? expected=desired.ValueKind switch{JsonValueKind.String=>desired.GetString(),JsonValueKind.True=>true,JsonValueKind.False=>false,_=>null};
        return op=="NotEqual"?!Equals(v.Value,expected):op=="Equal"&&Equals(v.Value,expected);
    }
}

public sealed class CustomStateRuntime(CustomMachine[] machines)
{
    private sealed class Memory{public string? State;public string Reason="初始化";public double Entered;public Dictionary<int,double> Pending=[];}
    private readonly Dictionary<string,Memory> memory=[];
    public bool Force(string id,string value,BoardSnapshot snapshot,double now)
    {
        var m=machines.FirstOrDefault(m=>m.Id==id);if(m==null||!m.States.Contains(value)||m.RequiresTelemetry&&!snapshot.Bool("telemetry.valid"))return false;
        memory[id]=new(){State=value,Entered=now,Reason="用户／外部接口设置"};return true;
    }
    public BoardSnapshot Observe(BoardSnapshot input,double now)
    {
        var cells=input.Values.ToDictionary(p=>p.Key,p=>p.Value);
        void Put(CustomMachine m,Memory state)
        {
            foreach(var d in CopilotAuthoring.Definitions([m]))
            {
                object? value=state.State==null?null:d.Key.EndsWith(".state",StringComparison.Ordinal)?state.State:d.Key.EndsWith(".seconds",StringComparison.Ordinal)?Math.Max(0,now-state.Entered):state.Reason;
                cells[d.Key]=new(d,value,"自定义状态机推测",input.Time,value==null?BoardValidity.Unknown:BoardValidity.Valid){Provenance=BoardSource.State,Inferred=true};
            }
        }
        foreach(var m in machines)
        {
            if(!memory.TryGetValue(m.Id,out var state))memory[m.Id]=state=new();
            if(m.RequiresTelemetry&&!input.Bool("telemetry.valid")){state.State=null;state.Pending.Clear();}
            else if(state.State==null){state.State=m.Initial;state.Entered=now;state.Reason="初始化／遥测恢复";}
            Put(m,state);
        }
        var consistent=input with{Values=new Dictionary<string,BoardValue>(cells)};
        foreach(var m in machines)
        {
            var state=memory[m.Id];if(state.State==null)continue;
            for(int i=0;i<m.Transitions.Length;i++)
            {
                var t=m.Transitions[i];bool match=t.To!=state.State&&(t.From=="*"||t.From==state.State)&&t.All.All(n=>CopilotAuthoring.Condition(n,consistent));
                if(!match){state.Pending.Remove(i);continue;}
                if(!state.Pending.TryGetValue(i,out var start))state.Pending[i]=start=now;
                if(now-start<t.ConfirmSeconds)continue;
                string previous=state.State;state.State=t.To;state.Entered=now;state.Reason=$"{previous} → {t.To} · transition {i}";state.Pending.Clear();break;
            }
            Put(m,state);
        }
        return input with{Values=cells};
    }
}
