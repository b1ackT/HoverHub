using System.Text.Json;
namespace HoverHub.Core;
public static class CopilotPresets
{
    public static string[] Names {get;}=["Flight Assistant","Cockpit Companion","Minimal Monitor","Map Explorer","Engaging"];
    public static BehaviorTreeDefinition Create(string name)
    {
        if(!Names.Contains(name))throw new ArgumentException("Unknown preset");
        var d=new BehaviorTreeDefinition{Name=name};
        BehaviorNode N(BehaviorNodeType t,string text,object? p=null,params BehaviorNode[] children)
        {var n=new BehaviorNode{Type=t,Name=text,Parameters=p==null?[]:JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(JsonSerializer.Serialize(p))!,Children=children.Select(x=>x.Id).ToList()};d.Nodes.Add(n);return n;}
        BehaviorNode Say(string id)=>N(BehaviorNodeType.Action,id,new{action="Speak",phrase=id});
        BehaviorNode Sustained(string phase,double seconds,string phrase)=>N(BehaviorNodeType.Sequence,"持续 "+phase+" · "+seconds+"s",null,N(BehaviorNodeType.Duration,"连续状态确认",new{seconds},N(BehaviorNodeType.AND,"有效遥测＋阶段",null,N(BehaviorNodeType.Condition,"实时有效",new{variable="telemetry.valid",@operator="IsTrue"}),N(BehaviorNodeType.StateEquals,phase,new{variable="flight.phase",@operator="Equal",value=phase}))),N(BehaviorNodeType.Cooldown,"情境播报间隔",new{seconds=180},Say(phrase)));
        var branches=new List<BehaviorNode>{N(BehaviorNodeType.OnTelemetryLost,"仪表中断",null,Say("telemetry.lost")),N(BehaviorNodeType.OnTelemetryRestored,"仪表恢复",null,Say("telemetry.restored"))};
        if(name=="Flight Assistant")
        {
            branches.Add(Sustained("Climb",60,"flight.long_climb"));
            branches.Add(N(BehaviorNodeType.Sequence,"燃油监控",null,N(BehaviorNodeType.Compare,"燃油阈值（可编辑）",new{variable="aircraft.fuel_percent",@operator="LessThan",value=10}),N(BehaviorNodeType.Cooldown,"提醒间隔",new{seconds=180},Say("fuel.low"))));
            branches.Add(N(BehaviorNodeType.Sequence,"辅助状态联动",null,N(BehaviorNodeType.OR,"返航或降落",null,N(BehaviorNodeType.StateEquals,"返航",new{variable="copilot.assistance",@operator="Equal",value="RTB"}),N(BehaviorNodeType.StateEquals,"降落",new{variable="copilot.assistance",@operator="Equal",value="Landing"})),N(BehaviorNodeType.Action,"已选机场引导",new{action="ShowAirportGuidance"})));
        }
        if(name=="Cockpit Companion")
        {
            branches.Add(Sustained("Climb",60,"flight.long_climb"));branches.Add(Sustained("Descent",45,"flight.long_descent"));branches.Add(Sustained("Cruise",180,"flight.steady_cruise"));
            branches.Add(N(BehaviorNodeType.OnKillConfirmed,"确认战果",null,Say("combat.confirmed")));
            branches.Add(N(BehaviorNodeType.Sequence,"巡航情境反馈",null,N(BehaviorNodeType.StateEquals,"已持续确认的推测巡航",new{variable="flight.phase",@operator="Equal",value="Cruise"}),N(BehaviorNodeType.Cooldown,"低频反馈",new{seconds=180},Say("flight.cruise"))));
        }
        if(name is "Flight Assistant" or "Cockpit Companion" or "Engaging")branches.Add(N(BehaviorNodeType.Sequence,"Engaging · 大过载＋超过 60° 大幅转向",null,N(BehaviorNodeType.Duration,"交战情境持续确认",new{seconds=1},N(BehaviorNodeType.Condition,"Engaging 估计成立",new{variable="combat.engaging",@operator="IsTrue"})),N(BehaviorNodeType.Cooldown,"交战台词间隔",new{seconds=60},N(BehaviorNodeType.Parallel,"HUD＋语音反馈",new{policy="All"},N(BehaviorNodeType.Action,"Engaging",new{action="ShowFeedback",text="Engaging · 大过载＋大幅转向"}),Say("combat.engaging")))));
        if(name=="Map Explorer")branches.Add(N(BehaviorNodeType.OnMapChanged,"地图变化",null,N(BehaviorNodeType.Action,"记录地图标记",new{action="SaveSample"})));
        N(BehaviorNodeType.Root,"Copilot V0.3",null,N(BehaviorNodeType.Parallel,"独立监控分支",new{policy="Monitor"},branches.ToArray()));
        int y=0;void Layout(BehaviorNode n,int depth){foreach(var c in n.Children)Layout(d.Nodes.First(x=>x.Id==c),depth+1);n.Position=new(){X=depth*250+20,Y=n.Children.Count==0?y++*120+20:n.Children.Average(c=>d.Nodes.First(x=>x.Id==c).Position.Y)};}
        Layout(d.Nodes.Single(x=>x.Type==BehaviorNodeType.Root),0);return d;
    }
}
