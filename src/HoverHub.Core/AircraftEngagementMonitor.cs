namespace HoverHub.Core;

public sealed record AircraftEngagement(bool? Maneuvering,bool? BoostRequested,bool? AfterburnerRequested,bool? Engaging,double? Seconds,string Reason)
{
    public double? TurnDegrees {get;init;}
    public double? PeakRate {get;init;}
    public string Direction {get;init;}="Unknown";
    public bool JustEntered {get;init;}
}
/// <summary>Bounded, sampled body-direction history. No enemy detection or aircraft control.</summary>
public sealed class AircraftEngagementMonitor
{
    private sealed record Sample(DateTimeOffset Time,double Clock,double Heading,double? Pitch,double? G,double Rate);
    private readonly Queue<Sample> samples=[];
    private string vehicle="",map="";private AircraftAlertProfile? profile;
    private double? highSince,exit,entered;private bool active;
    private DateTimeOffset? lastTime;
    public void Reset(){samples.Clear();highSince=exit=entered=null;active=false;lastTime=null;}
    public AircraftEngagement Update(BoardSnapshot board,AircraftAlertProfile settings,double monotonic)
    {
        string type=board.Text("aircraft.type")??"",key=board.Text("map.id")??"";
        if(type!=vehicle||key!=map||settings!=profile){Reset();vehicle=type;map=key;profile=settings;}
        double? N(string name)=>board.Get(name) is{Validity:BoardValidity.Valid,Value:double n} v&&double.IsFinite(n)&&board.Time-v.Updated<=TimeSpan.FromSeconds(1.5)&&v.Updated<=board.Time.AddSeconds(1)?n:null;
        double? g=N("flight.load"),heading=N("flight.heading"),pitch=N("flight.pitch"),throttle=N("aircraft.max_throttle");
        bool? boost=throttle is double t?t>100:null;
        bool? afterburner=settings.AfterburnerThrottleVerified&&throttle!=null?throttle>settings.AfterburnerThrottle:null;
        AircraftEngagement Unknown(string why){Reset();return new(null,boost,afterburner,null,null,why);}
        if(!board.Bool("telemetry.valid")||type.Length==0||AircraftAlertProfile.Validate(settings).Length>0)return Unknown("实时飞机遥测或机型设置不可用");
        if(board.Text("flight.phase")=="Ground"||N("flight.tas") is<=80){Reset();return new(false,boost,afterburner,false,0,"地面／低速，不判定交战机动");}
        if(heading==null||g==null)return Unknown("缺少新鲜机体航向／G；不使用油门或滚转代替转向");
        DateTimeOffset stamp=board.Get("flight.heading")!.Updated;
        if(lastTime is{} previousTime&&(stamp<previousTime||(stamp-previousTime).TotalSeconds>1.5))Reset();
        if(lastTime!=stamp)
        {
            var previous=samples.LastOrDefault();double rate=0;
            if(previous!=null){double dt=(stamp-previous.Time).TotalSeconds;if(dt>0)rate=Angle(previous.Heading,previous.Pitch,heading.Value,pitch)/dt;}
            if(rate>360)return Unknown("姿态跳变，等待连续样本");
            samples.Enqueue(new(stamp,monotonic,heading.Value,pitch,g,rate));lastTime=stamp;
        }
        while(samples.Count>0&&(monotonic-samples.Peek().Clock>settings.EngagementWindow||samples.Count>96))samples.Dequeue();
        var current=samples.Last();double turn=0;Sample origin=current;
        foreach(var sample in samples){double a=Angle(sample.Heading,sample.Pitch,current.Heading,current.Pitch);if(a>turn){turn=a;origin=sample;}}
        double peak=samples.Max(s=>s.Rate);double yaw=AircraftLandingGuidance.Wrap(current.Heading-origin.Heading),elevation=(current.Pitch??0)-(origin.Pitch??0);
        string direction=Math.Abs(elevation)>Math.Abs(yaw)?(elevation>0?"Up":"Down"):(yaw>=0?"Right":"Left");
        bool bigTurn=turn>settings.EngagementTurnDegrees&&peak>=settings.ManeuverRate;
        if(Math.Abs(g.Value)>=settings.EngagementMinAbsG)highSince??=monotonic;else highSince=null;
        bool requested=bigTurn&&highSince!=null&&monotonic-highSince>=.6;
        bool justEntered=false;
        if(requested){exit=null;if(!active){active=true;entered=monotonic;justEntered=true;}}
        else if(active){exit??=monotonic;if(monotonic-exit>=1){Reset();}}
        string reason=active?"Engaging：大过载＋超过转向角门槛＋快速大幅机动（推断，不确认敌人）":$"等待 |G|≥{settings.EngagementMinAbsG:0.#} 持续 0.6s、{settings.EngagementWindow:0.#}s 内转向 >{settings.EngagementTurnDegrees:0}° 和角速度 ≥{settings.ManeuverRate:0}°/s";
        return new(bigTurn,boost,afterburner,active,active?Math.Max(0,monotonic-entered!.Value):0,reason){TurnDegrees=turn,PeakRate=peak,Direction=turn>5?direction:"Unknown",JustEntered=justEntered};
    }
    internal static double Angle(double h1,double? p1,double h2,double? p2)
    {
        if(p1==null||p2==null)return Math.Abs(AircraftLandingGuidance.Wrap(h2-h1));
        double a=p1.Value*Math.PI/180,b=p2.Value*Math.PI/180,d=AircraftLandingGuidance.Wrap(h2-h1)*Math.PI/180;
        return Math.Acos(Math.Clamp(Math.Sin(a)*Math.Sin(b)+Math.Cos(a)*Math.Cos(b)*Math.Cos(d),-1,1))*180/Math.PI;
    }
}
