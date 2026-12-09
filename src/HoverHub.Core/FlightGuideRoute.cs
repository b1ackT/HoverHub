namespace HoverHub.Core;

public sealed record AirportSelection(RunwaySegment? Runway,MapAirfield? Airport,bool Reverse,double Distance);
public sealed record GuideWaypoint(double X,double Y,double? Height);
public sealed record FlightGuideRoute(string Purpose,IReadOnlyList<GuideWaypoint> Points)
{public GuideWaypoint? Origin{get;init;}}
public static class FlightRouteGuide
{
    public static LandingGuidance? Read(FlightGuideRoute route,WarThunderSnapshot snapshot,ref int progress)
    {
        if(route.Points.Count==0 || !snapshot.OwnPositionAvailable || snapshot.RunwayBounds is not{Valid:true} bounds || AircraftLandingGuidance.Heading(snapshot) is not double heading)return null;
        var p=bounds.Meters(snapshot.Player!.X,snapshot.Player.Y);var target=route.Points[^1];
        var cue=AircraftLandingGuidance.Relative(p.X,p.Y,RunwayApproach.Altitude(snapshot),heading,target.X,target.Y,target.Height);
        return Follow(new(cue,cue,heading,null,route.Purpose+" · 路线引导",null),route,snapshot,ref progress);
    }
    public static AirportSelection? Nearest(WarThunderSnapshot s)
    {
        if(!s.OwnPositionAvailable || s.RunwayBounds is not{Valid:true} bounds)return null;
        var p=bounds.Meters(s.Player!.X,s.Player.Y);var candidates=new List<AirportSelection>();
        foreach(var runway in s.Runways)
        {
            var path=AircraftLandingGuidance.Path(runway,bounds,false,null);if(path==null)continue;
            var u=path.Axis;double along=Math.Clamp((p.X-path.EntryX)*u.X+(p.Y-path.EntryY)*u.Y,0,path.Length);
            double distance=double.Hypot(p.X-path.EntryX-along*u.X,p.Y-path.EntryY-along*u.Y);
            candidates.Add(new(runway,null,RunwayEntrySelector.Closest(runway,bounds,s.Player!.X,s.Player.Y,AircraftLandingGuidance.Heading(s)),distance));
        }
        foreach(var airport in s.Airfields){var a=bounds.Meters(airport.X,airport.Y);candidates.Add(new(null,airport,false,double.Hypot(a.X-p.X,a.Y-p.Y)));}
        return candidates.OrderBy(x=>x.Distance).FirstOrDefault();
    }
    // Route is captured in world coordinates. Replanning only changes the feeder;
    // entry, runway centreline and 3-degree final remain attached to the runway.
    public static FlightGuideRoute Landing(LandingPath path,double x,double y,double? height,double heading)
    {
        var u=path.Axis;double before=-((x-path.EntryX)*u.X+(y-path.EntryY)*u.Y),lateral=-(x-path.EntryX)*u.Y+(y-path.EntryY)*u.X;
        double runwayHeading=Math.Atan2(u.X,-u.Y)*180/Math.PI;
        bool aligned=before>0 && before<=6500 && Math.Abs(lateral)<350 && Math.Abs(AircraftLandingGuidance.Wrap(runwayHeading-heading))<35;
        double joinDistance=aligned?Math.Clamp(before,500,6500):Math.Clamp(before-1500,2500,7000);
        var join=path.At(joinDistance);var points=new List<GuideWaypoint>();
        if(!aligned)points.AddRange(Feeder(x,y,height,heading,new(join.X,join.Y,join.Height),u.X,u.Y));
        for(double d=joinDistance;d>=0;d-=500){var point=path.At(d);points.Add(new(point.X,point.Y,point.Height));}
        if(points.Count==0 || double.Hypot(points[^1].X-path.EntryX,points[^1].Y-path.EntryY)>1)points.Add(new(path.EntryX,path.EntryY,path.Elevation));
        return new("Landing",points){Origin=new(x,y,height)};
    }
    // Navigation-only bombing ingress: deliberately no release time, blast radius,
    // ballistic accuracy or auto-release. A later ballistic adapter can add cues.
    public static FlightGuideRoute BombingIngress(double x,double y,double? height,double heading,GuideWaypoint target,double attackHeading,double ingressMeters=5000)
    {
        double a=attackHeading*Math.PI/180,ux=Math.Sin(a),uy=-Math.Cos(a);
        var ingress=new GuideWaypoint(target.X-ux*ingressMeters,target.Y-uy*ingressMeters,target.Height);
        return new("BombingIngress",Feeder(x,y,height,heading,ingress,ux,uy).Concat(new[]{target}).ToArray()){Origin=new(x,y,height)};
    }
    private static IEnumerable<GuideWaypoint> Feeder(double x,double y,double? height,double heading,GuideWaypoint join,double ux,double uy)
    {
        double yaw=heading*Math.PI/180,scale=Math.Clamp(double.Hypot(join.X-x,join.Y-y)/3,500,5000);
        double ax=x+Math.Sin(yaw)*scale,ay=y-Math.Cos(yaw)*scale,bx=join.X-ux*scale,by=join.Y-uy*scale;
        for(int i=1;i<=12;i++){double t=i/12d,q=1-t;yield return new(q*q*q*x+3*q*q*t*ax+3*q*t*t*bx+t*t*t*join.X,q*q*q*y+3*q*q*t*ay+3*q*t*t*by+t*t*t*join.Y,height is double h && join.Height is double j?h+(j-h)*t:null);}
    }
    public static LandingGuidance Follow(LandingGuidance baseline,FlightGuideRoute route,WarThunderSnapshot s,ref int progress)
    {
        var p=s.RunwayBounds!.Meters(s.Player!.X,s.Player.Y);double? h=RunwayApproach.Altitude(s);
        progress=Math.Clamp(progress,0,Math.Max(0,route.Points.Count-1));
        while(progress<route.Points.Count-1)
        {
            var target=route.Points[progress];double distance=double.Hypot(target.X-p.X,target.Y-p.Y);bool passed=false;
            var old=progress>0?route.Points[progress-1]:route.Origin;if(old!=null)passed=(p.X-target.X)*(target.X-old.X)+(p.Y-target.Y)*(target.Y-old.Y)>0;
            if(distance>=300 && !passed)break;progress++;
        }
        var cues=route.Points.Skip(progress).Select(t=>AircraftLandingGuidance.Relative(p.X,p.Y,h,baseline.Heading,t.X,t.Y,t.Height)).ToArray();
        return cues.Length==0?baseline:baseline with{Aim=cues[0],PathCues=cues,Phase=route.Purpose=="BombingIngress"?"Bombing ingress · 仅航线，无投弹解算":baseline.Reading?.Distance<=0?baseline.Phase:"路线引导 · 接入转弯 → 跑道对正 → 下滑"};
    }
}
