using HoverHub.Core;
internal static class AdaptiveHudChecks
{
    internal static void Run()
    {
        void Check(bool c,string why){if(!c)throw new Exception(why);}
        var p=OverlayAnchor.Resolve(0,0,1920,1040,400,80,.5,1);Check(p==(760,960),"1080p anchor incorrect");
        p=OverlayAnchor.Resolve(-2560,0,2560,1400,400,80,.5,1);Check(p==(-1480,1320),"Negative monitor origin incorrect");
        p=OverlayAnchor.Resolve(0,0,3840/1.5,2080/1.5,400,80,1,0);Check(Math.Abs(p.X-2160)<.01&&p.Y==0,"DPI logical work area anchor incorrect");
        var now=DateTimeOffset.UtcNow;var s=new WarThunderSnapshot(now,new(true,"aircraft","air",null,null,null,null,null),new("aircraft","Player","",.2,.3,1,0),[],"map",true,true,"running",0,0,[new("state","available",[])],[],null,null,new Dictionary<string,string>{{"H, m","32"},{"IAS, km/h","0"},{"TAS, km/h","0"},{"Vy, m/s","0"},{"gear, %","100"},{"Mfuel, kg","1000"}}){RunwayBounds=new(-50000,-50000,50000,50000)};
        var state=new FlightStateMachine();state.Update(s,null,true,now,0);Check(state.Update(s with{Time=now.AddSeconds(2),StateTime=now.AddSeconds(2)},null,true,now.AddSeconds(2),2).Phase==FlightPhase.Ground,"Stopped low aircraft still considered cruise");
        var view=AdaptiveMapView.Resolve(s,"ENGAGING",null);Check(view is{CenterX:.2,CenterY:.3,SpanMeters:80000},"Combat radius not 40 km around aircraft");
        Check(AdaptiveMapView.Resolve(s,"CLIMBING",null) is{CenterX:.5,CenterY:.5},"Climb did not show global map");
        var target=new FriendlyAirport("home","Home",30000,10000,null,new(.8,.6),0);var route=new ReturnFrame(now,"map",ReturnStage.RTB,"test"){Available=true,Target=target};
        view=AdaptiveMapView.Resolve(s,"RTB",route);Check(view!=null&&Math.Abs(view.CenterX-.5)<.001&&Math.Abs(view.CenterY-.45)<.001&&view.SpanMeters>=60000,"RTB view did not frame player-home segment");
        Check(AdaptiveMapView.Resolve(s with{Player=null},"RTB",route)==null,"Missing self position invented camera location");
        var wheel=new VoiceCommandWheel();wheel.SetGround(true);Check(wheel.PageItems.Any(i=>i.Command==VoiceCommand.GroundRepair)&&!wheel.PageItems.Any(i=>i.Command==VoiceCommand.RTB),"Tank wheel still exposes air commands");
        for(int i=0;i<10;i++)wheel.NextPage(-120);Check(wheel.PageItems.All(i=>i.State is not(CombatMissionPhase.RTB or CombatMissionPhase.APPROACHING or CombatMissionPhase.CLIMBING)),"Ground state page contains flight phases");
        wheel.SetGround(false);Check(wheel.Page==0&&wheel.PageItems.Any(i=>i.Command==VoiceCommand.Landing),"Aircraft wheel not restored");
        var budget=new UiRefreshBudget();int calls=0;for(int i=0;i<1000;i++)if(budget.Due("map",i/1000d,.25))calls++;Check(calls==4,"Low-performance map budget exceeded 4 Hz");Check(budget.Due("alerts",0,0),"UI budget blocked separate alert lane");
        Console.WriteLine("PASS adaptive HUD: normalized monitor placement/DPI units, stopped ground phase, return/combat/climb map framing and independent ground command wheel.");
    }
}
