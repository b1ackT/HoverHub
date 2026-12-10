namespace HoverHub.Core;

public enum BattlefieldAspect { Unknown,Inbound,Outbound,Hot,Cold,Transiting }
public sealed record BattlefieldState(BattlefieldAspect Aspect,string Reason)
{
    public bool Available {get;init;}
    public double? HomeX {get;init;} public double? HomeY {get;init;}
    public double? OppositeX {get;init;} public double? OppositeY {get;init;}
    public double? CenterX {get;init;} public double? CenterY {get;init;}
    public double? Distance {get;init;} public double? TrackError {get;init;}
    public string? Phrase {get;init;}
    public bool Changed {get;init;}
}
/// <summary>User-requested airport-midpoint heuristic. Airport ownership and combat presence are unverified.</summary>
public sealed class BattlefieldStateMachine
{
    private string map="",vehicle="";
    private (double X,double Y)? home,opposite;
    private (double X,double Y,DateTimeOffset Time)? previous;
    private BattlefieldAspect aspect=BattlefieldAspect.Unknown;
    private int candidate,confirmed;
    private double since,lastManeuver=double.NegativeInfinity;
    private bool inboundSeen,outboundSeen;
    public void Reset(){home=opposite=null;map=vehicle="";Invalidate();}
    public void Suspend()=>Invalidate();
    private void Invalidate(){previous=null;aspect=BattlefieldAspect.Unknown;candidate=confirmed=0;since=0;inboundSeen=outboundSeen=false;lastManeuver=double.NegativeInfinity;}
    public BattlefieldState Update(WarThunderSnapshot? s,BoardSnapshot b,AircraftEngagement maneuver,double clock)
    {
        BattlefieldState Result(string why,double? distance=null,double? error=null,string? phrase=null,bool changed=false)=>new(aspect,why){Available=home!=null&&opposite!=null&&distance!=null&&error!=null,HomeX=home?.X,HomeY=home?.Y,OppositeX=opposite?.X,OppositeY=opposite?.Y,CenterX=home!=null&&opposite!=null?(home.Value.X+opposite.Value.X)/2:null,CenterY=home!=null&&opposite!=null?(home.Value.Y+opposite.Value.Y)/2:null,Distance=distance,TrackError=error,Phrase=phrase,Changed=changed};
        if(s==null||!b.Bool("telemetry.valid")||!s.OwnPositionAvailable||s.RunwayBounds is not{Valid:true}||b.Time-s.Time>TimeSpan.FromSeconds(1.5)||s.Time>b.Time.AddSeconds(1)||s.MapKey.Length==0){Invalidate();return Result("地图／自机位置／飞机遥测不可用，暂停方向判定");}
        string type=b.Text("aircraft.type")??"";
        if(map!=s.MapKey||vehicle!=type){Reset();map=s.MapKey;vehicle=type;}
        var bounds=s.RunwayBounds;var p=bounds.Meters(s.Player!.X,s.Player.Y);
        if(!double.IsFinite(p.X+p.Y)){Invalidate();return Result("自机坐标异常");}
        if(home==null)
        {
            var airports=new List<(double X,double Y)>();
            foreach(var a in s.Airfields){var v=bounds.Meters(a.X,a.Y);if(double.IsFinite(v.X+v.Y))airports.Add(v);}
            foreach(var r in s.Runways){var a=bounds.Meters(r.Sx,r.Sy);var z=bounds.Meters(r.Ex,r.Ey);var v=((a.X+z.X)/2,(a.Y+z.Y)/2);if(double.IsFinite(v.Item1+v.Item2)&&!airports.Any(a=>double.Hypot(a.X-v.Item1,a.Y-v.Item2)<2000))airports.Add(v);}
            if(airports.Count<2)return Result("需要至少两个可见机场；不使用地图几何中心冒充战场");
            var nearest=airports.MinBy(a=>double.Hypot(a.X-p.X,a.Y-p.Y));
            if(double.Hypot(nearest.X-p.X,nearest.Y-p.Y)>12000)return Result("首次有效位置不在机场 12 km 内；等待出生附近参考，不从中途位置猜友军机场");
            var farthest=airports.MaxBy(a=>double.Hypot(a.X-nearest.X,a.Y-nearest.Y));
            if(double.Hypot(farthest.X-nearest.X,farthest.Y-nearest.Y)<5000)return Result("机场间隔不足 5 km，不能稳定推算战场方向");
            home=nearest;opposite=farthest;
        }
        double cx=(home.Value.X+opposite!.Value.X)/2,cy=(home.Value.Y+opposite.Value.Y)/2;
        double distance=double.Hypot(cx-p.X,cy-p.Y);
        if(previous==null){previous=(p.X,p.Y,s.Time);return Result("参考已锁定：出生附近机场＋最远机场中点（归属未确认）；等待实际位移",distance);}
        var old=previous.Value;double dt=(s.Time-old.Time).TotalSeconds;
        if(dt<=0)return Result("等待新位置样本",distance);
        if(dt>1.5){Invalidate();previous=(p.X,p.Y,s.Time);return Result("位置采样中断，重新确认方向",distance);}
        if(dt<.3)return Result("累计实际位移样本",distance);
        previous=(p.X,p.Y,s.Time);double vx=(p.X-old.X)/dt,vy=(p.Y-old.Y)/dt,speed=double.Hypot(vx,vy);
        if(speed>2000){Reset();return new(BattlefieldAspect.Unknown,"位置跳变／疑似重生，重新读取出生机场参考");}
        if(speed<40){candidate=0;return Result("实际位移太小，不推断 Hot／Cold",distance);}
        if(maneuver.Maneuvering==true)lastManeuver=clock;
        if(distance<1500){candidate=confirmed=0;aspect=BattlefieldAspect.Transiting;return Result("经过战场中点 1.5 km 范围，不把直飞穿越误判为转冷",distance);}
        double dot=Math.Clamp((vx*(cx-p.X)+vy*(cy-p.Y))/(speed*distance),-1,1),error=Math.Acos(dot)*180/Math.PI;
        if(maneuver.Maneuvering==true)lastManeuver=clock;
        int direction=error<60?1:error>120?-1:0;
        if(direction==0){candidate=0;return Result("侧向飞行，等待明显接近或远离",distance,error);}
        if(direction!=candidate){candidate=direction;since=clock;}
        if(clock-since<1.5)return Result("方向变化持续确认 1.5 秒",distance,error);
        string? phrase=null;bool changed=false;
        if(direction!=confirmed)
        {
            bool large=clock-lastManeuver<=8;
            if(direction<0){if(inboundSeen&&large){aspect=BattlefieldAspect.Cold;phrase="combat.going_cold";}else aspect=BattlefieldAspect.Outbound;outboundSeen=true;}
            else{if(outboundSeen&&large){aspect=BattlefieldAspect.Hot;phrase="combat.going_hot";}else aspect=BattlefieldAspect.Inbound;inboundSeen=true;}
            confirmed=direction;changed=true;
        }
        return Result(phrase!=null?"大幅转向后实际航迹切换；基于机场中点估计，不确认敌人":aspect is BattlefieldAspect.Hot or BattlefieldAspect.Cold?"维持已确认的 Hot／Cold 方向状态":"方向已确认；首次接近不播 Going hot，平缓转向不播战术台词",distance,error,phrase,changed);
    }
}

public enum CombatMissionPhase { ENTRY,CLIMBING,ENGAGING,RTB,DEAD,APPROACHING }
public sealed record CombatMissionState(CombatMissionPhase Phase,BattlefieldAspect Aspect,string Reason,double Entered);
public sealed class CombatMissionStateMachine
{
    private CombatMissionState state=new(CombatMissionPhase.ENTRY,BattlefieldAspect.Unknown,"等待本次出击数据",0);
    public CombatMissionState Update(BoardSnapshot b,AircraftEngagement engagement,BattlefieldState battlefield,bool dead,double clock)
    {
        var manual=b.Text("copilot.manual_phase");
        var phase=dead?CombatMissionPhase.DEAD:manual=="APPROACHING"?CombatMissionPhase.APPROACHING:b.Text("navigation.return_stage")=="APPROACHING"?CombatMissionPhase.APPROACHING:b.Text("copilot.assistance") is "RTB" or "Landing"?CombatMissionPhase.RTB:Enum.TryParse<CombatMissionPhase>(manual,out var chosen)?chosen:!b.Bool("telemetry.valid")?CombatMissionPhase.ENTRY:engagement.Engaging==true||battlefield.Aspect is BattlefieldAspect.Hot or BattlefieldAspect.Cold?CombatMissionPhase.ENGAGING:b.Text("flight.phase")=="Climb"?CombatMissionPhase.CLIMBING:CombatMissionPhase.ENTRY;
        string reason=phase switch{CombatMissionPhase.DEAD=>manual=="DEAD"?"用户手动选择 DEAD，等待重生或重新选择状态":"本人新增死亡战报确认，等待重生地图与载具",CombatMissionPhase.APPROACHING=>b.Text("navigation.return_reason")??"接近选定机场，启用进近检查",CombatMissionPhase.RTB=>b.Text("copilot.rtb_reason")??"用户返航／降落请求（Winchester 需明确确认）",CombatMissionPhase.ENGAGING=>engagement.Engaging==true?engagement.Reason:battlefield.Reason,CombatMissionPhase.CLIMBING=>"飞行阶段持续确认爬升",_=>b.Bool("telemetry.valid")?"进入／常规飞行，尚未确认交战或返航":"等待有效遥测"};
        if(manual!=null&&phase.ToString()==manual&&!dead)reason="用户手动选择 "+manual+"；实时数据仍需单独有效";
        state=new(phase,phase is CombatMissionPhase.RTB or CombatMissionPhase.APPROACHING or CombatMissionPhase.DEAD?BattlefieldAspect.Unknown:battlefield.Aspect,reason,state.Phase==phase?state.Entered:clock);return state;
    }
}
