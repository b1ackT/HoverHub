using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HoverHub.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace HoverHub.App;

internal sealed class MinimapSurface : FrameworkElement
{
    internal ReturnFrame? ReturnRoute {get;set;}
    internal AdaptiveMapView? AdaptiveView {get;set;}
    internal ImageSource? MapImage { get; set; }
    internal bool ShowMapImage { get; set; }
    internal double BackgroundAlpha { get; set; }=1;
    internal WarThunderSnapshot? Snapshot { get; set; }
    internal RwrBearing[] RwrBearings {get;set;}=[];
    internal AirRadarContact[] RadarContacts { get; set; }=[];
    internal AirRadarCoverage? RadarCoverage {get;set;}
    internal bool ShowDistanceVectors {get;set;}=true;
    internal bool ShowMotionVectors {get;set;}=true;
    internal bool Editing { get; set; }
    internal bool StudyEditing { get; set; }
    internal MapStudyPin[] StudyPins { get; set; }=[];
    internal double Corners { get; set; } = 100;
    private Rect VisibleBounds()
    {
        var map=new Rect(10,30,280,250);
        double aspect=MapImage is { Width: >0,Height: >0 } image ? image.Width/image.Height : 1;
        double w=Math.Min(map.Width,map.Height*aspect),h=Math.Min(map.Height,map.Width/aspect);
        return new(map.X+(map.Width-w)/2,map.Y+(map.Height-h)/2,w,h);
    }
    private Rect MapBounds()
    {
        var r=VisibleBounds();if(AdaptiveView is not{} view||Snapshot?.RunwayBounds is not{Valid:true} b)return r;
        double ratio=Math.Max(b.MaxX-b.MinX,b.MaxY-b.MinY)/view.SpanMeters;
        return new(r.X+r.Width/2-view.CenterX*r.Width*ratio,r.Y+r.Height/2-view.CenterY*r.Height*ratio,r.Width*ratio,r.Height*ratio);
    }
    internal Point? MapPoint(Point local)
    {
        double scale=Math.Min(ActualWidth,ActualHeight)/300;
        if(scale<=0) return null;
        var map=MapBounds(); var point=new Point(local.X/scale,local.Y/scale);
        return VisibleBounds().Contains(point) ? new((point.X-map.X)/map.Width,(point.Y-map.Y)/map.Height) : null;
    }
    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        dc.PushTransform(new ScaleTransform(size / 300, size / 300));
        var mint = new SolidColorBrush(Color.FromRgb(113,215,190));
        void Text(string value, double x, double y, double font, Brush color) => dc.DrawText(new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),font*GlobalTypography.Scale,color,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(x,y));
        Text(Editing ? "MINIMAP · 拖动定位 / 右键完成" : StudyEditing ? "学习点 · 左键添加 / 右键删除" : "MINIMAP · N ↑ · 8111",10,7,11,mint);
        var map = MapBounds();
        // Preserve the full map aspect; overlays use exactly the same destination rectangle.
        dc.PushClip(new RectangleGeometry(VisibleBounds()));
        dc.PushOpacity(BackgroundAlpha);
        if (MapImage != null && ShowMapImage) dc.DrawImage(MapImage,map);
        else
        {
            var pen = new Pen(Brushes.DarkSlateGray,.6);
            for (int i=1;i<5;i++) { dc.DrawLine(pen,new(map.X+map.Width*i/5,map.Y),new(map.X+map.Width*i/5,map.Bottom)); dc.DrawLine(pen,new(map.X,map.Y+map.Height*i/5),new(map.Right,map.Y+map.Height*i/5)); }
        }
        dc.Pop();var snapshot = Snapshot;
        if (snapshot?.MapValid == true)
        {
            foreach(var marker in WarThunderMapMarkers.Read(snapshot))
            {
                var point = new Point(map.X+marker.Object.X*map.Width,map.Y+marker.Object.Y*map.Height);
                WarThunderMarkerDrawing.Draw(dc,marker,point,4);
            }
            if (snapshot.Player is { } player)
            {
                var point = new Point(map.X+player.X*map.Width,map.Y+player.Y*map.Height);
                dc.DrawEllipse(mint,new Pen(Brushes.Black,1),point,4,4);
                if (player.Dx is double dx && player.Dy is double dy && Math.Sqrt(dx*dx+dy*dy) > .001)
                { double n=Math.Sqrt(dx*dx+dy*dy); dc.DrawLine(new Pen(mint,2),point,new(point.X+dx/n*15,point.Y+dy/n*15)); }
            }
        }
        Point Project(double x,double y,double z)=>new(map.X+x*map.Width,map.Y+y*map.Height);
        void Label(string label,Point p,double font,Brush brush)=>Text(label,p.X,p.Y,font,brush);
        ReturnRouteDrawing.Draw(dc,snapshot,ReturnRoute,Project,Label);
        AirRadarDrawing.Draw(dc,snapshot,RadarContacts,RadarCoverage,Project,Label,false,ShowDistanceVectors,ShowMotionVectors);
        AirRadarDrawing.Scale(dc,snapshot,Project,Label,map.X+8,map.Bottom-24);
        RwrDrawing.Draw(dc,snapshot,RwrBearings,Project,Label,Math.Min(map.Width,map.Height)*.28,false);
        int number=0;
        foreach(var pin in StudyPins)
        {
            var point=new Point(map.X+pin.X*map.Width,map.Y+pin.Y*map.Height);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(194,148,255)),new Pen(Brushes.Black,.8),point,4,4);
            Text((++number).ToString(CultureInfo.InvariantCulture),point.X+5,point.Y-7,9,Brushes.White);
        }
        dc.Pop();
        Text(StudyPins.Length>0 ? $"紫点：自记学习点 {StudyPins.Length} · 非实时目标" : snapshot?.MapValid == true ? MapImage == null ? "底图暂不可用 · 地图对象" : snapshot.OwnPositionAvailable?"蓝▲ 队友 · 红● 红方 · 灰● 未分类载具":"底图可用 · 游戏未返回自身／单位坐标" : "等待有效地图数据",10,283,9,mint);
        dc.Pop();
    }
}

internal sealed class MinimapWindow : Window
{
    internal void SetAdaptiveView(AdaptiveMapView? view){Surface.AdaptiveView=view;tactical.AdaptiveView=view;}
    internal MinimapSurface Surface { get; } = new();
    internal event Action? Moved;
    internal event Action? FinishEditing;
    internal event Action<bool>? GuideModeChanged;
    internal event Action<Point,bool>? StudyPointPicked;
    internal bool GuideMode { get; private set; }
    internal bool StudyEditing=>Surface.StudyEditing;
    private readonly Grid root=new();
    private readonly TacticalMap3DSurface tactical=new(){Visibility=Visibility.Collapsed};
    private bool tactical3D;
    internal event Action<bool>? TacticalModeChanged;
    internal event Action<TacticalCamera>? CameraChanged;
    internal event Action<bool>? CameraInteractionChanged;
    internal bool Tactical3D
    {
        get=>tactical3D;
        set{if(!value)SetTacticalInteraction(false);tactical3D=value;Surface.Visibility=value?Visibility.Collapsed:Visibility.Visible;tactical.Visibility=value?Visibility.Visible:Visibility.Collapsed;TacticalModeChanged?.Invoke(value);}
    }
    internal void UpdateTactical(WarThunderSnapshot? snapshot,AirRadarContact[] contacts,double yaw,double pitch,TerrainContours? terrain=null,bool flipY=false,double zoom=1,double roll=0,bool followPlayer=true)
    {tactical.ShowMapImage=Surface.ShowMapImage;tactical.BackgroundAlpha=Surface.BackgroundAlpha;tactical.Update(snapshot,Surface.MapImage,contacts,yaw,pitch,terrain,flipY,zoom,roll,followPlayer);}
    internal void SetReturnRoute(ReturnFrame frame){Surface.ReturnRoute=frame;tactical.ReturnRoute=frame;tactical.InvalidateVisual();}
    internal void SetRwrBearings(RwrBearing[] bearings){Surface.RwrBearings=bearings;tactical.RwrBearings=bearings;}
    internal void ConfigureRadarView(AirRadarCoverage? coverage,bool fit,bool distances,bool motion)
    {Surface.RadarCoverage=coverage;Surface.ShowDistanceVectors=distances;Surface.ShowMotionVectors=motion;tactical.ConfigureRadarView(coverage,fit,distances,motion);}
    internal void SetTacticalInteraction(bool enabled)
    {
        enabled&=Tactical3D; if(!enabled && tactical.IsMouseCaptured)tactical.ReleaseMouseCapture();
        tactical.Interactive=enabled;IsHitTestVisible=enabled || Surface.Editing || Surface.StudyEditing || GuideMode;
        NativeInput(IsHitTestVisible,GuideMode);
        CameraInteractionChanged?.Invoke(enabled);
    }
    private DockPanel? guidePanel;
    private WebView2CompositionControl? guideBrowser;
    private readonly TextBlock guideStatus=new() { TextWrapping=TextWrapping.Wrap,FontSize=10,Margin=new Thickness(8),Foreground=Brushes.White };
    private Task? guideInitialization;
    private string guideUrl="";
    internal MinimapWindow()
    {
        Title="HoverHub · 独立 Minimap"; WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true; Background=Brushes.Transparent; Topmost=true; ShowActivated=false; ShowInTaskbar=false; Focusable=false;
        Width=Height=300;tactical.Interactive=false;tactical.CameraChanged+=camera=>CameraChanged?.Invoke(camera);root.Children.Add(Surface);root.Children.Add(tactical);Content=root; IsHitTestVisible=false;
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)SetTacticalInteraction(false);};
        SourceInitialized += (_,_) => { nint hwnd=new WindowInteropHelper(this).Handle; Native.SetWindowLongPtrW(hwnd,-20,(nint)(Native.GetWindowLongPtrW(hwnd,-20).ToInt64() | Native.NoActivate | Native.ToolWindow | 0x20)); };
        MouseLeftButtonDown += (_,e) =>
        {
            if(Surface.StudyEditing) { e.Handled=true; if(Surface.MapPoint(e.GetPosition(Surface)) is Point point) StudyPointPicked?.Invoke(point,false); return; }
            if (!Surface.Editing) return; e.Handled=true; DragMove(); Moved?.Invoke();
        };
        MouseRightButtonDown += (_,e) =>
        {
            if(Surface.StudyEditing) { e.Handled=true; if(Surface.MapPoint(e.GetPosition(Surface)) is Point point) StudyPointPicked?.Invoke(point,true); return; }
            if (!Surface.Editing) return; e.Handled=true; FinishEditing?.Invoke();
        };
        Closed+=(_,_)=>guideBrowser?.Dispose();
    }
    internal void Edit(bool editing)
    {
        Surface.Editing=editing; IsHitTestVisible=editing;
        nint hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd!=0) { long style=Native.GetWindowLongPtrW(hwnd,-20).ToInt64(); Native.SetWindowLongPtrW(hwnd,-20,(nint)(editing ? style & ~0x20L : style | 0x20L)); }
        Surface.InvalidateVisual();
    }
    internal void EditStudy(bool editing)
    {
        if(editing)Tactical3D=false;
        if(GuideMode) CloseGuide();
        Surface.Editing=false; Surface.StudyEditing=editing; IsHitTestVisible=editing; Cursor=editing ? Cursors.Cross : null;
        NativeInput(editing,false); Surface.InvalidateVisual();
    }
    private void NativeInput(bool interactive,bool activate)
    {
        nint hwnd=new WindowInteropHelper(this).Handle; if(hwnd==0) return;
        long style=Native.GetWindowLongPtrW(hwnd,-20).ToInt64();
        style=interactive ? style & ~0x20L : style | 0x20L;
        style=activate ? style & ~Native.NoActivate : style | Native.NoActivate;
        Native.SetWindowLongPtrW(hwnd,-20,(nint)style);
    }
    internal async Task OpenGuideAsync(MapGuide guide,bool navigate=true)
    {
        if(!MapGuideCatalog.SourceUrl(guide.Url)) return;
        Tactical3D=false;Surface.Editing=Surface.StudyEditing=false; Cursor=null; guideUrl=guide.Url;
        EnsureGuidePanel(); GuideMode=true; IsHitTestVisible=true; Surface.Visibility=Visibility.Collapsed; guidePanel!.Visibility=Visibility.Visible;
        guideStatus.Text="来源："+guide.Url+"\n网页在Minimap内显示；请手动核对地图和当前地图版本。";
        GuideModeChanged?.Invoke(true); NativeInput(true,true); Focusable=true;
        if(!IsVisible) Show(); if(navigate) Activate();
        if(!navigate) return;
        try
        {
            guideInitialization??=InitializeGuideBrowser(); await guideInitialization;
            if(GuideMode && guideUrl==guide.Url) guideBrowser!.CoreWebView2.Navigate(guide.Url);
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException or NotSupportedException or IOException)
        { guideStatus.Text="内嵌网页运行时不可用，可点击“来源网站”打开原教学页面。"; }
    }
    private void EnsureGuidePanel()
    {
        if(guidePanel!=null) return;
        guidePanel=new DockPanel { Background=new SolidColorBrush(Color.FromRgb(19,23,30)),Visibility=Visibility.Collapsed };
        var toolbar=new WrapPanel(); var back=new Button { Content="返回实时小地图",Padding=new Thickness(8,5,8,5),Margin=new Thickness(4) };
        back.Click+=(_,_)=>CloseGuide(); toolbar.Children.Add(back);
        var source=new Button { Content="来源网站",Padding=new Thickness(8,5,8,5),Margin=new Thickness(4) };
        source.Click+=(_,_)=>
        {
            if(!MapGuideCatalog.SourceUrl(guideUrl)) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(guideUrl) { UseShellExecute=true }); }
            catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException) { guideStatus.Text="系统浏览器暂不可用；教学来源："+guideUrl; }
        };
        toolbar.Children.Add(source); DockPanel.SetDock(toolbar,Dock.Top); guidePanel.Children.Add(toolbar);
        DockPanel.SetDock(guideStatus,Dock.Bottom); guidePanel.Children.Add(guideStatus);
        guideBrowser=new WebView2CompositionControl { AllowExternalDrop=false,DefaultBackgroundColor=System.Drawing.Color.FromArgb(19,23,30) };
        guidePanel.Children.Add(guideBrowser); root.Children.Add(guidePanel);
    }
    private async Task InitializeGuideBrowser()
    {
        var environment=await CoreWebView2Environment.CreateAsync(userDataFolder:Path.Combine(FileLog.DirectoryPath,"MapGuideWebView"));
        await guideBrowser!.EnsureCoreWebView2Async(environment); var core=guideBrowser.CoreWebView2;
        core.Settings.AreHostObjectsAllowed=false; core.Settings.IsWebMessageEnabled=false; core.Settings.AreDefaultScriptDialogsEnabled=false; core.Settings.IsStatusBarEnabled=false; core.IsMuted=true;
        core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        core.DownloadStarting+=(_,e)=>e.Cancel=true;
        core.NewWindowRequested+=(_,e)=> { e.Handled=true; if(MapGuideCatalog.SourceUrl(e.Uri)) core.Navigate(e.Uri); };
        core.NavigationStarting+=(_,e)=> { if(e.Uri!="about:blank" && !MapGuideCatalog.SourceUrl(e.Uri)) { e.Cancel=true; guideStatus.Text="已保留教学来源；其他网站请通过来源按钮访问。"; } };
        core.NavigationCompleted+=(_,e)=> { if(GuideMode) guideStatus.Text=e.IsSuccess ? "来源："+core.Source+"\n社区教学，仅供学习；请核对地图版本和载具条件。" : "教学页面未能加载，可点击来源网站重试。"; };
    }
    internal void CloseGuide()
    {
        if(!GuideMode) return;
        Hide(); GuideMode=false; guidePanel!.Visibility=Visibility.Collapsed; Surface.Visibility=Visibility.Visible;
        guideBrowser?.CoreWebView2?.Navigate("about:blank"); Keyboard.ClearFocus(); Focusable=false; IsHitTestVisible=false; NativeInput(false,false);
        GuideModeChanged?.Invoke(false);
    }
}
