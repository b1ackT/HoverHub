using HoverHub.Core;
internal static class EngagementChecks
{
    internal static void Run()
    {
        void Check(bool c,string m){if(!c)throw new Exception(m);}
        var b=BlackboardRegistry.Flight();var epoch=DateTimeOffset.UtcNow;
        BoardSnapshot B(double t,double? g=4,double? rate=0,double? throttle=110,bool valid=true,string aircraft="jet",string phase="Climb")=>b.Snapshot(epoch.AddSeconds(t),("telemetry.valid",valid,"状态机",BoardValidity.Valid),("aircraft.type",aircraft,"8111",BoardValidity.Valid),("map.id","map","8111",BoardValidity.Valid),("flight.phase",phase,"状态机推测",BoardValidity.Valid),("flight.load",g,"8111",BoardValidity.Valid),("flight.angular_rate",rate,"计算",BoardValidity.Valid),("aircraft.max_throttle",throttle,"计算",BoardValidity.Valid));
        var monitor=new AircraftEngagementMonitor();var profile=new AircraftAlertProfile();
        var r=monitor.Update(B(0),profile,0);r=monitor.Update(B(3),profile,3);Check(r.BoostRequested==true&&r.AfterburnerRequested==null&&r.Engaging==null,"WEP treated as verified afterburner");
        profile=profile with{AfterburnerThrottleVerified=true};r=monitor.Update(B(4),profile,4);Check(r.Engaging==false,"Missing engagement confirmation duration");r=monitor.Update(B(6.1),profile,6.1);Check(r.Engaging==true&&r.Seconds==0,"Engaging not entered");
        r=monitor.Update(B(7,g:3),profile,7);Check(r.Engaging==true&&r.Seconds>.8,"Maneuver hysteresis missing");r=monitor.Update(B(7.2,g:1,throttle:100),profile,7.2);Check(r.Engaging==true,"Exit not confirmed");r=monitor.Update(B(8.3,g:1,throttle:100),profile,8.3);Check(r.Engaging==false,"Engagement exit missing");
        monitor.Update(B(9,g:1,rate:30),profile,9);r=monitor.Update(B(11.1,g:1,rate:30),profile,11.1);Check(r.Engaging==true,"Angular maneuver alternative missing");r=monitor.Update(B(11.2,valid:false),profile,11.2);Check(r.Engaging==null,"Stale combat context retained");
        monitor=new();monitor.Update(B(0,phase:"Ground"),profile,0);r=monitor.Update(B(4,phase:"Ground"),profile,4);Check(r.Engaging==false,"Ground maneuver declared engaging");
        monitor=new();monitor.Update(B(0,g:null,rate:null),profile,0);r=monitor.Update(B(4,g:null,rate:null),profile,4);Check(r.Engaging==null,"Missing maneuver data became zero");
        monitor=new();monitor.Update(B(0),profile,0);r=monitor.Update(B(3,aircraft:"other"),new(),3);Check(r.Engaging==null,"Vehicle confirmation leaked");
        Console.WriteLine("PASS independent Engaging inference: verified afterburner vs WEP, maneuver G/rate, duration/hysteresis, unknown/stale inputs, ground suppression and aircraft change.");
    }
}
