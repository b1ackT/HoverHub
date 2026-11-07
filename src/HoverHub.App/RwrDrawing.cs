using System.Windows;
using System.Windows.Media;
using HoverHub.Core;
namespace HoverHub.App;

internal static class RwrDrawing
{
    internal static void Draw(DrawingContext dc,WarThunderSnapshot? snapshot,RwrBearing[] bearings,
        Func<double,double,double,Point> project,Action<string,Point,double,Brush> text,double length,bool threeD)
    {
        if(bearings.Length==0 || snapshot?.Player is not {} own || AirRadarProjection.MapMeters(snapshot) is not {} meters)return;
        double z=threeD?WarThunderFlight.Read(snapshot).Altitude??0:0;var start=project(own.X,own.Y,z);
        Vector Direction(double bearing)
        {double a=bearing*Math.PI/180;return project(own.X+Math.Sin(a)*1000/meters.Width,own.Y-Math.Cos(a)*1000/meters.Height,z)-start;}
        foreach(var bearing in bearings.Take(8))
        {
            var center=Direction(bearing.BearingDegrees);if(center.Length<.01)continue;
            double scale=length/center.Length;var end=start+center*scale;
            var geometry=new StreamGeometry();using(var g=geometry.Open())
            {g.BeginFigure(start,true,true);g.LineTo(start+Direction(bearing.BearingDegrees-bearing.UncertaintyDegrees)*scale,true,false);g.LineTo(start+Direction(bearing.BearingDegrees+bearing.UncertaintyDegrees)*scale,true,false);}
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(28,255,110,80)),null,geometry);
            dc.DrawLine(new Pen(Brushes.Salmon,1.5){DashStyle=DashStyles.Dash},start,end);
            text($"RWR候选 {bearing.BearingDegrees:0}° · 距离未知",new(end.X+3,end.Y),9,Brushes.Salmon);
        }
    }
}
