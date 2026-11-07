using System.Text.Json;
using System.Text.RegularExpressions;

namespace HoverHub.Core;

public sealed record TerrainContourLine(double Elevation,RadarPoint[] Points);
public sealed record TerrainContours(string Map,string Source,double MinX,double MinY,double MaxX,double MaxY,double Interval,TerrainContourLine[] Lines)
{
    public static bool ValidMapName(string value)=>Regex.IsMatch(value,@"^[a-zA-Z0-9_]{1,80}$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    public static TerrainContours Parse(byte[] payload,string? expectedMap=null)
    {
        if(payload.Length>16*1024*1024)throw new ArgumentException("Terrain JSON too large.");
        using var doc=JsonDocument.Parse(payload,new JsonDocumentOptions{MaxDepth=10});var meta=doc.RootElement.GetProperty("meta");
        string name=meta.GetProperty("map").GetString()??"";
        if(meta.GetProperty("crs").GetString()!="replay-world-meters" || !ValidMapName(name) || expectedMap!=null && name!=expectedMap)throw new ArgumentException("Terrain coordinate system/map mismatch.");
        var bounds=meta.GetProperty("bounds");double N(string key)=>bounds.GetProperty(key).GetDouble();
        double minX=N("minX"),minY=N("minY"),maxX=N("maxX"),maxY=N("maxY"),interval=meta.GetProperty("contourIntervalM").GetDouble();
        if(!double.IsFinite(minX+minY+maxX+maxY+interval) || maxX-minX is <100 or >1000000 || maxY-minY is <100 or >1000000 || interval is <=0 or >5000)throw new ArgumentException("Terrain bounds invalid.");
        var all=new List<TerrainContourLine>();int total=0;
        foreach(var level in doc.RootElement.GetProperty("contours").EnumerateArray().Take(512))
        {
            double elevation=level.GetProperty("elev").GetDouble();if(!double.IsFinite(elevation) || elevation is <-2000 or >15000)throw new ArgumentException("Terrain elevation invalid.");
            foreach(var raw in level.GetProperty("lines").EnumerateArray())
            {
                if(raw.ValueKind!=JsonValueKind.Array || raw.GetArrayLength()<4 || raw.GetArrayLength()%2!=0)continue;
                int count=raw.GetArrayLength()/2;total+=count;if(total>600000 || all.Count>=30000)throw new ArgumentException("Terrain point budget exceeded.");
                var points=new List<RadarPoint>();int step=Math.Max(1,(int)Math.Ceiling(count/1200d));
                for(int i=0;i<count;i+=step)
                {
                    double x=raw[i*2].GetDouble(),y=raw[i*2+1].GetDouble();
                    if(!double.IsFinite(x+y) || x<minX-1 || x>maxX+1 || y<minY-1 || y>maxY+1)throw new ArgumentException("Terrain point outside bounds.");
                    points.Add(new((x-minX)/(maxX-minX),1-(y-minY)/(maxY-minY)));
                }
                if(points.Count>1)all.Add(new(elevation,points.ToArray()));
            }
        }
        return new(name,meta.TryGetProperty("source",out var source)?source.GetString()??"unknown":"unknown",minX,minY,maxX,maxY,interval,all.ToArray());
    }
    public bool MatchesBounds(WarThunderSnapshot? snapshot)
    {
        var size=AirRadarProjection.MapMeters(snapshot);if(size==null || snapshot?.MapValues==null)return false;
        try
        {
            using var min=JsonDocument.Parse(snapshot.MapValues["map_min"]);using var max=JsonDocument.Parse(snapshot.MapValues["map_max"]);
            double tolerance=Math.Max(10,Math.Max(size.Value.Width,size.Value.Height)*.01);
            return Math.Abs(min.RootElement[0].GetDouble()-MinX)<=tolerance && Math.Abs(min.RootElement[1].GetDouble()-MinY)<=tolerance
                && Math.Abs(max.RootElement[0].GetDouble()-MaxX)<=tolerance && Math.Abs(max.RootElement[1].GetDouble()-MaxY)<=tolerance;
        }
        catch(Exception ex) when(ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException){return false;}
    }
}
