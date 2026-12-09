using HoverHub.Core;

internal static class AircraftAlertChecks
{
    internal static void Run()
    {
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        var registry=BlackboardRegistry.Flight();var epoch=DateTimeOffset.UtcNow;
        BoardSnapshot B(double time,double? ias=400,double? mach=.8,double? aoa=2,double? g=1,double? oil=80,double? water=600,bool valid=true,string phase="Cruise",string aircraft="test-aircraft",double? airbrake=0)
            =>registry.Snapshot(epoch.AddSeconds(time),("telemetry.valid",valid,"状态机",BoardValidity.Valid),("aircraft.type",aircraft,"8111",BoardValidity.Valid),("map.id","map","8111",BoardValidity.Valid),("flight.phase",phase,"状态机推测",BoardValidity.Valid),("flight.ias",ias,"8111",BoardValidity.Valid),("flight.mach",mach,"8111",BoardValidity.Valid),("flight.aoa",aoa,"8111",BoardValidity.Valid),("flight.load",g,"8111",BoardValidity.Valid),("engine.max_oil_temperature",oil,"计算",BoardValidity.Valid),("engine.max_water_temperature",water,"计算",BoardValidity.Valid),("aircraft.airbrake",airbrake,"8111",BoardValidity.Valid));
        var m=new AircraftAlertMonitor();var p=new AircraftAlertProfile{MaxIas=700,MaxOilC=130};
        var r=m.Update(B(0,ias:800,oil:150),p,0);Check(r.Events.Length==0,"No confirmation duration");
        r=m.Update(B(1.1,ias:800,oil:150),p,1.1);Check(r.Events.Any(x=>x.Id=="overspeed"&&x.Active)&&!r.Events.Any(x=>x.Id=="oil_temp"),"Independent duration");
        r=m.Update(B(2.1,ias:800,oil:150),p,2.1);Check(r.Events.Any(x=>x.Id=="oil_temp")&&!r.Events.Any(x=>x.Id=="overspeed"),"Temperature confirm / repeated voice");
        Check(r.States.Single(x=>x.Id=="water_temp").Active==null,"Jet temperature inherited piston threshold");
        r=m.Update(B(3,ias:690,oil:128),p,3);Check(r.States.Single(x=>x.Id=="overspeed").Active==true&&r.States.Single(x=>x.Id=="oil_temp").Active==true,"Missing hysteresis");
        r=m.Update(B(4,ias:650,oil:120),p,4);Check(r.Events.Count(x=>!x.Active)==2&&r.Events.Any(x=>x.Phrase=="recovery.overspeed")&&r.Events.Any(x=>x.Phrase=="recovery.oil_temp"),"Specific recovery events missing");
        m.Update(B(5,ias:800),p,5);m.Update(B(6.1,ias:800),p,6.1);r=m.Update(B(7,ias:800,valid:false),p,7);Check(r.Events.Length==0&&r.States.All(x=>x.Active==null),"Stale generated warning or recovery");
        r=m.Update(B(8,ias:800,aircraft:"other"),new(),8);Check(r.States.Single(x=>x.Id=="overspeed").Active==null,"Vehicle threshold leaked");
        p=new(){MaxIas=700,MaxMach=1.1};m=new();r=m.Update(B(0,ias:null,mach:.8),p,0);Check(r.States.Single(x=>x.Id=="overspeed").Active==null,"Missing configured IAS treated as normal");
        p=new(){MinIas=150,MaxAoa=15};m=new();m.Update(B(0,ias:100,aoa:25,phase:"Ground"),p,0);r=m.Update(B(3,ias:100,aoa:25,phase:"Ground"),p,3);Check(r.Events.Length==0,"Ground aircraft reported stalled");
        m.Update(B(4,ias:100,aoa:25),p,4);r=m.Update(B(6.1,ias:100,aoa:25),p,6.1);Check(r.States.Single(x=>x.Id=="low_speed").Active==true&&r.States.Single(x=>x.Id=="high_aoa").Active==true&&r.Events.Any(x=>x.Id=="stall_risk")&&!r.Events.Any(x=>x.Id is "low_speed" or "high_aoa"),"Combined stall-risk threshold failed or duplicated lower alerts");
        m=new();p=new();m.Update(B(0,g:-4),p,0);r=m.Update(B(.6,g:-4),p,.6);Check(r.Events.Any(x=>x.Id=="high_g"),"Negative G not monitored");
        m=new();for(int i=0;i<10;i++)r=m.Update(B(i*.5,ias:500-i*15),p,i*.5);Check(r.Events.Any(x=>x.Id=="speed_drop"),"Sustained severe airspeed drop failed");
        m=new();for(int i=0;i<13;i++){r=m.Update(B(i*.5,ias:500-i*5),p,i*.5);Check(!r.Events.Any(x=>x.Id=="speed_drop"),"Mild deceleration still triggers");}
        foreach(string phase in new[]{"Approach","Landing"}){m=new();for(int i=0;i<10;i++){r=m.Update(B(i*.5,ias:500-i*15,phase:phase),p,i*.5);Check(!r.Events.Any(x=>x.Id=="speed_drop"),"Approach speed reduction not suppressed");}}
        m=new();for(int i=0;i<10;i++){r=m.Update(B(i*.5,ias:500-i*15,airbrake:30),p,i*.5);Check(!r.Events.Any(x=>x.Id=="speed_drop"),"Airbrake deceleration not suppressed");}
        m=new();var same=B(0,ias:400);m.Update(same,p,0);for(int i=1;i<=5;i++)r=m.Update(same with{Time=epoch.AddMilliseconds(i*200)},p,i*.2);Check(!r.Events.Any(x=>x.Id=="speed_drop"),"Reused sample fabricated trend");
        m=new();m.Update(B(0,mach:1.2),p,0);r=m.Update(B(1,mach:1.2),p,1);Check(!r.Events.Any(x=>x.Id=="mach_callout"),"Initial supersonic load fabricated crossing");
        m.Update(B(2,mach:.95),p,2);m.Update(B(3,mach:1.01),p,3);r=m.Update(B(3.6,mach:1.05),p,3.6);Check(r.Events.Any(x=>x.Id=="mach_callout"),"Mach crossing missing");r=m.Update(B(4,mach:1.1),p,4);Check(!r.Events.Any(x=>x.Id=="mach_callout"),"Mach repeats");
        r=m.Update(B(4.6,mach:1.12),p,4.6);Check(r.Events.Any(x=>x.Phrase=="flight.mach1_1"),"Mach 1.1 missing");m.Update(B(5,mach:1.21),p,5);r=m.Update(B(5.6,mach:1.22),p,5.6);Check(r.Events.Any(x=>x.Phrase=="flight.mach1_2"),"Mach 1.2 missing");m.Update(B(6,mach:1.31),p,6);r=m.Update(B(6.6,mach:1.32),p,6.6);Check(r.Events.Any(x=>x.Phrase=="flight.mach1_3"),"Mach 1.3 missing");
        m=new();m.Update(B(0,mach:.9),p,0);m.Update(B(1,mach:1.35),p,1);r=m.Update(B(1.6,mach:1.36),p,1.6);Check(r.Events.Count(x=>x.Id=="mach_callout")==1&&r.Events.Any(x=>x.Phrase=="flight.mach1_3"),"Rapid acceleration queued stale Mach calls");
        Check(r.States.Single(x=>x.Id=="missile").Active==null&&r.States.Single(x=>x.Id=="touchdown_quality").Active==null,"Unsupported facts invented");
        Check(AircraftAlertProfile.Validate(new(){MaxIas=double.NaN}).Length>0&&AircraftAlertProfile.Validate(new(){MinIas=600,MaxIas=400}).Length>0,"Bad profile accepted");
        Console.WriteLine("PASS aircraft alerts: exact-vehicle thresholds, durations/hysteresis/cooldown, multi-engine temperature input, missing/stale data, ground suppression, negative G, measured speed trend, Mach crossing and unsupported missile/touchdown states.");
    }
}
