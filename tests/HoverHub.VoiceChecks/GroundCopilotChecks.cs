using HoverHub.Core;
internal static class GroundCopilotChecks
{
    internal static void Run()
    {
        void Check(bool ok,string why){if(!ok)throw new Exception(why);}
        var t=DateTimeOffset.UtcNow;var monitor=new GroundCopilotMonitor();
        WarThunderSnapshot Frame(double dt,double? crew=4,double? ammo=6,double? seconds=null,bool repair=false,string type="tankModels/us_m1a2_abrams")=>new(t.AddSeconds(dt),new(true,type,"tank",700,ammo,crew,4,null),null,[],"map",false,false,"running",0,0,[new("indicators","available",[],Valid:true)],[],new Dictionary<string,string>(seconds==null?[]:new[]{new KeyValuePair<string,string>("repair_time",seconds.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)),new("is_repairing",repair?"1":"0")}));
        GroundCall[] At(double dt,double? crew=4,double? ammo=6,double? seconds=null,bool repair=false,bool done=false,bool dead=false)=>monitor.Observe(Frame(dt,crew,ammo,seconds,repair),t.AddSeconds(dt),dead,done);
        Check(At(0).Length==0,"Initial healthy tank generated warning");
        Check(At(.5,seconds:15,repair:true).Single().Id=="repair_start","Repair countdown not announced");
        Check(At(1,seconds:14.5,repair:true).Length==0,"Repair start repeated every poll");
        Check(At(1.5,crew:3,seconds:14,repair:true).Single() is{Id:"crew_loss",English:"Crew hit. 3 remaining."},"Crew loss count incorrect");
        Check(At(2,crew:3,ammo:2,seconds:1,repair:true).Length==0,"Ready ammo confirmation skipped");
        Check(At(3,crew:3,ammo:2,done:true).Select(c=>c.Id).Order().SequenceEqual(new[]{"ready_low","repair_complete"}),"Repair complete/ready rack not routed");
        Check(At(3.5,crew:3,ammo:1).Length==0,"Low rack repeated");
        At(4,crew:3,ammo:5);At(4.5,crew:3,ammo:0);
        Check(At(5.5,crew:3,ammo:0).Single().English=="Ready rack empty.","Refilled rack did not rearm");
        Check(At(6,crew:2,dead:true).Length==0,"Dead tank warned");
        Check(At(6.5,crew:2).Length==0,"Respawn treated as crew loss");
        monitor.Reset();At(10,seconds:10,repair:true);At(10.5,seconds:9.5,repair:true);
        Check(At(11,seconds:20,repair:true).Length==0,"Extension did not debounce");
        Check(At(11.4,seconds:19.5,repair:true).Single() is{Id:"repair_extended",English:"Repairs extended. 20 seconds remaining."},"Repair extension not announced with updated time");
        Check(At(11.8,seconds:19,repair:true).Length==0,"Normal countdown repeated extension");
        Check(At(14.1,done:true).Single().Id=="repair_complete","UI gap discarded validated completion");
        var stale=Frame(7);Check(!GroundReading.Read(stale,t.AddSeconds(10)).Valid,"Stale ground data accepted");
        var missing=GroundReading.Read(Frame(7,null,null),t.AddSeconds(7));Check(missing.Valid&&missing.Crew==null&&missing.ReadyAmmo==null,"Unknown count converted to zero");
        Check(!GroundReading.Read(Frame(7) with{Vehicle=Frame(7).Vehicle with{Army="air"}},t.AddSeconds(7)).Valid,"Aircraft treated as tank");
        var bad=Frame(7) with{Vehicle=Frame(7).Vehicle with{Crew=-1,ReadyAmmo=1.2}};var r=GroundReading.Read(bad,t.AddSeconds(7));Check(!r.Valid||r.Crew==null&&r.ReadyAmmo==null,"Invalid count announced");
        var e=new WarThunderHudEvent("damage",20,30,"=THWTP= Patchou1i (M1A2) 击\u200b毁\u200b了 XX (T-80BVM)"){Weapon="DM53"};
        var cue=CombatFeedback.Parse(e,"=THWTP= Patchou1i");Check(cue is{ActorVehicle:"M1A2",Vehicle:"T-80BVM"}&&!cue.Detail.Contains("DM53")&&!cue.Detail.Contains("武器"),"Parenthesis vehicles/weapon-free detail incorrect");
        Check(CombatFeedback.VehicleName("tankModels/us_m1a2_abrams")=="us_m1a2_abrams","Tank resource prefix leaked");
        var board=BlackboardRegistry.Flight().Snapshot(DateTimeOffset.UtcNow,("ground.valid",true,"8111",BoardValidity.Valid),("ground.crew",3d,"8111",BoardValidity.Valid),("ground.total_crew",4d,"8111",BoardValidity.Valid),("ground.ready_ammo",6d,"8111",BoardValidity.Valid));
        Check(LocalCopilotReport.Build(VoiceCommand.Status,board).Contains("待发弹 6"),"Ground status report still demanded aircraft data");
        Check(LocalCopilotReport.Build(VoiceCommand.Status,board with{Time=DateTimeOffset.UtcNow.AddSeconds(-5)}).Contains("不可用"),"Stale ground report read as live");
        var queue=new CopilotQueue();queue.Submit(new("ground","ground:crew_loss","3 remaining",80,t.AddSeconds(5)){RequiresGroundTelemetry=true});queue.Prune(t,false,groundValid:false);Check(queue.Count==0,"Disconnected ground voice remained queued");
        foreach(string style in new[]{"ding","cod","bf1"})Check(CombatAudioOptions.Validate(new(){EffectStyle=style}).Length==0,"Requested effect unavailable");
        Console.WriteLine("PASS ground copilot: repairs, crew loss, ready rack confirmation/rearm, tank-only/stale/death/Unknown guards and parenthesis vehicle details without weapon.");
    }
}
