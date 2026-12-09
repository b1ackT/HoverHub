using HoverHub.Core;
internal static class EngagementChecks
{
    internal static void Run()
    {
        void Check(bool c,string m){if(!c)throw new Exception(m);}
        var b=BlackboardRegistry.Flight();var epoch=DateTimeOffset.UtcNow;
        BoardSnapshot B(double t,double heading,double? pitch=0,double? g=5,bool valid=true,string aircraft="jet",string phase="Climb")=>b.Snapshot(epoch.AddSeconds(t),("telemetry.valid",valid,"状态机",BoardValidity.Valid),("aircraft.type",aircraft,"8111",BoardValidity.Valid),("map.id","map","8111",BoardValidity.Valid),("flight.phase",phase,"状态机推测",BoardValidity.Valid),("flight.load",g,"8111",BoardValidity.Valid),("flight.tas",500d,"8111",BoardValidity.Valid),("flight.heading",heading,"8111",BoardValidity.Valid),("flight.pitch",pitch,"8111",BoardValidity.Valid),("flight.angular_rate",90d,"计算",BoardValidity.Valid));
        var monitor=new AircraftEngagementMonitor();var profile=new AircraftAlertProfile();AircraftEngagement r=null!;
        for(int i=0;i<=8;i++)r=monitor.Update(B(i*.2,i*10),profile,i*.2);
        Check(r.Engaging==true&&r.AfterburnerRequested==null&&r.Direction=="Right"&&r.TurnDegrees>60,"Large G and right turn failed without afterburner");
        r=monitor.Update(B(1.8,85),profile,1.8);Check(!r.JustEntered,"Repeated entry event");
        r=monitor.Update(B(2,85,g:1),profile,2);Check(r.Engaging==true,"Exit must confirm");r=monitor.Update(B(3.1,85,g:1),profile,3.1);Check(r.Engaging==false,"Exit failed");
        monitor=new();for(int i=0;i<=8;i++)r=monitor.Update(B(i*.2,0,pitch:i*10),profile,i*.2);Check(r.Engaging==true&&r.Direction=="Up","Vertical turn ignored");
        monitor=new();for(int i=0;i<=8;i++)r=monitor.Update(B(i*.2,(360-i*10)%360,pitch:null),profile,i*.2);Check(r.Engaging==true&&r.Direction=="Left","Heading-only left turn ignored");
        monitor=new();for(int i=0;i<=8;i++)r=monitor.Update(B(i*.2,0,pitch:-i*10),profile,i*.2);Check(r.Engaging==true&&r.Direction=="Down","Downward maneuver ignored");
        monitor=new();for(int i=0;i<=12;i++)r=monitor.Update(B(i*.2,i*8,g:1),profile,i*.2);Check(r.Engaging==false,"Large turn without high G engaged");
        monitor=new();for(int i=0;i<=12;i++)r=monitor.Update(B(i*.2,i%2==0?359:1),profile,i*.2);Check(r.Engaging==false,"Compass wrap jitter or raw angular rate counted as >60 turn");
        monitor=new();for(int i=0;i<=50;i++)r=monitor.Update(B(i*.2,i*1.5),profile,i*.2);Check(r.Engaging==false,"Slow turn counted as large abrupt maneuver");
        monitor=new();for(int i=0;i<=8;i++)r=monitor.Update(B(i*.2,i*10,phase:"Ground"),profile,i*.2);Check(r.Engaging==false,"Ground engaging");
        r=monitor.Update(B(2,90,g:null),profile,2);Check(r.Engaging==null,"Missing G became zero");
        monitor=new();monitor.Update(B(0,0),profile,0);r=monitor.Update(B(3,100),profile,3);Check(r.Engaging==false,"Telemetry gap retained old turn");
        r=monitor.Update(B(3.2,110,valid:false),profile,3.2);Check(r.Engaging==null,"Invalid telemetry retained state");
        monitor=new();monitor.Update(B(0,0),profile,0);r=monitor.Update(B(.2,80,aircraft:"other"),profile,.2);Check(r.Engaging==false,"Vehicle change retained maneuver");
        Console.WriteLine("PASS engaging: G + >60 degree direction excursion + rate; left/right/up/down, no burner dependency, jitter/roll/slow-turn rejection, missing data/gap/aircraft/ground resets, entry and exit.");
    }
}
