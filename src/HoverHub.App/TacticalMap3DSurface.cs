using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using HoverHub.Core;

namespace HoverHub.App;

// Orthographic 3D projection, drawn on demand. A flat datum is never presented as terrain.
internal sealed class TacticalMap3DSurface : FrameworkElement
{
    private WarThunderSnapshot? snapshot;
    private ImageSource? image;
    private AirRadarContact[] contacts=[];
    private TacticalCamera camera=new();
    internal ReturnFrame? ReturnRoute {get;set;}
    internal AdaptiveMapView? AdaptiveView {get;set;}
    internal bool Interactive { get; set; }=true;
    internal bool ShowMapImage { get; set; }
    internal double BackgroundAlpha { get; set; }=1;
    internal event Action<TacticalCamera>? CameraChanged;
    private Point dragPoint;
    private bool rolling;
    internal TacticalMap3DSurface()
    {
        MouseDown+=(_,e)=>
        {
            if(!Interactive || e.ChangedButton is not(MouseButton.Left or MouseButton.Right))return;
            dragPoint=e.GetPosition(this);rolling=e.ChangedButton==MouseButton.Right || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);CaptureMouse();e.Handled=true;
        };
        MouseMove+=(_,e)=>
        {
            if(!IsMouseCaptured)return;var point=e.GetPosition(this);var delta=point-dragPoint;dragPoint=point;
            ChangeCamera(rolling?camera with{Roll=camera.Roll+delta.X*.5}:camera with{Yaw=camera.Yaw+delta.X*.5,Pitch=camera.Pitch-delta.Y*.4});e.Handled=true;
        };
        MouseUp+=(_,e)=>{if(IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;}};
        MouseWheel+=(_,e)=>{if(!Interactive)return;ChangeCamera(camera with{Zoom=camera.Zoom*Math.Pow(1.15,e.Delta/120d)});e.Handled=true;};
        IsVisibleChanged+=(_,_)=>{if(!IsVisible && IsMouseCaptured)ReleaseMouseCapture();};
    }
    private void ChangeCamera(TacticalCamera value){camera=value.Normalized();InvalidateVisual();CameraChanged?.Invoke(camera);}
    internal RadarPoint ProjectWorld(double nx,double ny,double z,double width,double height,double scale,double viewportWidth,double viewportHeight)
    {
        var player=camera.FollowPlayer && snapshot?.OwnPositionAvailable==true?snapshot.Player:null;
        double altitude=player==null?0:WarThunderFlight.Read(snapshot).Altitude??0;
        var view=AdaptiveView;
        return (view==null?camera:camera with{Zoom=1}).Project(nx*width,ny*height,z,(view?.CenterX??player?.X??.5)*width,(view?.CenterY??player?.Y??.5)*height,view==null?altitude:0,scale,viewportWidth/2,viewportHeight*.56);
    }
    internal RwrBearing[] RwrBearings {get;set;}=[];
    private AirRadarCoverage? radarCoverage;
    private bool fitRadarScale,showDistanceVectors=true,showMotionVectors=true;
    internal void ConfigureRadarView(AirRadarCoverage? coverage,bool fit,bool distances,bool motion)
    {radarCoverage=coverage;fitRadarScale=fit;showDistanceVectors=distances;showMotionVectors=motion;}
    private TerrainContours? terrain;
    private bool terrainFlip;
    private DateTime nextDraw;
    internal void Update(WarThunderSnapshot? next,ImageSource? map,AirRadarContact[] radar,double azimuth,double elevation,TerrainContours? contours=null,bool flipY=false,double zoom=1,double roll=0,bool followPlayer=true)
    {
        var view=new TacticalCamera(zoom,azimuth,elevation,roll,followPlayer).Normalized();
        bool changed=camera!=view || terrain!=contours || terrainFlip!=flipY;snapshot=next;image=map;contacts=radar;camera=view;terrain=contours;terrainFlip=flipY;
        if(IsVisible && (changed || DateTime.UtcNow>=nextDraw)){nextDraw=DateTime.UtcNow.AddMilliseconds(250);InvalidateVisual();}
    }
    protected override void OnRender(DrawingContext dc)
    {
        double width=ActualWidth,height=ActualHeight;if(width<1 || height<1)return;
        dc.PushClip(new RectangleGeometry(new Rect(0,0,width,height),10,10));
        void Text(string text,Point point,double font,Brush brush)=>dc.DrawText(new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),font*GlobalTypography.Scale,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip),point);
        Text(terrain==null?"3D TACTICAL · 平面基准":"3D 等高线 · "+terrain.Map,new(9,8),10,Brushes.LightSeaGreen);
        var meters=AirRadarProjection.MapMeters(snapshot);
        if(meters==null){Text("等待 8111 有效地图坐标和范围",new(10,height/2),11,Brushes.LightGray);dc.Pop();return;}
        double mapWidth=meters.Value.Width,mapHeight=meters.Value.Height;
        double? altitude=WarThunderFlight.Read(snapshot).Altitude;
        double terrainTop=terrain?.Lines.Select(x=>x.Elevation).DefaultIfEmpty(0).Max()??0;
        double span=AdaptiveView?.SpanMeters??(fitRadarScale && radarCoverage!=null?2*radarCoverage.RangeMeters:Math.Max(mapWidth,mapHeight)+Math.Max(terrainTop,Math.Max(0,altitude??0))*.6);
        double scale=Math.Min(width,height)*.72/span;
        Point P(double x,double y,double z)
        {
            var point=ProjectWorld(x,y,z,mapWidth,mapHeight,scale,width,height);return new(point.X,point.Y);
        }
        var origin=P(0,0,0);var axisX=P(1,0,0)-origin;var axisY=P(0,1,0)-origin;
        var matrix=new Matrix(axisX.X,axisX.Y,axisY.X,axisY.Y,origin.X,origin.Y);
        if(Math.Abs(matrix.Determinant)>1e-8)
        {
            dc.PushTransform(new MatrixTransform(matrix));
            if(image!=null && ShowMapImage){dc.PushOpacity(.8*BackgroundAlpha);dc.DrawImage(image,new Rect(0,0,1,1));dc.Pop();}
            dc.Pop();
        }
        Text(AdaptiveView is{} automatic?$"{automatic.Mode} · {automatic.SpanMeters/1000:0.#} km 视野":$"×{camera.Zoom:0.##} · "+(camera.FollowPlayer?"围绕自身":"地图中心"),new(9,24),9,Brushes.LightSlateGray);
        var grid=new Pen(new SolidColorBrush(Color.FromArgb((byte)(90*BackgroundAlpha),130,170,180)),.6);
        for(int i=0;i<=8;i++){dc.DrawLine(grid,P(i/8d,0,0),P(i/8d,1,0));dc.DrawLine(grid,P(0,i/8d,0),P(1,i/8d,0));}
        if(terrain!=null)
        {
            int step=Math.Max(1,terrain.Lines.Sum(x=>x.Points.Length)/14000),budget=20000;
            var contourPen=new Pen(new SolidColorBrush(Color.FromArgb(160,135,190,125)),.7);
            foreach(var line in terrain.Lines)
            {
                if(budget<=0)break;
                var geometry=new StreamGeometry();
                using(var context=geometry.Open())
                {
                    var first=line.Points[0];context.BeginFigure(P(first.X,terrainFlip?1-first.Y:first.Y,line.Elevation),false,false);
                    for(int i=1;i<line.Points.Length && budget>0;i+=step,budget--){var point=line.Points[i];context.LineTo(P(point.X,terrainFlip?1-point.Y:point.Y,line.Elevation),true,false);}
                }
                dc.DrawGeometry(null,contourPen,geometry);
            }
        }
        ReturnRouteDrawing.Draw(dc,snapshot,ReturnRoute,P,Text);
        Text("N ↑",P(.5,0,0),9,Brushes.LightGray);
        foreach(var marker in WarThunderMapMarkers.Read(snapshot))WarThunderMarkerDrawing.Draw(dc,marker,P(marker.Object.X,marker.Object.Y,0),3);
        if(snapshot?.Player is {} player)
        {
            Point ground=P(player.X,player.Y,0),own=P(player.X,player.Y,altitude??0);
            dc.DrawLine(new Pen(Brushes.Turquoise,1){DashStyle=DashStyles.Dash},ground,own);dc.DrawEllipse(Brushes.Turquoise,null,own,4,4);
            Text(altitude.HasValue?$"自机 {altitude:0} m":"自机高度未知",new(own.X+6,own.Y-14),10,Brushes.Turquoise);
            AirRadarDrawing.Draw(dc,snapshot,contacts,radarCoverage,P,Text,true,showDistanceVectors,showMotionVectors);
            AirRadarDrawing.Scale(dc,snapshot,P,Text,12,height-42);
            RwrDrawing.Draw(dc,snapshot,RwrBearings,P,Text,Math.Min(width,height)*.28,true);
        }
        Text(terrain==null?"底图 Z=0 仅为基准 · 未知高度标记只作投影":$"等高距 {terrain.Interval:0.#}m · 非连续地形网格／非目标高度",new(8,height-18),9,Brushes.LightSlateGray);
        dc.Pop();
    }
}
