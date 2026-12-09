using System.Text.Json;
using System.Text.Json.Serialization;
namespace HoverHub.Core;
public enum BehaviorNodeType { Root,Selector,Sequence,Parallel,Condition,Action,Inverter,Cooldown,Once,Delay,Subtree,Compare,IsValid,StateEquals,StateChanged,AND,OR,NOT,HasEvent,IsAvailable,Duration,Timeout,OnSortieStart,OnSortieEnd,OnFlightStateChanged,OnAssistanceStateChanged,OnTelemetryLost,OnTelemetryRestored,OnKillConfirmed,OnMapChanged,OnMissionChanged,OnWarningRaised,OnWarningCleared }
public static class BehaviorNodeKinds
{
    public static bool IsEvent(BehaviorNodeType type)=>Enum.IsDefined(type)&&type>=BehaviorNodeType.OnSortieStart;
    public static bool IsComparison(BehaviorNodeType type)=>type is BehaviorNodeType.Condition or BehaviorNodeType.Compare or BehaviorNodeType.StateEquals;
}
public enum BehaviorStatus { Success,Failure,Running }
public sealed class BehaviorPosition {public double X{get;set;}public double Y{get;set;}}
public sealed class BehaviorNode
{
    public string Id{get;set;}=Guid.NewGuid().ToString("N");
    public BehaviorNodeType Type{get;set;}
    public string Name{get;set;}="Node";
    public Dictionary<string,JsonElement> Parameters{get;set;}=[];
    public BehaviorPosition Position{get;set;}=new();
    public List<string> Children{get;set;}=[];
    public string Text(string key,string fallback="")=>Parameters.TryGetValue(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??fallback:fallback;
    public double Number(string key,double fallback=0)=>Parameters.TryGetValue(key,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetDouble(out var n)&&double.IsFinite(n)?n:fallback;
}
public sealed class BehaviorTreeDefinition
{
    public int SchemaVersion{get;set;}=1;
    public string Name{get;set;}="Copilot";
    public double TickHz{get;set;}=5;
    public List<BehaviorNode> Nodes{get;set;}=[];
    public Dictionary<string,BehaviorTreeDefinition> Subtrees{get;set;}=[];
    public static readonly JsonSerializerOptions Json=new(){WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase,PropertyNameCaseInsensitive=true,Converters={new JsonStringEnumConverter()}};
    public BehaviorTreeDefinition Copy()=>JsonSerializer.Deserialize<BehaviorTreeDefinition>(JsonSerializer.Serialize(this,Json),Json)!;
}
public static class BehaviorTreeValidator
{
    public static string[] Validate(BehaviorTreeDefinition doc,BlackboardRegistry board,IReadOnlyDictionary<string,CopilotActionDefinition> actions)
    {
        var errors=new List<string>();var stack=new HashSet<BehaviorTreeDefinition>();var inspected=new HashSet<BehaviorTreeDefinition>();int count=0;
        void Inspect(BehaviorTreeDefinition tree,string path,int depth)
        {
            if(depth>16 || ++count>128){errors.Add("Subtree 层数／数量超限");return;}
            if(!stack.Add(tree)){errors.Add("Subtree 递归引用");return;}
            inspected.Add(tree);
            if(tree.SchemaVersion!=1 || !double.IsFinite(tree.TickHz) || tree.TickHz is <1 or >20)errors.Add(path+": schema=1，TickHz 应在 1–20");
            if(tree.Nodes is not {Count:>0 and <=512}){errors.Add(path+": 节点数量须为 1–512");stack.Remove(tree);return;}
            var nodes=new Dictionary<string,BehaviorNode>();
            foreach(var n in tree.Nodes)
            {if(n==null || string.IsNullOrWhiteSpace(n.Id) || !nodes.TryAdd(n.Id,n)){errors.Add(path+": 空／重复节点 ID");continue;}
                if(n.Children==null || n.Parameters==null || n.Position==null || !double.IsFinite(n.Position.X+n.Position.Y)){errors.Add(n.Id+": 无效参数／布局");continue;}
                if(!Enum.IsDefined(n.Type))errors.Add(n.Id+": 未知节点类型");
                if((n.Type is BehaviorNodeType.Root or BehaviorNodeType.Inverter or BehaviorNodeType.Cooldown or BehaviorNodeType.Once or BehaviorNodeType.Delay or BehaviorNodeType.NOT or BehaviorNodeType.Duration or BehaviorNodeType.Timeout || BehaviorNodeKinds.IsEvent(n.Type)) && n.Children.Count!=1)errors.Add(n.Id+": 需要一个子节点");
                if(n.Type is BehaviorNodeType.Action or BehaviorNodeType.Condition or BehaviorNodeType.Subtree && n.Children.Count!=0)errors.Add(n.Id+": 叶节点不能含子节点");
                if(n.Type is BehaviorNodeType.Compare or BehaviorNodeType.IsValid or BehaviorNodeType.StateEquals or BehaviorNodeType.StateChanged or BehaviorNodeType.HasEvent or BehaviorNodeType.IsAvailable && n.Children.Count!=0)errors.Add(n.Id+": 叶节点不能含子节点");
                if(n.Type is BehaviorNodeType.AND or BehaviorNodeType.OR && n.Children.Count==0)errors.Add(n.Id+": 空逻辑节点");
                if(n.Type is BehaviorNodeType.IsValid or BehaviorNodeType.StateChanged && !board.Definitions.Any(x=>x.Key==n.Text("variable")))errors.Add(n.Id+": 不存在的变量");
                if(n.Type==BehaviorNodeType.IsAvailable && !actions.ContainsKey(n.Text("action")) && !board.Definitions.Any(x=>x.Key==n.Text("variable")))errors.Add(n.Id+": 未注册能力");
                if(n.Type==BehaviorNodeType.HasEvent && (!Enum.TryParse<BehaviorNodeType>(n.Text("event"),out var eventType)||!BehaviorNodeKinds.IsEvent(eventType)))errors.Add(n.Id+": 未知事件");
                if(n.Type is BehaviorNodeType.Sequence or BehaviorNodeType.Selector or BehaviorNodeType.Parallel && n.Children.Count==0)errors.Add(n.Id+": 空组合节点");
                if(n.Type is BehaviorNodeType.Delay or BehaviorNodeType.Cooldown && (!n.Parameters.TryGetValue("seconds",out var seconds) || seconds.ValueKind!=JsonValueKind.Number || !seconds.TryGetDouble(out var t) || !double.IsFinite(t) || t<0 || t>86400))errors.Add(n.Id+": seconds 必须为 0–86400");
                if(n.Type==BehaviorNodeType.Parallel && n.Text("policy","All") is not("All" or "Any" or "Monitor"))errors.Add(n.Id+": Parallel policy=All/Any/Monitor");
                if(n.Type is BehaviorNodeType.Duration or BehaviorNodeType.Timeout && (!n.Parameters.TryGetValue("seconds",out var duration) || duration.ValueKind!=JsonValueKind.Number || !duration.TryGetDouble(out var dt) || !double.IsFinite(dt) || dt<0 || dt>86400))errors.Add(n.Id+": seconds 必须为 0–86400");
                if(BehaviorNodeKinds.IsComparison(n.Type))
                {
                    var d=board.Definitions.FirstOrDefault(x=>x.Key==n.Text("variable"));string op=n.Text("operator");
                    if(d==null)errors.Add(n.Id+": 不存在的变量");
                    if(op is not("Equal" or "NotEqual" or "GreaterThan" or "LessThan" or "Range" or "IsTrue" or "IsFalse" or "IsValid" or "IsInvalid"))errors.Add(n.Id+": 不支持的比较");
                    if(d!=null && op is not("IsValid" or "IsInvalid"))
                    {
                        if(op is "IsTrue" or "IsFalse"){if(d.Type!=BoardType.Boolean)errors.Add(n.Id+": 需要布尔变量");}
                        else if(!n.Parameters.TryGetValue("value",out var v) || d.Type switch{BoardType.Number=>v.ValueKind!=JsonValueKind.Number,BoardType.Boolean=>v.ValueKind is not(JsonValueKind.True or JsonValueKind.False),_=>v.ValueKind!=JsonValueKind.String})errors.Add(n.Id+": 比较值类型错误");
                        if(op is "GreaterThan" or "LessThan" or "Range" && d.Type!=BoardType.Number)errors.Add(n.Id+": 数值比较需要 Number");
                        if(op=="Range" && (!n.Parameters.TryGetValue("max",out var max) || max.ValueKind!=JsonValueKind.Number || n.Number("max")<n.Number("value")))errors.Add(n.Id+": 无效区间 max");
                        foreach(string key in new[]{"value","max"})if(d.Type==BoardType.Number && n.Parameters.TryGetValue(key,out var number) && number.ValueKind==JsonValueKind.Number && (!number.TryGetDouble(out var finite)||!double.IsFinite(finite)))errors.Add(n.Id+": 非有限数值");
                    }
                }
                if(n.Type==BehaviorNodeType.Action)
                {
                    if(!actions.TryGetValue(n.Text("action"),out var a))errors.Add(n.Id+": 不存在的动作");
                    else if(!a.Available)errors.Add(n.Id+": 动作不可用："+a.Description);
                    if(n.Parameters.TryGetValue("priority",out var p) && (p.ValueKind!=JsonValueKind.Number || !p.TryGetInt32(out _)))errors.Add(n.Id+": priority 应为整数");
                    foreach(string key in new[]{"text","path","module","mode"})if(n.Parameters.TryGetValue(key,out var v) && v.ValueKind!=JsonValueKind.String)errors.Add(n.Id+": "+key+" 必须为文本");
                    if(n.Text("action")=="PlaySound" && string.IsNullOrWhiteSpace(n.Text("path")))errors.Add(n.Id+": PlaySound 需要 path");
                    if(n.Parameters.TryGetValue("cooldown",out var cd) && (cd.ValueKind!=JsonValueKind.Number || !cd.TryGetDouble(out var secondsValue) || !double.IsFinite(secondsValue) || secondsValue<0))errors.Add(n.Id+": cooldown 必须为非负秒数");
                    if(n.Text("phrase").Length>0 && !CopilotVoiceBank.Phrases.Any(x=>x.Id==n.Text("phrase")&&x.Available))errors.Add(n.Id+": 台词不存在或缺少可靠事实来源");
                }
            }
            var roots=tree.Nodes.Where(x=>x?.Type==BehaviorNodeType.Root).ToArray();if(roots.Length!=1)errors.Add(path+": 必须且只能有一个 Root");
            var visiting=new HashSet<string>();var visited=new HashSet<string>();var parents=new Dictionary<string,int>();
            void Walk(string id)
            {
                if(!nodes.TryGetValue(id,out var node)){errors.Add(path+": 无效连接 "+id);return;}
                if(visiting.Count>128){errors.Add(path+": 节点嵌套超过 128 层");return;}if(!visiting.Add(id)){errors.Add(path+": 循环连接 "+id);return;}if(!visited.Add(id)){visiting.Remove(id);return;}
                foreach(string child in node.Children??[]){parents[child]=parents.GetValueOrDefault(child)+1;Walk(child);}
                if(node.Type==BehaviorNodeType.Subtree)
                {if(doc.Subtrees.TryGetValue(node.Text("tree"),out var sub))Inspect(sub,path+"/"+node.Text("tree"),depth+1);else errors.Add(node.Id+": Subtree 不存在");}
                visiting.Remove(id);
            }
            if(roots.Length==1)Walk(roots[0].Id);
            if(visited.Count!=nodes.Count)errors.Add(path+": 孤立节点");if(parents.Values.Any(x=>x>1))errors.Add(path+": 节点具有多个父级");stack.Remove(tree);
        }
        try{Inspect(doc,"Root",0);foreach(var (name,sub) in doc.Subtrees)if(!inspected.Contains(sub))Inspect(sub,name,0);}catch(Exception e) when(e is ArgumentException or InvalidOperationException or NullReferenceException){errors.Add("无效文档："+e.Message);}
        return errors.Distinct().ToArray();
    }
}
