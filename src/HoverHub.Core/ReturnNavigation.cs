namespace HoverHub.Core;

public enum ReturnStage { None,RTB,APPROACHING }
public sealed record ReturnOptions
{
    public double FriendlyRadiusKm {get;init;}=12;
    public double ApproachKm {get;init;}=10;
    public double GearWarnKm {get;init;}=3;
    public double MaxIas {get;init;}=450;
    public double MaxSink {get;init;}=15;
    public bool Valid=>double.IsFinite(FriendlyRadiusKm+ApproachKm+GearWarnKm+MaxIas+MaxSink)&&FriendlyRadiusKm is>=2 and<=30&&ApproachKm is>=2 and<=30&&GearWarnKm is>=.5 and<=10&&MaxIas is>=100 and<=1000&&MaxSink is>=3 and<=60;
}
public sealed record FriendlyAirport(string Id,string Name,double X,double Y,RunwaySegment? Runway,MapAirfield? Point,double SpawnDistance);
public sealed record ReturnFrame(DateTimeOffset Time,string MapKey,ReturnStage Stage,string Reason)
{
    public FriendlyAirport[] Airports {get;init;}=[];
    public FriendlyAirport? Target {get;init;}
    public bool Available {get;init;}
    public bool Reverse {get;init;}
    public double? Distance {get;init;}
    public GuideWaypoint[] Route {get;init;}=[];
    public string[] Alerts {get;init;}=[];
    public string[] ActiveChecks {get;init;}=[];
    public bool GoAround {get;init;}
    public bool SessionChanged {get;init;}
    public ApproachReading? Reading {get;init;}
}
/// <summary>One sortie's inferred friendly airport inventory and selected return target. No polling/control.</summary>
public sealed class ReturnNavigation
{
    private string map="",vehicle="";private (double X,double Y)? spawn;private double capturedAt;
    private readonly List<FriendlyAirport> airports=[];
    private FriendlyAirport? target;private bool requested,reverse,goAround,finalSeen;private double? nearSince;
    private ReturnStage stage;
    private readonly Dictionary<string,(double? Since,double Last)> warnings=[];
    public void Reset(){map=vehicle="";spawn=null;airports.Clear();target=null;requested=reverse=goAround=finalSeen=false;nearSince=null;stage=ReturnStage.None;warnings.Clear();}
    public void Request(bool enabled){if(requested==enabled)return;requested=enabled;if(!enabled){target=null;stage=ReturnStage.None;goAround=finalSeen=false;}else if(stage==ReturnStage.None)stage=ReturnStage.RTB;nearSince=null;warnings.Clear();}
    public bool Select(string id,WarThunderSnapshot? s)
    {
        var airport=airports.FirstOrDefault(a=>a.Id==id);if(airport==null||s?.MapKey!=map)return false;
        target=airport;requested=true;stage=ReturnStage.RTB;goAround=finalSeen=false;nearSince=null;warnings.Clear();
        reverse=airport.Runway!=null&&s.RunwayBounds is{Valid:true}&&s.Player!=null&&RunwayEntrySelector.Closest(airport.Runway,s.RunwayBounds,s.Player.X,s.Player.Y,AircraftAttitudeEstimator.Pose(s).Heading);return true;
    }
    public ReturnFrame Update(WarThunderSnapshot? s,DateTimeOffset now,double clock,ReturnOptions options,double? elevation=null,bool forceApproach=false)
    {
        bool changed=false;var alerts=new List<string>();var checks=new List<string>();
        ReturnFrame Frame(string reason,bool valid=false,double? distance=null,GuideWaypoint[]? route=null,ApproachReading? reading=null)=>new(now,map,requested?stage:ReturnStage.None,reason){Airports=airports.ToArray(),Target=target,Available=valid,Distance=distance,Reverse=reverse,Route=route??[],Alerts=alerts.ToArray(),ActiveChecks=checks.ToArray(),GoAround=goAround,SessionChanged=changed,Reading=reading};
        if(s?.MissionStatus is "success" or "fail" or "waiting"){bool hadSession=map.Length>0||requested;Reset();changed=hadSession;return Frame("对局结束／等待出生，重新记录机场");}
        if(!options.Valid)return Frame("返航阈值无效");
        if(s==null||s.MapKey.Length==0||!s.OwnPositionAvailable||s.RunwayBounds is not{Valid:true}||!WarThunderFlight.Available(s)||now-s.Time>TimeSpan.FromSeconds(1.5)||s.Time>now.AddSeconds(1)) {nearSince=null;warnings.Clear();return Frame("等待新鲜地图、自机位置和飞机遥测");}
        string type=s.Vehicle.Type;
        if(map.Length>0&&(map!=s.MapKey||vehicle.Length>0&&type.Length>0&&vehicle!=type)){Reset();changed=true;}
        map=s.MapKey;if(type.Length>0)vehicle=type;
        var bounds=s.RunwayBounds;var p=bounds.Meters(s.Player!.X,s.Player.Y);
        if(!double.IsFinite(p.X+p.Y))return Frame("自机坐标异常");
        if(spawn==null){spawn=p;capturedAt=clock;}
        if(clock-capturedAt<=8)
        {
            var candidates=new List<(double X,double Y,RunwaySegment? Runway,MapAirfield? Point)>();
            foreach(var r in s.Runways){var a=bounds.Meters(r.Sx,r.Sy);var b=bounds.Meters(r.Ex,r.Ey);if(double.IsFinite(a.X+a.Y+b.X+b.Y))candidates.Add(((a.X+b.X)/2,(a.Y+b.Y)/2,r,null));}
            foreach(var a in s.Airfields){var v=bounds.Meters(a.X,a.Y);if(double.IsFinite(v.X+v.Y))candidates.Add((v.X,v.Y,null,a));}
            foreach(var c in candidates.OrderBy(a=>double.Hypot(a.X-spawn.Value.X,a.Y-spawn.Value.Y)))
            {
                double distance=double.Hypot(c.X-spawn.Value.X,c.Y-spawn.Value.Y);
                if(distance>options.FriendlyRadiusKm*1000||airports.Any(a=>double.Hypot(a.X-c.X,a.Y-c.Y)<1500)||airports.Count>=8)continue;
                int index=airports.Count+1;airports.Add(new("friendly-"+index,"我方参考机场 "+index,c.X,c.Y,c.Runway,c.Point,distance));
            }
        }
        if(!requested)return Frame(airports.Count==0?"出生范围内未记录机场；不把中途遇到的机场自动改成我方":"出生附近参考机场已记录，本局锁定（归属为推定）");
        if(target==null)return Frame(airports.Count==0?"RTB：暂无出生侧参考机场，等待有效数据":"RTB：请在返航的子轮盘中选择机场");
        double d=double.Hypot(p.X-target.X,p.Y-target.Y);var flight=WarThunderFlight.Read(s);
        var reading=target.Runway!=null?RunwayApproach.Read(target.Runway,bounds,s.Player.X,s.Player.Y,reverse,flight.Altitude,elevation):null;
        var path=target.Runway!=null?AircraftLandingGuidance.Path(target.Runway,bounds,reverse,elevation):null;
        if(goAround&&reading is{Distance:>2000,Lateral:>-1500 and<1500}){goAround=false;finalSeen=false;nearSince=null;}
        if(!goAround&&(forceApproach||d<=options.ApproachKm*1000))
        {nearSince??=clock;if(forceApproach||clock-nearSince>=1.5)stage=ReturnStage.APPROACHING;}
        else if(goAround||d>(options.ApproachKm+1.5)*1000){stage=ReturnStage.RTB;nearSince=null;}
        void Warn(string id,bool condition,double confirm,double cooldown)
        {
            if(condition)checks.Add(id);
            var w=warnings.GetValueOrDefault(id,(null,double.NegativeInfinity));
            if(!condition)w.Item1=null;else{w.Item1??=clock;if(clock-w.Item1>=confirm&&clock-w.Item2>=cooldown){alerts.Add(id);w.Item2=clock;}}
            warnings[id]=w;
        }
        if(stage==ReturnStage.APPROACHING)
        {
            bool flying=flight.Tas>60&&reading?.HeightAboveRunway is not(>=-2 and<=10);
            Warn("approach.gear",flying&&d<=options.GearWarnKm*1000&&flight.Gear is>=0 and<90,1,20);
            Warn("approach.speed",flying&&flight.Ias>options.MaxIas,1,15);
            Warn("approach.sink",flying&&flight.Climb< -options.MaxSink,1,15);
            if(path!=null&&AircraftAttitudeEstimator.Pose(s).Heading is double heading&&Math.Abs(AircraftLandingGuidance.Wrap(Math.Atan2(path.Axis.X,-path.Axis.Y)*180/Math.PI-heading))<45&&reading is{Distance:>0 and<6000,Lateral:>-1000 and<1000})finalSeen=true;
            bool clearAir=reading?.HeightAboveRunway>20||flight.Climb is>3 or< -3;
            bool missed=finalSeen&&flying&&clearAir&&path!=null&&reading!=null&&reading.Distance< -path.Length-300;
            Warn("approach.go_around",missed,1,45);
            if(alerts.Contains("approach.go_around")){goAround=true;stage=ReturnStage.RTB;nearSince=null;}
        }
        else warnings.Clear();
        var destination=goAround&&path!=null?path.At(5000):(target.X,target.Y,(double?)null);
        GuideWaypoint[] route=[new(p.X,p.Y,null),new(destination.Item1,destination.Item2,null)];
        if(stage==ReturnStage.APPROACHING&&path!=null){var join=path.At(5000);route=[new(p.X,p.Y,null),new(join.X,join.Y,null),new(path.EntryX,path.EntryY,null),new(path.EndX,path.EndY,null)];}
        return Frame(goAround?"已错过跑道，建议复飞；按地图路线重新接入，不自动操纵":stage==ReturnStage.APPROACHING?"APPROACHING：选定机场范围内，启用降落引导及进近检查":"RTB：仅显示地图返航路线，未启用降落指示",true,d,route,reading);
    }
}
public static class MissionBehaviorPolicy
{
    public static bool CombatAllowed(bool dead,string? assistance,string? manual)=>!dead&&assistance is not("RTB" or "Landing")&&(string.IsNullOrEmpty(manual)||manual=="ENGAGING");
    public static bool IsCombatCall(string id)=>id is "combat.engaging" or "combat.going_hot" or "combat.going_cold";
    public static bool CanSpeak(string phase,string id)=>phase!="DEAD"&&(phase is not("RTB" or "APPROACHING")||!IsCombatCall(id));
}
