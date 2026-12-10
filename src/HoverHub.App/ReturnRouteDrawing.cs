using System.Windows;
using System.Windows.Media;
using HoverHub.Core;
namespace HoverHub.App;
internal static class ReturnRouteDrawing
{
    internal static void Draw(DrawingContext dc,WarThunderSnapshot? s,ReturnFrame? route,Func<double,double,double,Point> project,Action<string,Point,double,Brush> label)
    {
        if(route is not{Available:true,Target:not null}||s?.RunwayBounds is not{Valid:true} bounds||s.MapKey!=route.MapKey||DateTimeOffset.UtcNow-route.Time>TimeSpan.FromSeconds(1.5))return;
        var pen=new Pen(Brushes.DeepSkyBlue,2){DashStyle=DashStyles.Dash};Point? old=null;
        foreach(var p in route.Route){var point=project((p.X-bounds.MinX)/(bounds.MaxX-bounds.MinX),(p.Y-bounds.MinY)/(bounds.MaxY-bounds.MinY),0);if(old is{} start)dc.DrawLine(pen,start,point);old=point;}
        var end=project((route.Target.X-bounds.MinX)/(bounds.MaxX-bounds.MinX),(route.Target.Y-bounds.MinY)/(bounds.MaxY-bounds.MinY),0);dc.DrawEllipse(null,new Pen(Brushes.DeepSkyBlue,2),end,7,7);
        label((route.GoAround?"复飞重接入":route.Stage==ReturnStage.RTB?"RTB":"APPROACHING")+" · "+route.Target.Name,new(end.X+9,end.Y-12),9,Brushes.DeepSkyBlue);
    }
}
