using System.Globalization;
using System.Text.Json;
namespace HoverHub.Core;

public sealed record RunwaySegment(double Sx,double Sy,double Ex,double Ey)
{
    public string Key=>FormattableString.Invariant($"{Sx:R}/{Sy:R}/{Ex:R}/{Ey:R}");
}
public sealed record RunwayMapBounds(double MinX,double MinY,double MaxX,double MaxY)
{
    public bool Valid=>new[]{MinX,MinY,MaxX,MaxY}.All(double.IsFinite) && MaxX>MinX && MaxY>MinY;
    public (double X,double Y) Meters(double x,double y)=>(MinX+x*(MaxX-MinX),MinY+y*(MaxY-MinY));
}
public sealed record ApproachReading(double Distance,double Lateral,double? HeightError,double? HeightAboveRunway);


public static class RunwayApproach
{
    public const double SlopeDegrees=3;
    private static readonly double Angle=SlopeDegrees*Math.PI/180;
    private static double? Number(JsonElement item,string key)=>item.ValueKind==JsonValueKind.Object && item.TryGetProperty(key,out var v) && v.ValueKind==JsonValueKind.Number && v.TryGetDouble(out var n) && double.IsFinite(n)?n:null;
    public static RunwaySegment[] ParseRunways(JsonElement? root)
    {
        if(root?.ValueKind!=JsonValueKind.Array)return [];
        var result=new List<RunwaySegment>();
        foreach(var item in root.Value.EnumerateArray().Take(512))
        {
            if(item.ValueKind!=JsonValueKind.Object || !item.TryGetProperty("type",out var type) || type.ValueKind!=JsonValueKind.String || type.GetString()!="airfield")continue;
            var sx=Number(item,"sx");var sy=Number(item,"sy");var ex=Number(item,"ex");var ey=Number(item,"ey");
            if(sx==null || sy==null || ex==null || ey==null || sx==ex && sy==ey)continue;
            result.Add(new(sx.Value,sy.Value,ex.Value,ey.Value));
        }
        return result.Distinct().ToArray(); // Finite endpoints may lie outside the picture; never clamp them.
    }
    public static RunwayMapBounds? ParseBounds(JsonElement? root)
    {
        if(root is not {ValueKind:JsonValueKind.Object} map || !map.TryGetProperty("valid",out var valid) || valid.ValueKind!=JsonValueKind.True)return null;
        double[]? Pair(string key)
        {
            if(!map.TryGetProperty(key,out var a) || a.ValueKind!=JsonValueKind.Array || a.GetArrayLength()!=2)return null;
            var values=new List<double>();foreach(var v in a.EnumerateArray())
                if(v.ValueKind==JsonValueKind.Number && v.TryGetDouble(out var n) && double.IsFinite(n))values.Add(n);else return null;
            return values.ToArray();
        }
        var min=Pair("map_min");var max=Pair("map_max");
        if(min==null || max==null)return null;
        var bounds=new RunwayMapBounds(min[0],min[1],max[0],max[1]);return bounds.Valid?bounds:null;
    }
    public static double? Altitude(WarThunderSnapshot s)=>s.StateValid && s.StateValues?.TryGetValue("H, m",out var raw)==true
        && double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out var h) && double.IsFinite(h)?h:null;
    public static ApproachReading? Read(RunwaySegment runway,RunwayMapBounds bounds,double x,double y,bool reverse,double? altitude,double? elevation)
    {
        if(!bounds.Valid || !new[]{x,y,runway.Sx,runway.Sy,runway.Ex,runway.Ey}.All(double.IsFinite))return null;
        var a=bounds.Meters(reverse?runway.Ex:runway.Sx,reverse?runway.Ey:runway.Sy);
        var b=bounds.Meters(reverse?runway.Sx:runway.Ex,reverse?runway.Sy:runway.Ey);
        var p=bounds.Meters(x,y);double ux=b.X-a.X,uy=b.Y-a.Y,len=Math.Sqrt(ux*ux+uy*uy);
        if(!double.IsFinite(len) || len<1)return null;ux/=len;uy/=len;
        double dx=p.X-a.X,dy=p.Y-a.Y,distance=-(dx*ux+dy*uy),lateral=-dx*uy+dy*ux;
        if(!double.IsFinite(distance) || !double.IsFinite(lateral))return null;
        double? above=altitude is double h && elevation is double e && double.IsFinite(h) && double.IsFinite(e)?h-e:null;
        return new(distance,lateral,above-Math.Max(0,distance)*Math.Tan(Angle),above);
    }
}
