using HoverHub.Core;
internal static class SessionEvidenceChecks
{
    internal static void Run()
    {
        void Check(bool c,string why){if(!c)throw new Exception(why);}
        var t=DateTimeOffset.UtcNow;
        WarThunderSnapshot Sample(double seconds,double h=1000,double fuel=1000,double speed=700,double vs=0)=>new(t.AddSeconds(seconds),new(true,"F15","air",null,null,null,null,null),null,[],"map",true,true,"running",0,0,[new("state","available",[],Valid:true)],[],null,null,new Dictionary<string,string>{{"IAS, km/h",speed.ToString()},{"TAS, km/h",speed.ToString()},{"H, m",h.ToString()},{"Vy, m/s",vs.ToString()},{"Mfuel, kg",fuel.ToString()},{"Mfuel0, kg","5000"}}){StateTime=t.AddSeconds(seconds)};
        var menu=Sample(0,32,0,0);var machine=new FlightStateMachine();
        Check(!CopilotDrivingEvidence.Available(menu,t)&&machine.Update(menu,null,true,t,0).Lifecycle!="Active","Captured valid/running menu zero state activated fuel alerts");
        Check(CopilotDrivingEvidence.Available(Sample(1,300,0,400),t.AddSeconds(1)),"Out-of-fuel glide incorrectly treated as menu");
        Check(CopilotDrivingEvidence.Available(Sample(1,32,3000,0),t.AddSeconds(1)),"Fueled aircraft stopped on runway blocked");
        Check(machine.Update(Sample(1),null,true,t.AddSeconds(1),1).Lifecycle=="Active","Entry with actual flight data not detected");
        Check(machine.Update(Sample(2) with{MissionStatus="success"},null,true,t.AddSeconds(2),2).Lifecycle=="Ended","Explicit end ignored");
        Check(!CopilotDrivingEvidence.Available(Sample(2) with{MissionStatus="success"},t.AddSeconds(2)),"End with valid leftovers accepted");
        var gate=new CombatSortieGate();gate.Update(Sample(0),true,0);gate.Update(null,false,0);gate.Update(Sample(1),true,0);Check(!gate.JustResumed,"Brief network loss reset RTB/sortie");
        gate.Update(Sample(1.5,1020,995,700,40),true,0);Check(!gate.JustResumed,"Normal climb treated as spawn");
        gate.Update(Sample(2,4000,4000),true,0);Check(gate.JustResumed,"Altitude discontinuity plus refill failed to detect entry");
        gate.Update(Sample(2.5,4000,3990),true,1);Check(gate.Dead,"Death gate did not hold");gate.Update(null,false,1);
        gate.Update(Sample(3,1000,5000),true,1);Check(gate.Dead,"Altitude-only respawn skipped sustained confirmation");
        gate.Update(Sample(4.1,1000,4990),true,1);Check(!gate.Dead&&gate.JustResumed,"Respawn without map marker not detected from altitude/recovery evidence");
        var q=new CopilotQueue();q.Submit(new("auto","phrase:fuel.critical","Fuel critical",100,t.AddSeconds(10)));q.Submit(new("query","request:Status","unavailable",70,t.AddSeconds(10)){PlayerRequest=true});q.Submit(new("notice","notification:test","message",30,t.AddSeconds(10)));q.CancelAutomaticPending();Check(q.Count==2&&q.Take(t,true,false,"natural")?.Id=="query","End cleanup dropped player query/desktop notification or retained automatic fuel");
        Console.WriteLine("PASS session evidence: captured valid/running menu residue, explicit end, fueled runway/empty-tank glide, re-entry vs network recovery, map-less respawn confirmation and auto-only queue cleanup.");
    }
}
