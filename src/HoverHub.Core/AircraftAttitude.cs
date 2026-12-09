using System.Globalization;
namespace HoverHub.Core;

public sealed record AircraftAttitudeFrame(DateTimeOffset Time,double? Heading,double? Pitch,double? Roll,double? TrackHeading,double? TrackElevation,double? GroundSpeed,string TrackReason);
public sealed class AircraftAttitudeEstimator
{
    private WarThunderSnapshot? anchor;
    public void Reset(){anchor=null;last=null;}
    public static AircraftAttitudeFrame Pose(WarThunderSnapshot s)
    {
        double? N(string key)=>s.Vehicle.Valid && s.IndicatorValues?.TryGetValue(key,out var raw)==true && double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out var n) && double.IsFinite(n)?n:null;
        double? heading=AircraftLandingGuidance.Heading(s);
        if(heading==null && N("compass") is >=0 and <=360)heading=N("compass");
        // Established 8111 adapter convention: instrument pitch/roll are degrees,
        // negated for positive nose-up/right bank. See ATTITUDE_DIRECTION.md sources.
        double? pitch=N("aviahorizon_pitch") is >=-90 and <=90? -N("aviahorizon_pitch"):null;
        double? roll=N("aviahorizon_roll") is >=-360 and <=360?AircraftLandingGuidance.Wrap(-N("aviahorizon_roll")!.Value):null;
        return new(s.Time,heading,pitch,roll,null,null,null,"姿态仪转换");
    }
    public AircraftAttitudeFrame Observe(WarThunderSnapshot s)
    {
        var orientation=Pose(s);double? heading=orientation.Heading,pitch=orientation.Pitch,roll=orientation.Roll;
        AircraftAttitudeFrame Result(double? course,double? elevation,double? speed,string reason)=>new(s.Time,heading,pitch,roll,course,elevation,speed,reason);
        bool usable=s.OwnPositionAvailable && s.RunwayBounds is{Valid:true} && s.Vehicle.Valid;
        if(!usable){Reset();return Result(null,null,null,"实际航迹不可用：地图／自机坐标缺失");}
        if(anchor==null || anchor.MapKey!=s.MapKey || anchor.Vehicle.Type!=s.Vehicle.Type){anchor=s;last=null;return Result(null,null,null,"实际航迹不可用：等待下一次有效位移采样");}
        double dt=(s.Time-anchor.Time).TotalSeconds;
        if(dt<=0 || dt>2){anchor=s;last=null;return Result(null,null,null,"实际航迹不可用：采样中断／时间异常");}
        if(dt<.3)return Result(last?.TrackHeading,last?.TrackElevation,last?.GroundSpeed,last?.TrackReason??"等待采样");
        var p=s.RunwayBounds!.Meters(s.Player!.X,s.Player.Y);var old=anchor.RunwayBounds!.Meters(anchor.Player!.X,anchor.Player.Y);
        double vx=(p.X-old.X)/dt,vn=-(p.Y-old.Y)/dt,speed=double.Hypot(vx,vn);anchor=s;
        if(!double.IsFinite(speed) || speed>2000 || speed<3){last=Result(null,null,null,speed<3?"实际航迹不可用：静止／位移过小":"实际航迹不可用：位置跳变");return last;}
        double? vertical=WarThunderFlight.Read(s).Climb;
        last=Result((Math.Atan2(vx,vn)*180/Math.PI+360)%360,vertical is double vs?Math.Atan2(vs,speed)*180/Math.PI:null,speed,vertical==null?"水平地面航迹估算；垂直不可用，绿向量仅为水平投影":"地面航迹估算：连续位置差＋有效 Vy");return last;
    }
    private AircraftAttitudeFrame? last;
}
public sealed class ApproachRangeGate
{
    public bool Active{get;private set;}
    public bool Update(double distance,double threshold)
    {if(!double.IsFinite(distance) || !double.IsFinite(threshold) || distance<0 || threshold<=0){Active=false;return false;}if(distance<=threshold)Active=true;else if(distance>threshold+1500)Active=false;return Active;}
    public void Reset()=>Active=false;
}
public sealed class RunwayEntrySelector
{
    private string key="";private double changed;private double? passedSince;
    public static bool Closest(RunwaySegment runway,RunwayMapBounds bounds,double x,double y,double? heading)
    {
        var p=bounds.Meters(x,y);var a=bounds.Meters(runway.Sx,runway.Sy);var b=bounds.Meters(runway.Ex,runway.Ey);
        double da=double.Hypot(p.X-a.X,p.Y-a.Y),db=double.Hypot(p.X-b.X,p.Y-b.Y);
        if(Math.Abs(da-db)>150 || heading==null)return db<da;
        double h=Math.Atan2(b.X-a.X,-(b.Y-a.Y))*180/Math.PI;
        return Math.Abs(AircraftLandingGuidance.Wrap(h+180-heading.Value))<Math.Abs(AircraftLandingGuidance.Wrap(h-heading.Value));
    }
    public bool Update(WarThunderSnapshot s,RunwaySegment runway,bool reverse,bool automatic,double now,double? elevation)
    {
        if(!automatic){key="";passedSince=null;return reverse;}
        string next=s.MapKey+runway.Key;
        if(key!=next){key=next;changed=now;passedSince=null;return Closest(runway,s.RunwayBounds!,s.Player!.X,s.Player.Y,AircraftLandingGuidance.Heading(s));}
        var path=AircraftLandingGuidance.Path(runway,s.RunwayBounds!,reverse,elevation)!;
        var reading=RunwayApproach.Read(runway,s.RunwayBounds!,s.Player!.X,s.Player.Y,reverse,RunwayApproach.Altitude(s),elevation)!;
        if(path==null || reading==null)return reverse;
        bool airborne=WarThunderFlight.Read(s).Tas is >80 && reading.HeightAboveRunway is not(>=-2 and <=8);
        bool passed=reading.Distance< -path.Length-500 && airborne;
        if(!passed){passedSince=null;return reverse;}passedSince??=now;
        if(now-passedSince.Value<1 || now-changed<8)return reverse;
        changed=now;passedSince=null;return !reverse;
    }
}
