using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using HoverHub.Core;
namespace HoverHub.App;

public partial class MainWindow
{
    private readonly AircraftAttitudeEstimator attitudeEstimator=new();
    private readonly CheckBox attitudeShow=new(){Content="开启独立 3D 飞行姿态窗口",Margin=new Thickness(0,6,0,6)};
    private readonly ComboBox attitudeCamera=new(){ItemsSource=new[]{"世界固定视角","跟随机头视角","跟随航迹视角"},SelectedIndex=0,Margin=new Thickness(0,6,0,6)};
    private readonly DispatcherTimer attitudeExpiry=new(){Interval=TimeSpan.FromMilliseconds(250)};
    private AircraftAttitudeWindow? attitudeWindow;
    private AircraftAttitudeFrame? attitudeFrame;
    private void InitializeAircraftAttitude()
    {
        var body=new StackPanel();body.Children.Add(new TextBlock{Text="独立姿态显示：蓝色向量＝机头方向，绿色向量＝连续地图位置估算的地面航迹。未知航迹会明确提示并隐藏绿向量，不以机头代替。",TextWrapping=TextWrapping.Wrap});
        body.Children.Add(attitudeShow);body.Children.Add(attitudeCamera);
        attitudeShow.Checked+=(_,_)=>{attitudeEstimator.Reset();attitudeExpiry.Start();UpdateAircraftAttitude(warThunderSnapshot);};
        attitudeShow.Unchecked+=(_,_)=>{attitudeExpiry.Stop();attitudeWindow?.Hide();attitudeEstimator.Reset();attitudeFrame=null;};
        attitudeCamera.SelectionChanged+=(_,_)=>{if(attitudeWindow!=null){attitudeWindow.CameraMode=attitudeCamera.SelectedIndex;attitudeWindow.SetFrame(attitudeFrame,HudMotion);}};
        attitudeExpiry.Tick+=(_,_)=>{if(attitudeFrame!=null && DateTimeOffset.UtcNow-attitudeFrame.Time>TimeSpan.FromMilliseconds(1500)){attitudeFrame=null;attitudeEstimator.Reset();attitudeWindow?.SetFrame(null,false);}};
        WarThunderPanel.Children.Add(new Expander{Header="飞行姿态 · 独立3D机头与地面航迹",Content=body,Margin=new Thickness(0,0,0,12)});
        router.Register("radar.attitude.show","开关独立3D姿态窗口",(r,ct)=>OnUi(r,()=>{if(r.String("value") is not("on" or "off"))return CommandResult.Fail(r,"invalid_arguments","value 为 on/off");attitudeShow.IsChecked=r.String("value")=="on";return CommandResult.Ok(r,"姿态窗口开关已更新");},ct));
        router.Register("radar.attitude.status","读取独立姿态及航迹估算，不发送游戏输入",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"姿态与航迹",new{enabled=attitudeShow.IsChecked==true,frame=attitudeFrame}),ct));
    }
    private void UpdateAircraftAttitude(WarThunderSnapshot? s)
    {
        if(Volatile.Read(ref combatDead)){SuspendAircraftAttitude();return;}
        if(attitudeShow.IsChecked!=true)return;
        attitudeWindow??=new AircraftAttitudeWindow();attitudeWindow.CameraMode=attitudeCamera.SelectedIndex;
        if(!warThunderEnabled || s==null || !s.Vehicle.Valid || s.Vehicle.Army=="tank" || DateTimeOffset.UtcNow-s.Time>TimeSpan.FromMilliseconds(1500))
        {attitudeFrame=null;attitudeEstimator.Reset();attitudeWindow.SetFrame(null,false);}
        else{attitudeFrame=attitudeEstimator.Observe(s);attitudeWindow.SetFrame(attitudeFrame,HudMotion);}
        if(!attitudeWindow.IsVisible)attitudeWindow.Show();
        ApplyOverlayPosition(attitudeWindow,"attitude");
    }
    private void SuspendAircraftAttitude()
    {attitudeExpiry.Stop();attitudeEstimator.Reset();attitudeFrame=null;attitudeWindow?.SetFrame(null,false);attitudeWindow?.Hide();}
}

internal sealed class AircraftAttitudeWindow : Window
{
    private readonly Viewport3D viewport=new();
    private readonly ModelVisual3D plane=new(),nose=new(),track=new();
    private readonly Model3D planeModel=Airplane();
    private readonly Model3D noseModel=Arrow(Colors.DeepSkyBlue),trackModel=Arrow(Colors.LimeGreen);
    private readonly QuaternionRotation3D pose=new(),velocity=new();
    private readonly PerspectiveCamera camera=new(){Position=new(4,3,6),LookDirection=new(-4,-3,-6),UpDirection=new(0,1,0),FieldOfView=45};
    private readonly TextBlock status=new(){Margin=new Thickness(12),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.White,FontSize=12};
    internal int CameraMode{get;set;}
    private bool hadPose,hadTrack;
    internal AircraftAttitudeWindow()
    {
        Title="HoverHub · 独立3D飞行姿态";Width=430;Height=390;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowActivated=false;ShowInTaskbar=false;Focusable=false;IsHitTestVisible=false;
        FontFamily=new FontFamily("Segoe UI Variable, Microsoft YaHei UI");UseLayoutRounding=true;
        var shadow=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.Black,BlurRadius=1,ShadowDepth=1,Opacity=1};shadow.Freeze();status.Effect=shadow;
        Left=SystemParameters.WorkArea.Right-Width-20;Top=SystemParameters.WorkArea.Top+50;
        var root=new Grid();Content=root;viewport.Camera=camera;viewport.Margin=new Thickness(0,20,0,100);root.Children.Add(viewport);
        var heading=new TextBlock{Text="3D 飞机姿态 · 蓝机头 / 绿地面航迹",Margin=new Thickness(12),Foreground=Brushes.White,FontSize=13,Effect=shadow};root.Children.Add(heading);status.VerticalAlignment=VerticalAlignment.Bottom;root.Children.Add(status);
        var lighting=new Model3DGroup();lighting.Children.Add(new AmbientLight(Color.FromRgb(150,150,150)));lighting.Children.Add(new DirectionalLight(Colors.White,new(-1,-2,-3)));viewport.Children.Add(new ModelVisual3D{Content=lighting});
        planeModel.Transform=new RotateTransform3D(pose);noseModel.Transform=new RotateTransform3D(pose);trackModel.Transform=new RotateTransform3D(velocity);
        viewport.Children.Add(plane);viewport.Children.Add(nose);viewport.Children.Add(track);
        var axes=new Model3DGroup();axes.Children.Add(Triangle(new(-2,0,0),new(2,0,0),new(2,.015,0),Colors.SlateGray));axes.Children.Add(Triangle(new(0,0,-2),new(0,0,2),new(.015,0,2),Colors.SlateGray));viewport.Children.Add(new ModelVisual3D{Content=axes});
        SourceInitialized+=(_,_)=>{var h=new WindowInteropHelper(this).Handle;Native.SetWindowLongPtrW(h,-20,(nint)(Native.GetWindowLongPtrW(h,-20).ToInt64()|Native.NoActivate|Native.ToolWindow|0x20));HwndSource.FromHwnd(h).AddHook((nint hwnd,int msg,nint wp,nint lp,ref bool handled)=>{if(msg==0x21){handled=true;return 3;}return 0;});};
        SetFrame(null,false);
    }
    internal static Quaternion Rotation(double heading,double pitch,double roll)=>new Quaternion(new Vector3D(0,1,0),heading)*new Quaternion(new Vector3D(1,0,0),-pitch)*new Quaternion(new Vector3D(0,0,1),-roll);
    // Right-handed scene: +X east/right, +Y up, -Z north/forward.
    internal static Quaternion WorldRotation(double heading,double pitch,double roll)=>Rotation(180-heading,pitch,-roll);
    private static void Rotate(QuaternionRotation3D target,Quaternion value,bool animate)
    {
        var old=target.Quaternion;if(Math.Abs(old.X*value.X+old.Y*value.Y+old.Z*value.Z+old.W*value.W)>.999999)return;
        target.BeginAnimation(QuaternionRotation3D.QuaternionProperty,null);target.Quaternion=old;
        if(animate)target.BeginAnimation(QuaternionRotation3D.QuaternionProperty,new QuaternionAnimation(old,value,TimeSpan.FromMilliseconds(120)){UseShortestPath=true});else target.Quaternion=value;
    }
    internal void SetFrame(AircraftAttitudeFrame? f,bool animate)
    {
        if(f?.Heading is not double h){plane.Content=nose.Content=track.Content=null;hadPose=hadTrack=false;status.Text="姿态数据不可用／已过期\n实际航迹不可用；未以机头方向代替。";return;}
        bool smoothPose=animate && hadPose;hadPose=true;
        plane.Content=planeModel;nose.Content=noseModel;Rotate(pose,WorldRotation(h,f.Pitch??0,f.Roll??0),smoothPose);
        if(f.TrackHeading is double course){track.Content=trackModel;Rotate(velocity,WorldRotation(course,f.TrackElevation??0,0),animate && hadTrack);hadTrack=true;}else{track.Content=null;hadTrack=false;}
        if(CameraMode>0 && (CameraMode!=2 || f.TrackHeading!=null))
        {
            double yaw=(CameraMode==2?f.TrackHeading??h:h)*Math.PI/180;double x=-Math.Sin(yaw)*6+Math.Cos(yaw)*3,z=Math.Cos(yaw)*6+Math.Sin(yaw)*3;camera.Position=new(x,3.5,z);camera.LookDirection=new(-x,-3.5,-z);
        }else{camera.Position=new(4,3,6);camera.LookDirection=new(-4,-3,-6);}
        string F(double? v)=>v?.ToString("0.0",CultureInfo.InvariantCulture)??"未知";
        status.Text=$"机头 {h:0.0}° · 俯仰 {F(f.Pitch)}° · 滚转 {F(f.Roll)}°\n航迹 {F(f.TrackHeading)}° · 航迹角 {F(f.TrackElevation)}°\n{f.TrackReason}"+(f.Pitch==null || f.Roll==null?"\n仅已知轴有效；缺失轴为中立示意":"");
    }
    private static GeometryModel3D Triangle(Point3D a,Point3D b,Point3D c,Color color)
    {
        var normal=Vector3D.CrossProduct(b-a,c-a);if(normal.Length>.000001)normal.Normalize();
        var mesh=new MeshGeometry3D{Positions=new Point3DCollection{a,b,c},TriangleIndices=new Int32Collection{0,1,2},Normals=new Vector3DCollection{normal,normal,normal}};mesh.Freeze();var material=new DiffuseMaterial(new SolidColorBrush(color));material.Freeze();return new(mesh,material){BackMaterial=material};
    }
    internal static Model3D Airplane()
    {
        return AircraftModel.Create();
    }
    internal static Model3D Arrow(Color color)
    {
        var g=new Model3DGroup();const int sides=8;
        for(int i=0;i<sides;i++)
        {
            double a=i*2*Math.PI/sides,b=(i+1)*2*Math.PI/sides;Point3D p=new(Math.Cos(a)*.025,Math.Sin(a)*.025,.25),q=new(Math.Cos(b)*.025,Math.Sin(b)*.025,.25),r=new(Math.Cos(a)*.025,Math.Sin(a)*.025,2.25),s=new(Math.Cos(b)*.025,Math.Sin(b)*.025,2.25);
            g.Children.Add(Triangle(p,q,r,color));g.Children.Add(Triangle(q,s,r,color));g.Children.Add(Triangle(new(Math.Cos(a)*.14,Math.Sin(a)*.14,2.2),new(Math.Cos(b)*.14,Math.Sin(b)*.14,2.2),new(0,0,2.75),color));
        }
        return g;
    }
}
