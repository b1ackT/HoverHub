using System.Diagnostics;
using System.Text.Json;
namespace HoverHub.Core;
public enum CopilotActionLifetime { Instant,Cancellable,Service }
public sealed record CopilotActionDefinition(string Id,string Name,string Resource,CopilotActionLifetime Lifetime,bool RequiresTelemetry,bool Available=true,string Description="");
public sealed record CopilotActionResult(bool Success,string Reason="");
public sealed record CopilotActionRequest(BehaviorNode Node,BoardSnapshot Board,int Priority);
public sealed class CopilotActionDispatcher
{
    private sealed record Work(long Id,int Priority,CancellationTokenSource Cancel);
    private readonly object gate=new();private long sequence;
    private readonly Dictionary<string,(CopilotActionDefinition Definition,Func<CopilotActionRequest,CancellationToken,Task<CopilotActionResult>> Handler)> handlers=[];
    private readonly Dictionary<string,Work> resources=[];
    private readonly Dictionary<string,double> last=[];
    public IReadOnlyDictionary<string,CopilotActionDefinition> Definitions=>handlers.ToDictionary(x=>x.Key,x=>x.Value.Definition);
    public void Register(CopilotActionDefinition d,Func<CopilotActionRequest,CancellationToken,Task<CopilotActionResult>> h)=>handlers.Add(d.Id,(d,h));
    public Task<CopilotActionResult> Dispatch(BehaviorNode node,BoardSnapshot board,double now,CancellationToken ct)
    {
        lock(gate)
        {
            if(!handlers.TryGetValue(node.Text("action"),out var action) || !action.Definition.Available)return Task.FromResult(new CopilotActionResult(false,"动作不可用"));
            var d=action.Definition;if(d.RequiresTelemetry && !board.Bool("telemetry.valid"))return Task.FromResult(new CopilotActionResult(false,"实时数据无效"));
            string key=d.Id+":"+string.Join('|',node.Parameters.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value));
            double cooldown=Math.Clamp(node.Number("cooldown",3),0,86400);
            if(last.TryGetValue(key,out var used) && now-used<cooldown)return Task.FromResult(new CopilotActionResult(false,"动作去重／冷却"));
            int priority=(int)Math.Clamp(node.Number("priority",50),0,100);
            if(d.Resource.Length>0 && resources.TryGetValue(d.Resource,out var active))
            {if(active.Priority>=priority)return Task.FromResult(new CopilotActionResult(false,"资源忙："+d.Resource));active.Cancel.Cancel();}
            var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct);var work=new Work(++sequence,priority,cancel);
            if(d.Resource.Length>0)resources[d.Resource]=work;last[key]=now;
            if(last.Count>2048)foreach(string old in last.Keys.Take(256).ToArray())last.Remove(old);
            return Task.Run(async()=>
            {
                try{return await action.Handler(new(node,board,priority),cancel.Token).ConfigureAwait(false);}
                catch(OperationCanceledException){return new(false,"已取消");}
                catch(Exception ex){return new(false,"动作失败："+ex.Message);}
                finally{lock(gate){if(resources.TryGetValue(d.Resource,out var current) && current.Id==work.Id)resources.Remove(d.Resource);}cancel.Dispose();}
            },CancellationToken.None);
        }
    }
}
public sealed record BehaviorTrace(string Id,BehaviorStatus Status,string Reason,DateTimeOffset Time)
{public bool Active{get;init;}=true;}
public sealed class BehaviorTreeRuntime : IDisposable
{
    private sealed class Memory {public Task<CopilotActionResult>? Task;public CancellationTokenSource? Cancel;public double? Deadline;public double CooldownUntil;public bool Once;public bool Persistent;public BehaviorStatus? Terminal;public object? Previous;public bool Observed;public long EventSequence;public bool EventRunning;}
    private readonly object gate=new();private readonly BlackboardRegistry board;private readonly CopilotActionDispatcher dispatcher;
    private readonly Dictionary<string,Memory> memory=[];private readonly Dictionary<string,BehaviorTrace> traces=[];
    private readonly Dictionary<string,BehaviorTrace> history=[];
    private BehaviorTreeDefinition? document;
    private bool active;
    public BehaviorTreeRuntime(BlackboardRegistry b,CopilotActionDispatcher d){board=b;dispatcher=d;}
    public double TickHz{get{lock(gate)return document?.TickHz??5;}}
    public IReadOnlyDictionary<string,BehaviorTrace> Traces{get{lock(gate)return new Dictionary<string,BehaviorTrace>(traces);}}
    public IReadOnlyDictionary<string,BehaviorTrace> DebugTraces{get{lock(gate)return history.ToDictionary(x=>x.Key,x=>x.Value with{Active=traces.ContainsKey(x.Key)});}}
    public bool Replace(BehaviorTreeDefinition next,out string[] errors)
    {
        errors=BehaviorTreeValidator.Validate(next,board,dispatcher.Definitions);if(errors.Length>0)return false;
        var copy=next.Copy();lock(gate){Abort();memory.Clear();traces.Clear();history.Clear();document=copy;active=true;}return true;
    }
    public BehaviorStatus Tick(BoardSnapshot snapshot,double? monotonic=null)
    {
        lock(gate)
        {
            if(document==null || !active)return BehaviorStatus.Failure;double now=monotonic??Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
            var visited=new HashSet<string>();var current=new Dictionary<string,BehaviorTrace>();
            BehaviorStatus Evaluate(BehaviorTreeDefinition tree,string id,string prefix,int depth)
            {
                if(depth>128)return BehaviorStatus.Failure;
                var n=tree.Nodes.First(x=>x.Id==id);string key=prefix+id;visited.Add(key);
                if(!memory.TryGetValue(key,out var m))memory[key]=m=new();
                string why="";
                BehaviorStatus Child(int i)=>Evaluate(tree,n.Children[i],prefix,depth+1);
                void ResetChildren()
                {
                    void Reset(string child){if(memory.TryGetValue(prefix+child,out var cm)){if(!cm.Persistent){cm.Cancel?.Cancel();cm.Task=null;}cm.Deadline=null;cm.Terminal=null;cm.Once=false;}foreach(var c in tree.Nodes.First(x=>x.Id==child).Children)Reset(c);}
                    foreach(var child in n.Children)Reset(child);
                }
                BehaviorStatus result;
                if(BehaviorNodeKinds.IsEvent(n.Type))
                {
                    var e=snapshot.Events.LastOrDefault(x=>x.Name==n.Type.ToString() && x.Sequence>m.EventSequence && x.Expires>snapshot.Time);
                    if(e!=null){m.EventSequence=e.Sequence;m.EventRunning=true;ResetChildren();}
                    if(!m.EventRunning){current[key]=new(key,BehaviorStatus.Failure,"等待新事件",snapshot.Time);return BehaviorStatus.Failure;}
                    result=Child(0);if(result!=BehaviorStatus.Running)m.EventRunning=false;
                    current[key]=new(key,result,"事件 #"+m.EventSequence,snapshot.Time);return result;
                }
                switch(n.Type)
                {
                    case BehaviorNodeType.Root:result=Child(0);break;
                    case BehaviorNodeType.AND:
                    case BehaviorNodeType.Sequence:
                        result=BehaviorStatus.Success;for(int i=0;i<n.Children.Count;i++){result=Child(i);if(result!=BehaviorStatus.Success)break;}break;
                    case BehaviorNodeType.OR:
                    case BehaviorNodeType.Selector:
                        result=BehaviorStatus.Failure;for(int i=0;i<n.Children.Count;i++){result=Child(i);if(result!=BehaviorStatus.Failure)break;}break;
                    case BehaviorNodeType.Parallel:
                        if(m.Terminal is BehaviorStatus terminal){result=terminal;why="Parallel 终止结果（等待分支重新激活）";break;}
                        var earlier=new HashSet<string>(visited);
                        var results=Enumerable.Range(0,n.Children.Count).Select(Child).ToArray();string policy=n.Text("policy","All");
                        result=policy=="Monitor"?BehaviorStatus.Running:policy=="Any"?(results.Contains(BehaviorStatus.Success)?BehaviorStatus.Success:results.All(x=>x==BehaviorStatus.Failure)?BehaviorStatus.Failure:BehaviorStatus.Running)
                            :results.Contains(BehaviorStatus.Failure)?BehaviorStatus.Failure:results.All(x=>x==BehaviorStatus.Success)?BehaviorStatus.Success:BehaviorStatus.Running;
                        if(result!=BehaviorStatus.Running)foreach(string child in visited.Except(earlier).ToArray())
                            if(memory.TryGetValue(child,out var active) && !active.Persistent && active.Task is{IsCompleted:false})active.Cancel?.Cancel();
                        if(result!=BehaviorStatus.Running)m.Terminal=result;
                        why="Parallel "+policy;break;
                    case BehaviorNodeType.Compare:
                    case BehaviorNodeType.StateEquals:
                    case BehaviorNodeType.Condition:
                        var v=snapshot.Get(n.Text("variable"));string op=n.Text("operator");bool valid=v?.Validity==BoardValidity.Valid && v.Value!=null;
                        bool pass=op=="IsValid"?valid:op=="IsInvalid"?!valid:false;
                        if(valid && op is not("IsValid" or "IsInvalid"))
                        {
                            if(op is "IsTrue" or "IsFalse")pass=v!.Value is bool b && b==(op=="IsTrue");
                            else if(v!.Value is double number)pass=op switch{"GreaterThan"=>number>n.Number("value"),"LessThan"=>number<n.Number("value"),"Range"=>number>=n.Number("value")&&number<=n.Number("max"),"Equal"=>number==n.Number("value"),"NotEqual"=>number!=n.Number("value"),_=>false};
                            else{string actual=v.Value is bool b?b.ToString():v.Value!.ToString()!;var desired=n.Parameters["value"];string expected=desired.ValueKind is JsonValueKind.True or JsonValueKind.False?desired.GetBoolean().ToString():desired.GetString()??"";pass=op=="NotEqual"?actual!=expected:actual==expected;}
                        }
                        why=$"{n.Text("variable")} {op}: {(valid?v!.Value:"Unknown")} → {pass}";result=pass?BehaviorStatus.Success:BehaviorStatus.Failure;break;
                    case BehaviorNodeType.IsValid:result=snapshot.Get(n.Text("variable")) is{Validity:BoardValidity.Valid,Value:not null}?BehaviorStatus.Success:BehaviorStatus.Failure;break;
                    case BehaviorNodeType.IsAvailable:
                        var availability=snapshot.Get(n.Text("variable"));bool available=availability is{Validity:BoardValidity.Valid,Value:not null}&&availability.Value is not false;
                        result=(n.Text("action").Length>0?dispatcher.Definitions.GetValueOrDefault(n.Text("action"))?.Available==true:available)?BehaviorStatus.Success:BehaviorStatus.Failure;break;
                    case BehaviorNodeType.StateChanged:
                        var changed=snapshot.Get(n.Text("variable"));bool known=changed is{Validity:BoardValidity.Valid,Value:not null};result=known&&m.Observed&&!Equals(m.Previous,changed!.Value)?BehaviorStatus.Success:BehaviorStatus.Failure;m.Observed=known;m.Previous=known?changed!.Value:null;break;
                    case BehaviorNodeType.HasEvent:
                        var found=snapshot.Events.LastOrDefault(x=>x.Name==n.Text("event")&&x.Sequence>m.EventSequence&&x.Expires>snapshot.Time);result=found!=null?BehaviorStatus.Success:BehaviorStatus.Failure;if(found!=null)m.EventSequence=found.Sequence;break;
                    case BehaviorNodeType.Duration:
                        result=Child(0);if(result==BehaviorStatus.Success){m.Deadline??=now+n.Number("seconds");result=now>=m.Deadline?BehaviorStatus.Success:BehaviorStatus.Running;why=$"持续条件 {Math.Max(0,n.Number("seconds")-(m.Deadline.Value-now)):0.0}/{n.Number("seconds"):0.0}s";}else{m.Deadline=null;why="条件中断，持续计时已清零";}break;
                    case BehaviorNodeType.Timeout:
                        m.Deadline??=now+n.Number("seconds");if(now>=m.Deadline){ResetChildren();result=BehaviorStatus.Failure;why="Timeout，已取消子节点";}else{result=Child(0);if(result!=BehaviorStatus.Running)m.Deadline=null;}break;
                    case BehaviorNodeType.NOT:
                    case BehaviorNodeType.Inverter:result=Child(0) switch{BehaviorStatus.Success=>BehaviorStatus.Failure,BehaviorStatus.Failure=>BehaviorStatus.Success,_=>BehaviorStatus.Running};break;
                    case BehaviorNodeType.Delay:
                        m.Deadline??=now+n.Number("seconds");result=now<m.Deadline?BehaviorStatus.Running:Child(0);why="Delay monotonic";break;
                    case BehaviorNodeType.Once:
                        if(m.Once)result=BehaviorStatus.Success;else{result=Child(0);if(result==BehaviorStatus.Success)m.Once=true;}break;
                    case BehaviorNodeType.Cooldown:
                        if(now<m.CooldownUntil){result=BehaviorStatus.Failure;why="Cooldown";}else{result=Child(0);if(result==BehaviorStatus.Success)m.CooldownUntil=now+n.Number("seconds");}break;
                    case BehaviorNodeType.Subtree:
                        var sub=document.Subtrees[n.Text("tree")];result=Evaluate(sub,sub.Nodes.Single(x=>x.Type==BehaviorNodeType.Root).Id,key+"/",depth+1);break;
                    case BehaviorNodeType.Action:
                        var definition=dispatcher.Definitions[n.Text("action")];
                        m.Persistent=definition.Lifetime==CopilotActionLifetime.Service;
                        if(definition.RequiresTelemetry && !snapshot.Bool("telemetry.valid")){m.Cancel?.Cancel();m.Task=null;result=BehaviorStatus.Failure;why="遥测失效，暂停动作";break;}
                        if(m.Task==null){m.Cancel?.Dispose();m.Cancel=new();m.Task=dispatcher.Dispatch(n,snapshot,now,m.Cancel.Token);}
                        if(!m.Task.IsCompleted){result=BehaviorStatus.Running;why="动作执行中";}
                        else{var answer=m.Task.GetAwaiter().GetResult();result=answer.Success?BehaviorStatus.Success:BehaviorStatus.Failure;why=answer.Reason;if(!answer.Success)m.Task=null;}break;
                    default:result=BehaviorStatus.Failure;why="未知节点";break;
                }
                current[key]=new(key,result,why,snapshot.Time);return result;
            }
            BehaviorStatus final;
            try{final=Evaluate(document,document.Nodes.Single(x=>x.Type==BehaviorNodeType.Root).Id,"",0);}
            catch(Exception ex){final=BehaviorStatus.Failure;current["runtime"]=new("runtime",final,ex.Message,snapshot.Time);}
            foreach(var (key,m) in memory)if(!visited.Contains(key)){if(!m.Persistent){m.Cancel?.Cancel();m.Task=null;}m.Deadline=null;m.Terminal=null;}
            traces.Clear();foreach(var entry in current){traces[entry.Key]=entry.Value;history[entry.Key]=entry.Value;}return final;
        }
    }
    public void Pause(){lock(gate){active=false;Abort();traces.Clear();}}
    private void Abort(){foreach(var m in memory.Values){m.Cancel?.Cancel();m.Task=null;m.Deadline=null;}}
    public void Dispose(){Pause();foreach(var m in memory.Values)m.Cancel?.Dispose();}
}
public static class DefaultCopilotTree
{
    public static BehaviorTreeDefinition Create()
    {
        var d=new BehaviorTreeDefinition();
        BehaviorNode N(BehaviorNodeType type,string name,object? p=null,params BehaviorNode[] children)
        {var n=new BehaviorNode{Type=type,Name=name,Parameters=p==null?[]:JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(JsonSerializer.Serialize(p))!,Children=children.Select(x=>x.Id).ToList()};d.Nodes.Add(n);return n;}
        var offline=N(BehaviorNodeType.Sequence,"Telemetry Monitor",null,N(BehaviorNodeType.Condition,"遥测无效",new{variable="telemetry.valid",@operator="IsFalse"}),N(BehaviorNodeType.Once,"本次运行一次",null,N(BehaviorNodeType.Action,"断线提醒",new{action="ShowNotification",text="遥测无效，实时引导已暂停。"})));
        var landing=N(BehaviorNodeType.Sequence,"Landing Mode",null,N(BehaviorNodeType.Condition,"降落模式",new{variable="copilot.mode",@operator="Equal",value="landing"}),N(BehaviorNodeType.Action,"机场引导",new{action="ShowAirportGuidance"}));
        var takeoff=N(BehaviorNodeType.Sequence,"Takeoff",null,N(BehaviorNodeType.Condition,"起飞阶段",new{variable="flight.phase",@operator="Equal",value="Takeoff"}),N(BehaviorNodeType.Action,"起飞 HUD",new{action="ShowHUDModule",module="warthunder"}));
        var flight=N(BehaviorNodeType.Selector,"Flight Information",null,landing,takeoff,N(BehaviorNodeType.Action,"默认 HUD",new{action="ShowHUDModule",module="warthunder"}));
        var fuel=N(BehaviorNodeType.Sequence,"Aircraft Monitor",null,N(BehaviorNodeType.Condition,"燃油数据有效",new{variable="aircraft.fuel_percent",@operator="IsValid"}),N(BehaviorNodeType.Condition,"低燃油阈值",new{variable="aircraft.fuel_percent",@operator="LessThan",value=20}),N(BehaviorNodeType.Cooldown,"提示间隔",new{seconds=60},N(BehaviorNodeType.Action,"燃油提醒",new{action="ShowNotification",text="燃油低于设定阈值，请关注返航。",cooldown=60})));
        N(BehaviorNodeType.Root,"Copilot V0.1",null,N(BehaviorNodeType.Parallel,"独立服务分支",new{policy="Monitor"},offline,flight,fuel));
        var root=d.Nodes.Single(x=>x.Type==BehaviorNodeType.Root);int index=0;void Layout(BehaviorNode n,int depth){foreach(string child in n.Children)Layout(d.Nodes.First(x=>x.Id==child),depth+1);n.Position=new(){X=depth*250+20,Y=n.Children.Count==0?index++*120+20:n.Children.Average(id=>d.Nodes.First(x=>x.Id==id).Position.Y)};}Layout(root,0);return d;
    }
}
