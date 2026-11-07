namespace HoverHub.Core;

// Screenshot-derived horizontal motion only. No extrapolation after contact loss.
public sealed class AirRadarTracks
{
    private sealed class Track(int id)
    {
        internal readonly string Id="R"+id;
        internal readonly List<(DateTimeOffset Time,double X,double Y)> Samples=[];
        internal double Error;
    }
    private readonly List<Track> tracks=[];
    private int nextId;
    public void Clear(){tracks.Clear();nextId=0;}
    public AirRadarContact[] Observe(AirRadarContact[] contacts,DateTimeOffset now,double mapWidth,double mapHeight)
    {
        if(!double.IsFinite(mapWidth+mapHeight) || mapWidth<=0 || mapHeight<=0)return [];
        tracks.RemoveAll(x=>now-x.Samples[^1].Time>TimeSpan.FromSeconds(1.6));
        var used=new HashSet<Track>();var result=new List<AirRadarContact>();
        foreach(var contact in contacts.Take(16))
        {
            double x=contact.X*mapWidth,y=contact.Y*mapHeight;
            if(!double.IsFinite(x+y+contact.SlantRangeMeters))continue;
            double error=Math.Max(100,contact.SlantRangeMeters*Math.Sin(Math.Max(1,contact.UncertaintyDegrees)*Math.PI/180));
            var nearby=tracks.Where(t=>!used.Contains(t) && now>t.Samples[^1].Time)
                .Where(t=>Math.Sqrt(Math.Pow(x-t.Samples[^1].X,2)+Math.Pow(y-t.Samples[^1].Y,2))<=1500*(now-t.Samples[^1].Time).TotalSeconds+Math.Max(error,t.Error)*2).ToArray();
            // Ambiguous associations deliberately start a fresh estimate.
            var track=nearby.Length==1?nearby[0]:new Track(++nextId);
            if(nearby.Length!=1)tracks.Add(track);used.Add(track);track.Error=error;
            track.Samples.Add((now,x,y));track.Samples.RemoveAll(p=>now-p.Time>TimeSpan.FromSeconds(12));
            double? east=null,north=null;
            var samples=track.Samples;
            if(samples.Count>=5 && (now-samples[0].Time).TotalSeconds>=2)
            {
                double span=(now-samples[0].Time).TotalSeconds;
                double displacement=Math.Sqrt(Math.Pow(x-samples[0].X,2)+Math.Pow(y-samples[0].Y,2));
                double avgT=samples.Average(p=>(p.Time-samples[0].Time).TotalSeconds),avgX=samples.Average(p=>p.X),avgY=samples.Average(p=>p.Y);
                double denominator=samples.Sum(p=>Math.Pow((p.Time-samples[0].Time).TotalSeconds-avgT,2));
                if(denominator>0 && displacement>error*1.5)
                {
                    double vx=samples.Sum(p=>((p.Time-samples[0].Time).TotalSeconds-avgT)*(p.X-avgX))/denominator;
                    double vy=samples.Sum(p=>((p.Time-samples[0].Time).TotalSeconds-avgT)*(p.Y-avgY))/denominator;
                    double residual=samples.Average(p=>Math.Sqrt(Math.Pow(p.X-(avgX+vx*((p.Time-samples[0].Time).TotalSeconds-avgT)),2)+Math.Pow(p.Y-(avgY+vy*((p.Time-samples[0].Time).TotalSeconds-avgT)),2)));
                    if(vx*vx+vy*vy<=1500*1500 && residual<=Math.Max(100,error*.75) && displacement/span<=1500){east=vx;north=-vy;}
                }
            }
            result.Add(contact with{TrackId=track.Id,VelocityEast=east,VelocityNorth=north});
        }
        if(tracks.Count>64)tracks.RemoveRange(0,tracks.Count-64);
        return result.ToArray();
    }
}
