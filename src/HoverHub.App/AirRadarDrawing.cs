using System.Globalization;
using System.Windows;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

internal static class AirRadarDrawing
{
    internal static void Draw(DrawingContext dc,WarThunderSnapshot? snapshot,AirRadarContact[] contacts,AirRadarCoverage? coverage,
        Func<double,double,double,Point> project,Action<string,Point,double,Brush> text,bool threeD,bool distanceVectors,bool motionVectors)
    {
        if(snapshot?.Player is not {} player || AirRadarProjection.MapMeters(snapshot) is not {} meters)return;
        double ownAltitude=threeD?WarThunderFlight.Read(snapshot).Altitude??0:0;
        void Path(RadarPoint[] points,double z,Pen pen,Brush? fill=null,Point? start=null)
        {
            if(points.Length==0)return;var geometry=new StreamGeometry();
            using(var context=geometry.Open())
            {
                context.BeginFigure(start??project(points[0].X,points[0].Y,z),fill!=null,fill!=null);
                foreach(var point in points)context.LineTo(project(point.X,point.Y,z),true,false);
            }
            dc.DrawGeometry(fill,pen,geometry);
        }
        if(coverage!=null)
        {
            var origin=project(player.X,player.Y,ownAltitude);
            var scan=AirRadarProjection.RangeArc(player,meters.Width,meters.Height,coverage.RangeMeters,coverage.BearingDegrees,coverage.ScanAzimuthDegrees);
            var scanPen=new Pen(coverage.Confirmed?Brushes.Turquoise:Brushes.SlateGray,1){DashStyle=coverage.Confirmed?DashStyles.Solid:DashStyles.Dash};
            Path(scan,ownAltitude,scanPen,new SolidColorBrush(Color.FromArgb(18,70,210,190)),origin);
            for(int i=1;i<=4;i++)
            {
                double range=coverage.RangeMeters*i/4;
                var arc=AirRadarProjection.RangeArc(player,meters.Width,meters.Height,range,coverage.BearingDegrees,coverage.DisplayAzimuthDegrees);
                Path(arc,ownAltitude,new Pen(new SolidColorBrush(Color.FromArgb(110,140,175,175)),.7){DashStyle=DashStyles.Dash});
                var label=arc[^1];text((range/1000).ToString("0.#",CultureInfo.InvariantCulture)+" km",project(label.X,label.Y,ownAltitude),8,Brushes.LightSlateGray);
                if(i==4){dc.DrawLine(scanPen,origin,project(arc[0].X,arc[0].Y,ownAltitude));dc.DrawLine(scanPen,origin,project(arc[^1].X,arc[^1].Y,ownAltitude));}
            }
        }
        foreach(var contact in contacts.Take(16))
        {
            var footprint=AirRadarProjection.Footprint(contact,player,meters.Width,meters.Height);
            Path(footprint,0,new Pen(Brushes.DarkOrange,.7),new SolidColorBrush(Color.FromArgb(35,255,170,60)));
            double z=threeD?contact.EstimatedAltitude??ownAltitude:0;
            var target=project(contact.X,contact.Y,z);
            if(distanceVectors)Arrow(dc,project(player.X,player.Y,ownAltitude),target,Brushes.Orange,true);
            dc.DrawEllipse(null,new Pen(Brushes.Orange,1.2),target,4,4);
            if(contact.LockFrame)dc.DrawRectangle(null,new Pen(Brushes.Orange,1.4),new Rect(target.X-7,target.Y-7,14,14));
            text((contact.TrackId.Length>0?contact.TrackId+" ":"")+$"d≈{contact.SlantRangeMeters/1000:0.#}km"+(contact.LockFrame?" 框选":"")+(threeD && !contact.ElevationCalibrated?" H?":""),new(target.X+5,target.Y+3),9,Brushes.Orange);
            if(threeD && contact.ElevationCalibrated && contact.AltitudeMin is double low && contact.AltitudeMax is double high)
                dc.DrawLine(new Pen(Brushes.Orange,2){DashStyle=DashStyles.Dot},project(contact.X,contact.Y,low),project(contact.X,contact.Y,high));
            if(motionVectors && contact.VelocityEast is double vx && contact.VelocityNorth is double vn)
            {
                var end=project(contact.X+vx*3/meters.Width,contact.Y-vn*3/meters.Height,z);
                Arrow(dc,target,end,Brushes.DeepSkyBlue,false);
                text($"v投影≈{Math.Sqrt(vx*vx+vn*vn)*3.6:0}km/h · 3s",new(end.X+4,end.Y-10),8,Brushes.DeepSkyBlue);
            }
        }
    }
    private static void Arrow(DrawingContext dc,Point start,Point end,Brush color,bool dashed)
    {
        dc.DrawLine(new Pen(color,1.1){DashStyle=dashed?DashStyles.Dash:DashStyles.Solid},start,end);
        var direction=end-start;if(direction.Length<2)return;direction.Normalize();var side=new Vector(-direction.Y,direction.X);
        dc.DrawLine(new Pen(color,1.1),end,end-direction*6+side*3);dc.DrawLine(new Pen(color,1.1),end,end-direction*6-side*3);
    }
    internal static void Scale(DrawingContext dc,WarThunderSnapshot? snapshot,Func<double,double,double,Point> project,Action<string,Point,double,Brush> text,double x,double y)
    {
        if(snapshot?.Player is not {} player || AirRadarProjection.MapMeters(snapshot) is not {} meters)return;
        double altitude=WarThunderFlight.Read(snapshot).Altitude??0;var origin=project(player.X,player.Y,altitude);
        var east=project(player.X+1000/meters.Width,player.Y,altitude)-origin;
        var north=project(player.X,player.Y-1000/meters.Height,altitude)-origin;var vector=east.Length>=north.Length?east:north;
        if(vector.Length<.001)return;
        double wanted=70/vector.Length*1000,power=Math.Pow(10,Math.Floor(Math.Log10(wanted))),fraction=wanted/power;
        double distance=(fraction>=5?5:fraction>=2?2:1)*power;
        vector*=distance/1000;if(vector.Y>0)vector=-vector;
        var start=new Point(x,y);var end=start+vector;dc.DrawLine(new Pen(Brushes.White,2),start,end);
        text((distance>=1000?(distance/1000).ToString("0.#")+" km":distance.ToString("0")+" m")+" 投影刻度",new(x,y+3),8,Brushes.LightSlateGray);
    }
}
