using HoverHub.Core;
internal static class BattlefieldChecks
{
    internal static void Run()
    {
        void Check(bool c,string m){if(!c)throw new Exception(m);}
        var epoch=DateTimeOffset.UtcNow;var registry=BlackboardRegistry.Flight();
        BoardSnapshot B(double t,bool valid=true,string assistance="Normal",string phase="Cruise")=>registry.Snapshot(epoch.AddSeconds(t),("telemetry.valid",valid,"状态机",BoardValidity.Valid),("aircraft.type","jet","8111",BoardValidity.Valid),("copilot.assistance",assistance,"用户",BoardValidity.Valid),("flight.phase",phase,"状态机",BoardValidity.Valid));
        WarThunderSnapshot S(double t,double x,string map="map")=>new(epoch.AddSeconds(t),new(true,"jet","air",null,null,null,null,null),new("aircraft","Player","",x,.5,1,0),[],map,true,true,"running",0,0,[new("state","available",[])],[]){RunwayBounds=new(0,0,100000,200000),Airfields=[new(.1,.5),new(.9,.5),new(.2,.6)]};
        AircraftEngagement M(bool big)=>new(big,null,null,false,0,""){TurnDegrees=big?100:0};
        var monitor=new BattlefieldStateMachine();var events=new List<string>();BattlefieldState r=null!;double t=0,x=.1;
        void Step(double dx,bool large=false){r=monitor.Update(S(t,x),B(t),M(large),t);if(r.Phrase!=null)events.Add(r.Phrase);t+=.4;x+=dx;}
        for(int i=0;i<10;i++)Step(.001);Check(r.Aspect==BattlefieldAspect.Inbound&&events.Count==0,"First inbound emitted Going hot");Check(r.CenterX==50000&&r.CenterY==100000,"Airport midpoint/axis metres incorrect");
        for(int i=0;i<10;i++)Step(-.001,true);Check(r.Aspect==BattlefieldAspect.Cold&&events.SequenceEqual(new[]{"combat.going_cold"}),"Abrupt inbound-to-outbound did not become cold exactly once");
        for(int i=0;i<10;i++)Step(.001,true);Check(r.Aspect==BattlefieldAspect.Hot&&events.Last()=="combat.going_hot"&&events.Count==2,"Confirmed away-and-return did not become hot");
        Check(r.HomeX==10000&&r.OppositeX==90000,"Airport reference moved with aircraft");
        r=monitor.Update(S(t,x) with{MapValid=false},B(t),M(true),t);Check(r.Aspect==BattlefieldAspect.Unknown&&!r.Available&&r.Phrase==null,"Missing position retained tactical state");
        monitor=new();t=0;x=.1;events.Clear();for(int i=0;i<10;i++)Step(-.001);Check(events.Count==0&&r.Aspect==BattlefieldAspect.Outbound,"Initial outbound announced cold");for(int i=0;i<10;i++)Step(.001,true);Check(events.SequenceEqual(new[]{"combat.going_hot"}),"Initial confirmed outbound return should be hot");
        monitor=new();t=0;x=.1;events.Clear();for(int i=0;i<10;i++)Step(.001);for(int i=0;i<10;i++)Step(-.001);Check(events.Count==0,"Gentle direction change announced cold");
        monitor=new();r=monitor.Update(S(0,.5),B(0),M(true),0);Check(!r.Available&&r.CenterX==null,"Mid-flight connection guessed spawn airport");
        r=monitor.Update(S(.4,.1) with{Airfields=[new(.1,.5)]},B(.4),M(true),.4);Check(!r.Available,"Single airport fabricated opposite airport");
        monitor=new();t=0;x=.1;events.Clear();for(int i=0;i<100;i++)Step(.004);for(int i=0;i<12;i++)Step(.004);Check(events.Count==0,"Straight flight through battlefield center announced Cold");
        monitor=new();t=0;x=.1;events.Clear();for(int i=0;i<100;i++)Step(.004);for(int i=0;i<14;i++)Step(-.004,true);Check(events.Contains("combat.going_cold"),"Turning inside center lost inbound history and failed to announce departure Cold");
        var crossing=new BattlefieldStateMachine();crossing.Update(S(0,.1),B(0),M(false),0);r=crossing.Update(S(.4,.501),B(.4),M(true),.4);Check(r.Phrase==null,"Teleport/center fly-through announced cold");
        var gate=new CombatSortieGate();Check(gate.Update(S(0,.1),true,0),"Initial live gate");Check(!gate.Update(S(1,.11),true,1)&&gate.Dead,"Own death did not suspend");Check(!gate.Update(S(1.4,.111),true,1),"Wreck frame resumed sortie");gate.Update(null,false,1);Check(!gate.Update(S(2,.1) with{MapValid=false},true,1),"Respawn without map resumed");Check(gate.Update(S(3,.1),true,1)&&gate.JustResumed&&!gate.Dead,"Respawn did not resume");
        var mission=new CombatMissionStateMachine();var unknown=new BattlefieldState(BattlefieldAspect.Unknown,"");Check(mission.Update(B(0),M(false),unknown,false,0).Phase==CombatMissionPhase.ENTRY,"Entry missing");Check(mission.Update(B(1,phase:"Climb"),M(false),unknown,false,1).Phase==CombatMissionPhase.CLIMBING,"Climbing missing");Check(mission.Update(B(2),M(false),new(BattlefieldAspect.Cold,""),false,2).Phase==CombatMissionPhase.ENGAGING,"Cold not under Engaging");Check(mission.Update(B(3,assistance:"RTB"),M(true),unknown,false,3).Phase==CombatMissionPhase.RTB,"RTB priority");Check(mission.Update(B(4,assistance:"RTB"),M(true),unknown,true,4).Phase==CombatMissionPhase.DEAD,"Dead priority");
        Check(!LocalVoiceCommandRouter.Match("winchester",.8).Accepted&&LocalVoiceCommandRouter.Match("winchester",.9).Command==VoiceCommand.Winchester,"Winchester confidence gate");
        var q=new CopilotQueue();q.Submit(new("auto","auto","Going cold.",60,DateTimeOffset.UtcNow.AddSeconds(5)));Check(q.Take(DateTimeOffset.UtcNow,true,false,"natural",true)==null,"Dead gate played automatic voice");q.Submit(new("query","query","Status.",70,DateTimeOffset.UtcNow.AddSeconds(5)){PlayerRequest=true});Check(q.Take(DateTimeOffset.UtcNow,true,false,"natural",true)?.Id=="query","Dead gate blocked explicit player query");
        Console.WriteLine("PASS battlefield state machine: locked inferred airports/midpoint, actual track, no first hot, maneuver-gated cold/return hot, initial outbound return, no gentle-turn chatter, invalid/one-airport/mid-flight fallback, death/respawn and mission phases.");
    }
}
