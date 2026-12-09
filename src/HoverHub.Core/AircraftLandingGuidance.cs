namespace HoverHub.Core;

// Metres in map/world axes: +X east/right, +Y south/down. A path is fixed at
// selection, not translated or rotated with the aircraft. Heading is north=0.
public sealed record LandingPath(double EntryX,double EntryY,double EndX,double EndY,double? Elevation)
{
    public double Length=>double.Hypot(EndX-EntryX,EndY-EntryY);
    public (double X,double Y) Axis=>((EndX-EntryX)/Length,(EndY-EntryY)/Length);
    public (double X,double Y,double? Height) At(double beforeEntry)
    {var u=Axis;return(EntryX-u.X*beforeEntry,EntryY-u.Y*beforeEntry,Elevation+beforeEntry*Math.Tan(3*Math.PI/180));}
}
public sealed record LandingCue(double WorldX,double WorldY,double? WorldHeight,double Right,double Forward,double? Up,double Distance,double Bearing,double? ElevationAngle)
{
    public bool Behind=>Forward<0;
    // Symbolic angular panel, NOT a camera projection/FOV. Never map metres to pixels.
    public RadarPoint Display=>new(Math.Clamp(Bearing/75,-.92,.92),ElevationAngle is double e?-Math.Clamp(e/25,-.75,.75):0);
}
public sealed record LandingGuidance(LandingCue Aim,LandingCue Runway,double Heading,double? HeadingError,string Phase,ApproachReading? Reading)
{public IReadOnlyList<LandingCue> PathCues{get;init;}=[];}
public sealed record MapAirfield(double X,double Y)
{public string Key=>FormattableString.Invariant($"point:{X:R}/{Y:R}");}

public static class AircraftLandingGuidance
{
    public static double Wrap(double angle)=>(angle%360+540)%360-180;
    public static double? Heading(WarThunderSnapshot s)
    {
        // Same Player direction convention already used by AirRadarProjection.
        // Do not guess units/sign of the raw compass instrument or use velocity as yaw.
        if(s.Player is not{Dx:double dx,Dy:double dy} || !double.IsFinite(dx+dy) || dx*dx+dy*dy<.00001)return null;
        return (Math.Atan2(dx,-dy)*180/Math.PI+360)%360;
    }
    public static LandingPath? Path(RunwaySegment runway,RunwayMapBounds bounds,bool reverse,double? elevation)
    {
        var a=bounds.Meters(reverse?runway.Ex:runway.Sx,reverse?runway.Ey:runway.Sy);
        var b=bounds.Meters(reverse?runway.Sx:runway.Ex,reverse?runway.Sy:runway.Ey);
        var path=new LandingPath(a.X,a.Y,b.X,b.Y,elevation);
        return bounds.Valid && double.IsFinite(path.Length) && path.Length>=1?path:null;
    }
    public static LandingCue Relative(double x,double y,double? height,double heading,double tx,double ty,double? targetHeight)
    {
        double yaw=heading*Math.PI/180,dx=tx-x,dy=ty-y;
        double right=dx*Math.Cos(yaw)+dy*Math.Sin(yaw),forward=dx*Math.Sin(yaw)-dy*Math.Cos(yaw);
        double range=double.Hypot(dx,dy);double? up=targetHeight-height;
        return new(tx,ty,targetHeight,right,forward,up,range,Wrap(Math.Atan2(right,forward)*180/Math.PI),up is double z?Math.Atan2(z,range)*180/Math.PI:null);
    }
    public static LandingGuidance? Read(WarThunderSnapshot s,LandingPath? path,(double X,double Y)? airport=null)
    {
        if(s.RunwayBounds is not{Valid:true} bounds || s.Player==null || !s.MapValid || Heading(s) is not double heading)return null;
        var p=bounds.Meters(s.Player.X,s.Player.Y);double? height=RunwayApproach.Altitude(s);
        if(!double.IsFinite(p.X+p.Y) || path!=null && (!double.IsFinite(path.Length) || path.Length<1))return null;
        if(path==null)
        {
            if(airport is not{} point)return null;
            var cue=Relative(p.X,p.Y,height,heading,point.X,point.Y,null);
            return new(cue,cue,heading,null,"返航 · 机场方向（无跑道端点）",null);
        }
        var u=path.Axis;double dx=p.X-path.EntryX,dy=p.Y-path.EntryY;
        double distance=-(dx*u.X+dy*u.Y),lateral=-dx*u.Y+dy*u.X;
        double? above=height-path.Elevation;
        var reading=new ApproachReading(distance,lateral,above-Math.Max(0,distance)*Math.Tan(3*Math.PI/180),above);
        double runwayHeading=(Math.Atan2(u.X,-u.Y)*180/Math.PI+360)%360;
        double error=Wrap(runwayHeading-heading);
        bool final=distance>0 && distance<=6000 && Math.Abs(lateral)<=600 && Math.Abs(error)<=60;
        // Aim point can slide along the FIXED standard centreline to join ahead.
        // Entry, runway axis and 3-degree line themselves never move with aircraft.
        double aimDistance=Math.Clamp(distance-Math.Max(1000,2*Math.Abs(lateral)),0,5000);
        if(distance<=0)aimDistance=0;
        var aim=path.At(aimDistance);
        var runway=Relative(p.X,p.Y,height,heading,path.EntryX,path.EntryY,path.Elevation);
        return new(Relative(p.X,p.Y,height,heading,aim.X,aim.Y,aim.Height),runway,heading,error,
            distance<=0?"已越入口 · 核对后方／复飞":final?"进近 · 对正中轴与下滑道":"返航 · 接入固定进近航线",reading)
            {PathCues=Enumerable.Range(0,11).Select(i=>path.At(i*500)).Select(t=>Relative(p.X,p.Y,height,heading,t.X,t.Y,t.Height)).ToArray()};
    }
}
