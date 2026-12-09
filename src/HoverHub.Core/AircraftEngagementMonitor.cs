namespace HoverHub.Core;

public sealed record AircraftEngagement(bool? Maneuvering,bool? BoostRequested,bool? AfterburnerRequested,bool? Engaging,double? Seconds,string Reason);
/// <summary>Independent inferred engagement dimension; does not change flight phase or control anything.</summary>
public sealed class AircraftEngagementMonitor
{
    private string vehicle="",map="";private AircraftAlertProfile? profile;
    private double? pending,exit,entered;private bool active;
    public AircraftEngagement Update(BoardSnapshot board,AircraftAlertProfile settings,double monotonic)
    {
        string type=board.Text("aircraft.type")??"",key=board.Text("map.id")??"";
        void Reset(){pending=exit=entered=null;active=false;}
        if(type!=vehicle||key!=map||settings!=profile){Reset();vehicle=type;map=key;profile=settings;}
        double? N(string name)=>board.Get(name) is{Validity:BoardValidity.Valid,Value:double n} v&&double.IsFinite(n)&&board.Time-v.Updated<=TimeSpan.FromSeconds(1.5)&&v.Updated<=board.Time.AddSeconds(1)?n:null;
        if(!board.Bool("telemetry.valid")||type.Length==0||AircraftAlertProfile.Validate(settings).Length>0){Reset();return new(null,null,null,null,null,"实时飞机遥测或机型设置不可用");}
        double? g=N("flight.load"),rate=N("flight.angular_rate"),throttle=N("aircraft.max_throttle");
        bool? boost=throttle is double t?t>100:null;
        bool? afterburner=settings.AfterburnerThrottleVerified&&throttle!=null?throttle>settings.AfterburnerThrottle:null;
        double hysteresis=active?.75:1;
        bool? maneuver=g==null&&rate==null?null:(g!=null&&Math.Abs(g.Value-1)>settings.ManeuverGDelta*hysteresis)||(rate!=null&&rate>settings.ManeuverRate*hysteresis);
        if(board.Text("flight.phase")=="Ground")maneuver=false;
        bool? requested=maneuver==false||afterburner==false?false:maneuver==true&&afterburner==true?true:null;
        if(requested==null){Reset();return new(maneuver,boost,afterburner,null,null,settings.AfterburnerThrottleVerified?"大幅机动或油门数据缺失":"尚未核对本机型加力油门阈值；超过 100% 也可能是 WEP");}
        if(requested==true){exit=null;pending??=monotonic;if(!active&&monotonic-pending>=2){active=true;entered=monotonic;}}
        else{pending=null;if(active){exit??=monotonic;if(monotonic-exit>=1)Reset();}}
        return new(maneuver,boost,afterburner,active,active?Math.Max(0,monotonic-entered!.Value):0,active?"Engaging：持续大幅机动＋已核对的加力指令（推断交战情境，未确认敌人）":requested==true?"等待大幅机动＋加力持续 2 秒":"未满足大幅机动＋加力条件");
    }
}
