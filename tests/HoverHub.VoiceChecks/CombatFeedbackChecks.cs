using System.Net;
using System.Diagnostics;
using HoverHub.Core;

internal static class CombatFeedbackChecks
{
    internal static async Task Run()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(CombatOverlayOptions.Validate(new()).Length==0,"Default overlay options invalid");
        Check(CombatOverlayOptions.Validate(new(){MarkerSeconds=double.NaN,InfoSeconds=-1,MarkerStyle="invalid"}).Length==3,"Invalid overlay options accepted");
        Check(CombatOverlayOptions.Validate(new(){MarkerStyle="custom",MarkerImage="relative.png"}).Length>0,"Relative custom path accepted");
        var now=DateTimeOffset.UtcNow;var presentation=new HudPresentation();
        presentation.Submit("message","system","ChatGPT","正常通知","正文",true,6,now);
        var feedback=presentation.SubmitFeedback("flight","Over G!","",1.2,now.AddSeconds(1));
        Check(presentation.Current(now.AddSeconds(1))?.Transient==true,"Feedback not presented on shared host");
        Check(presentation.Current(now.AddSeconds(2.3)) is{Id:"message",Transient:false},"Notification not restored after short feedback");
        Check(presentation.Current(now.AddSeconds(6.8))?.Id=="message","Feedback consumed notification dwell");
        Check(presentation.Current(now.AddSeconds(7.3))==null,"Notification no longer expires");
        var history=new InformationCenter();history.Publish("system","test","message","",new(),now);history.Publish("kill","test","old kill","",new(),now);history.RemoveLegacyFeedback();Check(history.History.Count==1&&history.History[0].Unread,"Cleanup removed ordinary notification");
        var fuel=new FuelVoiceGate();Check(fuel.Observe(15,true,0)==null&&fuel.Observe(15,true,10)==null,"Fuel still too early");
        fuel.Observe(9,true,11);Check(fuel.Observe(9,true,14)=="fuel.low","Low fuel confirmation missing");
        Check(fuel.Observe(9,true,100)==null&&fuel.Observe(9,true,194)=="fuel.low","Low fuel repeat cadence incorrect");
        fuel.Observe(2,true,200);Check(fuel.Observe(2,true,203)=="fuel.critical","Critical fuel not independently escalated");
        fuel.Observe(null,false,204);fuel.Observe(2,true,205);Check(fuel.Observe(2,true,208)==null,"Telemetry hiccup repeats fuel warning");
        var availability=new TelemetryVoiceGate();availability.Observe(true,0);availability.Observe(false,.1);Check(availability.Observe(true,.5)==null,"Transient read outage spoke disconnected");availability.Observe(false,1);Check(availability.Observe(false,2.3)==false,"Sustained outage not reported");availability.Observe(true,2.4);Check(availability.Observe(true,3.7)==true,"Recovery not confirmed");
        var record=new WarThunderHudEvent("damage",1,1,"Pilot (F-15E) 击落了 Enemy (Su-30SM2)"){Weapon="AIM-9M"};
        var combat=CombatFeedback.Parse(record,"Pilot");Check(combat is{Target:"Enemy",Vehicle:"Su-30SM2",Weapon:"AIM-9M",PlayerIdentityKnown:true},"Confirmed kill details lost");Check(CombatFeedback.Parse(record,"Other")==null,"Other player's kill accepted");Check(CombatFeedback.Parse(record with{Weapon=null},"Pilot")?.Weapon==null,"Missing weapon fabricated");
        Check(CombatFeedback.Parse(record with{Message="Pilot (F-15E) 击落了 试驾靶机",Weapon=null},"Pilot") is{Kind:"击落",Vehicle:null,PlayerIdentityKnown:false},"Trial aircraft target lost or invented identity");
        var groundRecord=new WarThunderHudEvent("damage",20,30,"Pilot (Leopard 2A7V) 击毁了 EnemyTank (T-80BVM)"){Weapon="DM53"};
        Check(CombatFeedback.Parse(groundRecord,"Pilot") is{Target:"EnemyTank",Vehicle:"T-80BVM",Weapon:"DM53",Kind:"击毁"},"Ground kill lost vehicle/weapon or excluded from COD path");
        var groundRating=new CombatAccoladeTracker();groundRating.Observe(groundRecord,"Pilot");Check(groundRating.Observe(groundRecord with{Id=21,ServerTime=34},"Pilot") is{RapidKills:2,Accolade:"DOUBLE KILL · 双杀"},"Ground multi-kill rating absent");
        var accolades=new CombatAccoladeTracker();
        WarThunderHudEvent K(long id,long? seconds)=>record with{Id=id,ServerTime=seconds};
        Check(accolades.Observe(K(1,10),"Pilot") is{ObservedStreak:1,StreakStartKnown:false},"Initial streak falsely confirmed");
        Check(accolades.Observe(K(2,15),"Pilot") is{RapidKills:2,Accolade:"DOUBLE KILL · 双杀"},"Double kill not rated");
        Check(accolades.Observe(K(3,22),"Pilot") is{RapidKills:3,Accolade:"TRIPLE KILL · 三杀"},"Triple kill not rated");
        Check(accolades.Observe(K(4,40),"Pilot") is{RapidKills:1,ObservedStreak:4},"Delayed kill mistaken for multikill");
        Check(accolades.Observe(K(5,50),"Pilot") is{ObservedStreak:5,Accolade:"RAMPAGE · 火力全开",StreakStartKnown:false},"Streak evaluation missing");
        accolades.Observe(record with{Id=6,ServerTime=51,Message="Enemy (Su-30SM2) 击落了 Pilot (F-15E)"},"Pilot");
        Check(accolades.Observe(K(7,60),"Pilot") is{ObservedStreak:1,RapidKills:1,StreakStartKnown:true},"Death did not reset and confirm streak start");
        accolades.Observe(record with{Id=8,Message="Pilot (F-15E) 已坠毁"},"Pilot");Check(accolades.ObservedStreak==0,"Crash did not reset streak");
        accolades.Observe(K(9,null),"Pilot");Check(accolades.Observe(K(10,null),"Pilot")?.RapidKills==1,"Missing game time fabricated double kill");
        accolades.Reset();Check(accolades.ObservedStreak==0&&!accolades.StreakStartKnown,"New session inherited old streak");
        Check(CopilotVoiceBank.Phrases.Single(p=>p.Id=="flight.high_g").English.Single()=="Over G!","Over G wording missing");Check(CopilotVoiceBank.Phrases.Single(p=>p.Id=="combat.confirmed").English.Contains("Splash one!"),"Kill phrase missing");
        using var handler=new Lane();using var client=new WarThunderClient(handler);using var cancel=new CancellationTokenSource();
        var first=await client.PollRealtimeAsync(cancel.Token);Check(first.StateValid&&first.Endpoints.Single(e=>e.Name=="map_obj.json").State=="empty_body","Empty map diagnosed as parser failure");
        await Task.Delay(520);handler.Slow=true;var watch=Stopwatch.StartNew();var second=await client.PollRealtimeAsync(cancel.Token);watch.Stop();
        Check(watch.ElapsedMilliseconds<350&&second.StateValid&&handler.StateReads==2,"State waits for slow metadata / duplicate state polling");
        handler.FailState=true;var retained=await client.PollRealtimeAsync(cancel.Token);Check(retained.StateValid&&retained.StateTime==second.StateTime,"Transient reuse fabricated a fresh state timestamp");
        handler.FailState=false;handler.InvalidState=true;Check(!(await client.PollRealtimeAsync(cancel.Token)).StateValid,"Explicit invalid state was retained as valid");
        cancel.Cancel();await Task.Delay(30);
        Console.WriteLine("PASS combat feedback: separate transient/history lifetimes, restored message dwell, reduced fuel chatter, connection debounce, exact-player kill fields, fast state lane, truthful timestamps and empty-map diagnostics.");
    }
    private sealed class Lane:HttpMessageHandler
    {
        public bool Slow,FailState,InvalidState;public int StateReads;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            string path=request.RequestUri!.AbsolutePath;
            if(path=="/state"){StateReads++;if(FailState)throw new HttpRequestException("test transient");}
            if(Slow&&path is "/mission.json" or "/map_obj.json")await Task.Delay(700,ct);
            string json=path switch{"/state"=>InvalidState?"{\"valid\":false}":"{\"valid\":true,\"IAS, km/h\":600,\"TAS, km/h\":700,\"H, m\":1000,\"Vy, m/s\":1}","/indicators"=>"{\"valid\":false}","/map_obj.json"=>"","/map_info.json"=>"{\"valid\":true}","/mission.json"=>"{\"status\":\"running\"}",_=>"{\"events\":[],\"damage\":[]}"};
            return new(HttpStatusCode.OK){Content=new StringContent(json)};
        }
    }
}
