using HoverHub.Core;
internal static class FollowupChecks
{
    internal static void Run()
    {
        void Check(bool c,string m){if(!c)throw new Exception(m);}
        var now=DateTimeOffset.UtcNow;var cue=new CopilotCue("a","a","a",30,now.AddSeconds(20));
        Check(!CopilotQueue.ShouldPreempt(cue,70)&&CopilotQueue.ShouldPreempt(cue,80)&&!CopilotQueue.ShouldPreempt(cue with{Priority=80},80),"Routine speech interrupted current speech");
        double monotonic=0;var finishQueue=new CopilotQueue(()=>monotonic);var over=new CopilotCue("over","aircraft:high_g","Over G!",80,now.AddSeconds(10));finishQueue.Submit(over);finishQueue.Take(now,false,false,"natural");finishQueue.CancelPendingChannel("aircraft:high_g");Check(!finishQueue.IsCancelled(over.Id),"Brief G recovery chopped an already playing warning");finishQueue.Complete(over.Id,true);monotonic=2;finishQueue.Submit(over with{Id="queued"});finishQueue.CancelPendingChannel("aircraft:high_g");Check(finishQueue.Count==0,"Recovered pending G warning survived");
        var entry=new InformationEntry{Category="system",Source="ChatGPT",Title="Private title",Body="Secret body",Created=now,Level="basic"};
        Check(NotificationSpeech.Build(entry,false,"en-US",now) is{} n&&!n.Text.Contains("Private")&&!n.Text.Contains("Secret"),"Notification privacy ignored");Check(NotificationSpeech.Build(entry,true,"en-US",now)!.Text.Contains("Secret"),"Enabled message body omitted");entry.Level="ignore";Check(NotificationSpeech.Build(entry,true,"en-US",now)==null,"Ignored notice read");
        WarThunderSnapshot S(double x,double t)=>new(now.AddSeconds(t),new(true,"plane","air",null,null,null,null,null),new("aircraft","Player","",x,.5,1,0),[new("respawn_base_fighter","respawn_base_fighter","#ff0000",.5,.5,null,null)],"map",true,true,"running",0,0,[new("state","available",[])],[]){RunwayBounds=new(0,0,10000,20000)};
        var map=new MapVoiceMonitor();var first=map.Observe(S(.5,0),now,0);Check(first.Single().Phrase=="map.spawn_near","Stationary spawn declared passing");Check(map.Observe(S(.5,.2),now.AddSeconds(.2),.2).Length==0,"Landmark repeated while stationary");Check(map.Observe(S(.501,.4),now.AddSeconds(.4),.4).Single().Phrase=="map.spawn_passing","Moving past spawn not announced");Check(map.Observe(null,now,1).Length==0&&map.Nearby.Length==0,"Stale map retained");
        var own=S(.5,0) with{Objects=[new("respawn_base_tank","","#174DFF",.5,.5,null,null)]};
        Check(new MapVoiceMonitor().Observe(own,now,0).Length==0,"Own blue spawn still announced");
        Check(new MapVoiceMonitor().Observe(own with{Objects=[own.Objects[0] with{Color=""}]},now,0).Length==0,"Initial nearby uncoloured spawn still announced");
        var objective=S(.5,0) with{Objects=[new("capture_zone","","",.5,.5,null,null)]};
        Check(new MapVoiceMonitor().Observe(objective with{Vehicle=objective.Vehicle with{Army="tank"}},now,0).Length==0,"Ground objective still announced");
        Check(new MapVoiceMonitor().Observe(objective,now,0).Single().Kind=="objective","Air objective reminder was removed");
        var board=BlackboardRegistry.Flight();var monitor=new AircraftAlertMonitor();var profile=new AircraftAlertProfile{MinAltitudeMsl=500,MaxSinkRate=20,MaxGearIas=300};
        BoardSnapshot B(double t)=>board.Snapshot(now.AddSeconds(t),("telemetry.valid",true,"test",BoardValidity.Valid),("aircraft.type","plane","test",BoardValidity.Valid),("flight.phase","Descent","test",BoardValidity.Valid),("flight.altitude",200d,"test",BoardValidity.Valid),("flight.vertical_speed",-30d,"test",BoardValidity.Valid),("flight.ias",400d,"test",BoardValidity.Valid),("aircraft.gear",100d,"test",BoardValidity.Valid));
        monitor.Update(B(0),profile,0);var result=monitor.Update(B(1.1),profile,1.1);Check(result.Events.Any(e=>e.Id=="low_altitude")&&result.Events.Any(e=>e.Id=="sink_rate")&&result.Events.Any(e=>e.Id=="gear_speed"),"Configured extra warnings missing");
        Console.WriteLine("PASS specific warnings, routine no-preemption, notification privacy and map landmark stationary/moving/stale transitions.");
    }
}
