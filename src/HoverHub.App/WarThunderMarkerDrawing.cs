using System.Windows;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

internal static class WarThunderMarkerDrawing
{
    internal static void Draw(DrawingContext dc,WarThunderMapMarker marker,Point point,double size)
    {
        var edge=new Pen(Brushes.Black,.7);
        if(marker.Side==WarThunderMarkerSide.Blue)
        {
            var blue=new SolidColorBrush(Color.FromRgb(93,153,255));
            // Many ground map markers have no heading; retain north-up instead of inventing one.
            Vector direction=marker.Object.Dx is double dx && marker.Object.Dy is double dy && double.IsFinite(dx) && double.IsFinite(dy) && dx*dx+dy*dy>.001 ? new(dx,dy) : new(0,-1);
            direction.Normalize(); var perpendicular=new Vector(-direction.Y,direction.X);
            var geometry=new StreamGeometry();
            using(var shape=geometry.Open())
            {
                shape.BeginFigure(point+direction*size,true,true);
                shape.LineTo(point-direction*size*.75+perpendicular*size*.75,true,false);
                shape.LineTo(point-direction*size*.75-perpendicular*size*.75,true,false);
            }
            geometry.Freeze(); dc.DrawGeometry(blue,edge,geometry);
        }
        else
        {
            Brush fill=marker.Side==WarThunderMarkerSide.Red ? new SolidColorBrush(Color.FromRgb(230,123,114)) : Brushes.LightSlateGray;
            dc.DrawEllipse(fill,edge,point,size*.7,size*.7);
        }
    }
}
