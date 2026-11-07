using System.Globalization;
using System.Text.Json;

namespace HoverHub.Core;

public sealed record AirRadarCalibration(double RangeMeters=20000,double AzimuthDegrees=60,double CenterOffsetDegrees=0,
    bool ElevationCalibrated=false,double ElevationCenterDegrees=0,double ElevationHalfWidthDegrees=10,double ScanAzimuthDegrees=60,double ScanElevationDegrees=15)
{
    public bool Valid=>double.IsFinite(RangeMeters+AzimuthDegrees+CenterOffsetDegrees+ElevationCenterDegrees+ElevationHalfWidthDegrees)
        && RangeMeters is >=500 and <=300000 && AzimuthDegrees is >=5 and <=180 && CenterOffsetDegrees is >=-180 and <=180
        && ElevationCenterDegrees is >=-80 and <=80 && ElevationHalfWidthDegrees is >=0 and <=45
        && Math.Abs(ElevationCenterDegrees)+ElevationHalfWidthDegrees<=90 && double.IsFinite(ScanAzimuthDegrees+ScanElevationDegrees)
        && ScanAzimuthDegrees is >0 and <=180 && ScanElevationDegrees is >0 and <=90;
}
public sealed record AirRadarContact(double X,double Y,double SlantRangeMeters,double BearingDegrees,double HorizontalMinMeters,double HorizontalMaxMeters,
    double? EstimatedAltitude,double? AltitudeMin,double? AltitudeMax,bool ElevationCalibrated,double UncertaintyDegrees)
{
    public string TrackId { get; init; }="";
    public double? VelocityEast { get; init; }
    public double? VelocityNorth { get; init; }
}
public sealed record AirRadarCoverage(double RangeMeters,double BearingDegrees,double DisplayAzimuthDegrees,double ScanAzimuthDegrees,double ScanElevationDegrees,bool Confirmed);
public static class AirRadarProjection
{
    public static AirRadarCoverage? Coverage(AirRadarCalibration calibration,WarThunderSnapshot? snapshot,bool confirmed)
    {
        if(!calibration.Valid || snapshot is not{OwnPositionAvailable:true,Vehicle.Army:"air"} || snapshot.Player?.Dx is not double dx || snapshot.Player.Dy is not double dy || !double.IsFinite(dx+dy) || dx*dx+dy*dy<.00001)return null;
        return new(calibration.RangeMeters,(Math.Atan2(dx,-dy)*180/Math.PI+calibration.CenterOffsetDegrees+360)%360,calibration.AzimuthDegrees,Math.Min(calibration.ScanAzimuthDegrees,calibration.AzimuthDegrees),calibration.ScanElevationDegrees,confirmed);
    }
    public static RadarPoint[] RangeArc(WarThunderMapObject player,double width,double height,double radius,double bearing,double angle)
    {
        if(width<=0 || height<=0 || !double.IsFinite(radius+bearing+angle))return [];
        return Enumerable.Range(0,33).Select(i=>{double a=(bearing-angle/2+angle*i/32)*Math.PI/180;return new RadarPoint(player.X+Math.Sin(a)*radius/width,player.Y-Math.Cos(a)*radius/height);}).ToArray();
    }
    public static RadarPoint[] Footprint(AirRadarContact contact,WarThunderMapObject player,double mapWidth,double mapHeight)
    {
        if(mapWidth<=0 || mapHeight<=0)return [];
        var points=new List<RadarPoint>();
        foreach(double radius in new[]{contact.HorizontalMaxMeters,contact.HorizontalMinMeters})
            for(int i=0;i<=8;i++)
            {
                double fraction=radius==contact.HorizontalMaxMeters?i/8d:1-i/8d;
                double angle=(contact.BearingDegrees-contact.UncertaintyDegrees+2*contact.UncertaintyDegrees*fraction)*Math.PI/180;
                points.Add(new(player.X+Math.Sin(angle)*radius/mapWidth,player.Y-Math.Cos(angle)*radius/mapHeight));
            }
        return points.ToArray();
    }
    public static (double Width,double Height)? MapMeters(WarThunderSnapshot? snapshot)
    {
        if(snapshot?.MapValid!=true || snapshot.MapValues==null)return null;
        try
        {
            using var min=JsonDocument.Parse(snapshot.MapValues["map_min"]);using var max=JsonDocument.Parse(snapshot.MapValues["map_max"]);
            double width=max.RootElement[0].GetDouble()-min.RootElement[0].GetDouble(),height=max.RootElement[1].GetDouble()-min.RootElement[1].GetDouble();
            return double.IsFinite(width+height) && width is >100 and <=1000000 && height is >100 and <=1000000?(width,height):null;
        }
        catch(Exception ex) when(ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException){return null;}
    }
    public static AirRadarContact? Project(VisualMapDetection detection,AirRadarCalibration calibration,WarThunderSnapshot? snapshot)
    {
        var size=MapMeters(snapshot);var player=snapshot?.Player;
        if(!calibration.Valid || snapshot is not {OwnPositionAvailable:true,Vehicle.Valid:true,Vehicle.Army:"air"} || size==null || player?.Dx is not double dx || player.Dy is not double dy
            || !double.IsFinite(dx+dy+detection.X+detection.Y) || detection.X is <0 or >1 || detection.Y is <0 or >1 || dx*dx+dy*dy<.00001)return null;
        double heading=Math.Atan2(dx,-dy),azimuth=(detection.X-.5)*calibration.AzimuthDegrees+calibration.CenterOffsetDegrees;
        double bearing=heading+azimuth*Math.PI/180,slant=(1-detection.Y)*calibration.RangeMeters;
        if(slant<50)return null;
        double low=calibration.ElevationCalibrated?Math.Max(-90,calibration.ElevationCenterDegrees-calibration.ElevationHalfWidthDegrees):-90;
        double high=calibration.ElevationCalibrated?Math.Min(90,calibration.ElevationCenterDegrees+calibration.ElevationHalfWidthDegrees):90;
        double center=calibration.ElevationCalibrated?calibration.ElevationCenterDegrees:0;
        double flat=slant*Math.Cos(center*Math.PI/180);
        double minHorizontal=slant*Math.Min(Math.Cos(low*Math.PI/180),Math.Cos(high*Math.PI/180))*.97;
        double maxHorizontal=slant*(low<=0 && high>=0?1:Math.Max(Math.Cos(low*Math.PI/180),Math.Cos(high*Math.PI/180)))*1.03;
        double? own=WarThunderFlight.Read(snapshot).Altitude;
        double? estimate=own+slant*Math.Sin(center*Math.PI/180);
        return new(player.X+Math.Sin(bearing)*flat/size.Value.Width,player.Y-Math.Cos(bearing)*flat/size.Value.Height,slant,(bearing*180/Math.PI+360)%360,
            Math.Max(0,minHorizontal),maxHorizontal,estimate,own+slant*Math.Sin(low*Math.PI/180),own+slant*Math.Sin(high*Math.PI/180),calibration.ElevationCalibrated,
            Math.Max(2,detection.Width*calibration.AzimuthDegrees/2));
    }
    // Reuse the bounded component detector by swapping green into its red channel.
    // Results remain unclassified sensor symbols: grid, text and IFF can also be green.
    public static VisualMapDetection[] DetectGreen(byte[] pixels,int width,int height,IReadOnlyList<NormalizedArea>? exclusions=null)
    {
        if(width is <8 or >1024 || height is <8 or >1024 || pixels.Length!=(long)width*height*4)throw new ArgumentException("Invalid radar frame.");
        byte[] swapped=(byte[])pixels.Clone();
        for(int i=0;i<swapped.Length;i+=4){swapped[i+2]=pixels[i+1];swapped[i+1]=pixels[i+2];}
        return VisualMapDetector.Detect(swapped,width,height,width*4,new(120,1.3,3,18),exclusions)
            .Where(x=>x.Width*width is >=2 and <=18 && x.Height*height is >=1 and <=12 && x.Width*width>=x.Height*height).Take(32).ToArray();
    }
}
