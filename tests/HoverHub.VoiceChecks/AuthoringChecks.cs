using System.Text.Json;
using HoverHub.Core;

internal static class AuthoringChecks
{
    internal static CopilotAuthoringPackage Example()
    {
        BehaviorNode Compare(string id,string field,string op,object value)=>new(){Id=id,Type=BehaviorNodeType.Compare,Parameters=new(){["variable"]=JsonSerializer.SerializeToElement(field),["operator"]=JsonSerializer.SerializeToElement(op),["value"]=JsonSerializer.SerializeToElement(value)}};
        var root=new BehaviorNode{Id="root",Type=BehaviorNodeType.Root,Name="Custom Copilot",Children=["monitor"]};
        var monitor=new BehaviorNode{Id="monitor",Type=BehaviorNodeType.Parallel,Name="Monitor",Children=["sequence"],Parameters=new(){["policy"]=JsonSerializer.SerializeToElement("Monitor")}};
        var sequence=new BehaviorNode{Id="sequence",Type=BehaviorNodeType.Sequence,Name="Long climb voice",Children=["check","cooldown"]};
        var check=Compare("check","custom.climb.state","Equal","long_climb");
        var cooldown=new BehaviorNode{Id="cooldown",Type=BehaviorNodeType.Cooldown,Children=["say"],Parameters=new(){["seconds"]=JsonSerializer.SerializeToElement(60)}};
        var say=new BehaviorNode{Id="say",Type=BehaviorNodeType.Action,Name="Climb report",Parameters=new(){["action"]=JsonSerializer.SerializeToElement("SpeakCustom"),["speech"]=JsonSerializer.SerializeToElement("long_climb")}};
        return new()
        {
            Name="Long climb example",
            Machines=[new(){Id="climb",Name="持续爬升",Initial="normal",States=["normal","long_climb"],Transitions=
            [new(){From="normal",To="long_climb",ConfirmSeconds=60,All=[Compare("enter","flight.vertical_speed","GreaterThan",3)]},new(){From="long_climb",To="normal",ConfirmSeconds=2,All=[Compare("exit","flight.vertical_speed","LessThan",1)]}]}],
            Speech=[new(){Id="long_climb",Text="Still climbing. Keep our energy in check.",Locale="en-US",Priority=30,CooldownSeconds=60}],
            Tree=new(){Name="Custom long climb",Nodes=[root,monitor,sequence,check,cooldown,say]}
        };
    }
    internal static async Task Run(string[] args)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var original=BlackboardRegistry.Flight();var actions=new CopilotActionDispatcher();int spoken=0;
        actions.Register(new("SpeakCustom","test","",CopilotActionLifetime.Cancellable,false),(r,c)=>{Interlocked.Increment(ref spoken);return Task.FromResult(new CopilotActionResult(true));});
        var example=Example();var fallback=example.Tree!;
        Check(CopilotAuthoring.Validate(example,original,actions.Definitions,fallback).Length==0,"Example invalid");
        if(args.Contains("--export-authoring"))File.WriteAllText(args[Array.IndexOf(args,"--export-authoring")+1],CopilotAuthoring.Serialize(example));
        example=CopilotAuthoring.Parse(CopilotAuthoring.Serialize(example));
        var board=CopilotAuthoring.Registry(original,example.Machines);var states=new CustomStateRuntime(example.Machines);var epoch=DateTimeOffset.UtcNow;
        BoardSnapshot B(double t,double? climb=5,bool valid=true)=>board.Snapshot(epoch.AddSeconds(t),("flight.vertical_speed",climb,"test",BoardValidity.Valid),("telemetry.valid",valid,"test",BoardValidity.Valid));
        Check(states.Observe(B(0),0).Text("custom.climb.state")=="normal","Initial state missing");
        Check(states.Observe(B(59),59).Text("custom.climb.state")=="normal","Duration skipped");
        var active=states.Observe(B(60),60);Check(active.Text("custom.climb.state")=="long_climb","Duration transition missing");
        states.Observe(B(61,0),61);Check(states.Observe(B(62,2),62).Text("custom.climb.state")=="long_climb","Hysteresis broken");
        states.Observe(B(63,0),63);Check(states.Observe(B(65,0),65).Text("custom.climb.state")=="normal","Confirmed exit missing");
        Check(states.Observe(B(66,valid:false),66).Get("custom.climb.state")?.Value==null,"Telemetry loss retained custom state");
        Check(!states.Force("climb","long_climb",B(67,valid:false),67)&&!states.Force("flight","ground",B(67),67),"External state escaped declarations/telemetry gate");
        Check(states.Force("climb","long_climb",B(68),68)&&states.Observe(B(68),68).Text("custom.climb.state")=="long_climb","Declared manual state failed");
        var bad=example with{Speech=[example.Speech[0] with{Priority=100}]};Check(CopilotAuthoring.Validate(bad,original,actions.Definitions,fallback).Length>0,"Critical priority escalation accepted");
        bad=example with{Machines=[example.Machines[0] with{Id="flight.phase"}]};Check(CopilotAuthoring.Validate(bad,original,actions.Definitions,fallback).Length>0,"Builtin namespace override accepted");
        var wrong=example.Tree!.Copy();wrong.Nodes.Single(n=>n.Id=="say").Parameters["speech"]=JsonSerializer.SerializeToElement("missing");Check(CopilotAuthoring.Validate(example with{Tree=wrong},original,actions.Definitions,fallback).Length>0,"Unknown speech accepted");
        wrong=example.Tree.Copy();wrong.Nodes.Single(n=>n.Id=="say").Parameters["action"]=JsonSerializer.SerializeToElement("ExecuteScript");Check(CopilotAuthoring.Validate(example with{Tree=wrong},original,actions.Definitions,fallback).Length>0,"Non-whitelisted action accepted");
        try{CopilotAuthoring.Parse("{\"command\":\"run shell\"}");throw new Exception("Unknown property accepted");}catch(JsonException){}
        original.ReplaceCustom(CopilotAuthoring.Definitions(example.Machines));Check(original.Definitions.Any(d=>d.Key=="custom.climb.state"),"State variables not registered");original.ReplaceCustom([]);Check(!original.Definitions.Any(d=>d.Key.StartsWith("custom.",StringComparison.Ordinal))&&original.Definitions.Any(d=>d.Key=="flight.ias"),"Custom replacement touched builtins");
        using var runtime=new BehaviorTreeRuntime(board,actions);Check(runtime.Replace(example.Tree,out _),"Custom behavior not executable");runtime.Tick(active,0);await Task.Delay(30);runtime.Tick(active,.2);Check(spoken==1,"Custom speech action not dispatched");
        var queue=new CopilotQueue(()=>0);var cue=example.Speech[0].Cue(DateTimeOffset.UtcNow);queue.Submit(cue);queue.Submit(cue with{Id="duplicate"});Check(queue.Count==1,"Custom voice bypassed dedup/cooldown");queue.CancelCustomChannels();Check(queue.Count==0,"Reload did not cancel custom speech");
        queue=new CopilotQueue(()=>0);queue.Submit(cue);Check(queue.Take(DateTimeOffset.UtcNow,true,false,"natural")!=null,"Custom voice did not enter playback");queue.CancelCustomChannels();Check(queue.IsCancelled(cue.Id),"Reload left playing custom speech active");
        Console.WriteLine("PASS authoring: strict package validation, typed custom states, monotonic confirmation/hysteresis, unknown/stale gates, safe state forcing, whitelisted behavior actions and unified speech scheduling.");
    }
}
