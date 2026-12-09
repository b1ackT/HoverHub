namespace HoverHub.Core;
public sealed record MapVoiceCue(string Phrase,double Distance,string Kind);
public sealed class MapVoiceMonitor
{
    private string map="";private readonly Dictionary<string,(bool Near,bool Pass,double Last)> memory=[];
    private (double X,double Y,DateTimeOffset Time)? previous;
    public (string Kind,double Distance)[] Nearby{get;private set;}=[];
    public MapVoiceCue[] Observe(WarThunderSnapshot? s,DateTimeOffset now,double clock)
    {
        if(s is not{OwnPositionAvailable:true,RunwayBounds:{Valid:true} bounds,Player:{} player}||now-s.Time>TimeSpan.FromSeconds(1.5)){memory.Clear();previous=null;Nearby=[];return [];}
        if(map!=s.MapKey){memory.Clear();previous=null;map=s.MapKey;}
        var own=bounds.Meters(player.X,player.Y);var points=new List<(string Key,string Kind,double Distance)>();
        double D(double x,double y){var p=bounds.Meters(x,y);return Math.Sqrt(Math.Pow(p.X-own.X,2)+Math.Pow(p.Y-own.Y,2));}
        bool moving=previous is{} oldPosition&&s.Time-oldPosition.Time<TimeSpan.FromSeconds(1.5)&&Math.Sqrt(Math.Pow(own.X-oldPosition.X,2)+Math.Pow(own.Y-oldPosition.Y,2))>2; if(previous?.Time!=s.Time)previous=(own.X,own.Y,s.Time);
        foreach(var a in s.Airfields)points.Add(($"a:{a.X:R}:{a.Y:R}","airfield",D(a.X,a.Y)));
        foreach(var r in s.Runways){var a=bounds.Meters(r.Sx,r.Sy);var b=bounds.Meters(r.Ex,r.Ey);double dx=b.X-a.X,dy=b.Y-a.Y,t=Math.Clamp(((own.X-a.X)*dx+(own.Y-a.Y)*dy)/(dx*dx+dy*dy),0,1);double d=Math.Sqrt(Math.Pow(own.X-a.X-t*dx,2)+Math.Pow(own.Y-a.Y-t*dy,2));if(double.IsFinite(d))points.Add(("r:"+r.Key,"airfield",d));}
        foreach(var o in s.Objects){string kind=o.Type.StartsWith("respawn_base_",StringComparison.Ordinal)?"spawn":o.Type is "capture_zone" or "bombing_point" or "defending_point"?"objective":"";if(kind.Length>0)points.Add(($"{kind}:{o.X:R}:{o.Y:R}",kind,D(o.X,o.Y)));}
        var cues=new List<MapVoiceCue>();bool air=s.Vehicle.Army=="air";double near=air?3000:700,pass=air?600:150;
        Nearby=points.Where(p=>p.Distance<near).OrderBy(p=>p.Distance).Take(5).Select(p=>(p.Kind,p.Distance)).ToArray();
        foreach(var p in points.OrderBy(p=>p.Distance).Take(64))
        {var old=memory.GetValueOrDefault(p.Key,(false,false,double.NegativeInfinity));bool n=old.Item1,hit=old.Item2;string? phrase=null;
            if(p.Distance>near*1.3){n=false;hit=false;}else if(p.Distance<pass&&!hit&&moving){hit=true;n=true;phrase="map."+p.Kind+"_passing";}else if(p.Distance<near&&!n){n=true;phrase="map."+p.Kind+"_near";}
            double last=old.Item3;if(phrase!=null&&(phrase.EndsWith("_passing",StringComparison.Ordinal)||clock-last>=90)){cues.Add(new(phrase,p.Distance,p.Kind));last=clock;}memory[p.Key]=(n,hit,last);
        }
        if(memory.Count>256)memory.Clear();return cues.Take(1).ToArray();
    }
}
