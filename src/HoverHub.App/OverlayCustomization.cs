using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HoverHub.Core;
namespace HoverHub.App;

public sealed record OverlayPosition(double X=.5,double Y=.1,string Monitor="");
internal static class GlobalTypography
{
    internal static double Scale {get;private set;}=1;
    private static bool initialized,writing;
    private static readonly DependencyProperty Original=DependencyProperty.RegisterAttached("OriginalFont",typeof(double),typeof(GlobalTypography),new PropertyMetadata(double.NaN));
    private static readonly DependencyProperty Watching=DependencyProperty.RegisterAttached("WatchingFont",typeof(bool),typeof(GlobalTypography),new PropertyMetadata(false));
    private static DependencyProperty? Font(DependencyObject e)=>e is TextBlock?TextBlock.FontSizeProperty:e is Control?Control.FontSizeProperty:null;
    internal static void Initialize(double scale)
    {
        Scale=Math.Clamp(double.IsFinite(scale)?scale:1,.75,1.75);
        if(initialized)return;initialized=true;
        EventManager.RegisterClassHandler(typeof(FrameworkElement),FrameworkElement.LoadedEvent,new RoutedEventHandler((s,_)=>Watch((FrameworkElement)s)),true);
    }
    private static void Watch(FrameworkElement e)
    {
        if(Font(e) is not{} p||Equals(e.GetValue(Watching),true))return;
        e.SetValue(Watching,true);var descriptor=DependencyPropertyDescriptor.FromProperty(p,e.GetType());
        EventHandler changed=(_,_)=>Capture(e,p);
        descriptor.AddValueChanged(e,changed);e.Unloaded+=(_,_)=>{descriptor.RemoveValueChanged(e,changed);e.SetValue(Watching,false);};
        double original=(double)e.GetValue(Original);if(double.IsNaN(original))Capture(e,p);else Write(e,p,original);
    }
    private static void Capture(FrameworkElement e,DependencyProperty p)
    {
        if(writing||DependencyPropertyHelper.GetValueSource(e,p).BaseValueSource==BaseValueSource.Inherited)return;
        double value=(double)e.GetValue(p);e.SetValue(Original,value);Write(e,p,value);
    }
    private static void Write(FrameworkElement e,DependencyProperty p,double value){writing=true;try{e.SetCurrentValue(p,value*Scale);}finally{writing=false;}}
    internal static void Apply(double value)
    {
        Scale=Math.Clamp(value,.75,1.75);
        foreach(Window w in Application.Current.Windows)Visit(w);
    }
    internal static void ApplyTo(DependencyObject root)=>Visit(root);
    private static void Visit(DependencyObject e)
    {
        if(e is FrameworkElement f){Watch(f);if(Font(e) is{} p&&e.GetValue(Original) is double size&&!double.IsNaN(size))Write(f,p,size);f.InvalidateVisual();}
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(e);i++)Visit(VisualTreeHelper.GetChild(e,i));
    }
}
public partial class MainWindow
{
    private static bool OverlayNumber(CommandRequest r,string key,out double value){value=0;return r.Arguments.TryGetProperty(key,out var raw)&&double.TryParse(raw.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);}
    private string? overlayEditing;
    private readonly HashSet<Window> overlayDragAttached=[];
    private Window? OverlayWindow(string id)=>id switch{"hud"=>this,"map"=>minimapWindow,"ghost"=>radarWindow,"landing"=>approachWindow,"attitude"=>attitudeWindow,_=>null};
    private Rect OverlayArea(Window window,OverlayPosition? position=null)
    {
        var screen=System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==position?.Monitor)??System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle);
        var a=screen.WorkingArea;var dpi=VisualTreeHelper.GetDpi(window);return new(a.X/dpi.DpiScaleX,a.Y/dpi.DpiScaleY,a.Width/dpi.DpiScaleX,a.Height/dpi.DpiScaleY);
    }
    private Point OverlayPoint(Window w,string id,double width,double height)
    {
        var p=preferences.OverlayPositions.GetValueOrDefault(id);var a=OverlayArea(w,p);
        if(p==null)return new(Math.Clamp(w.Left,a.Left,Math.Max(a.Left,a.Right-width)),Math.Clamp(w.Top,a.Top,Math.Max(a.Top,a.Bottom-height)));
        var point=OverlayAnchor.Resolve(a.Left,a.Top,a.Width,a.Height,width,height,p.X,p.Y);return new(point.X,point.Y);
    }
    private void ApplyOverlayPosition(Window? w,string id)
    {
        if(w==null||overlayEditing==id||FileLog.TestDirectoryOverride!=null)return;
        if(!preferences.OverlayPositions.ContainsKey(id))return;
        var p=OverlayPoint(w,id,w.Width,w.Height);w.Left=p.X;w.Top=p.Y;
    }
    private void SaveOverlayPosition(Window w,string id)
    {
        var a=OverlayArea(w);var screen=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(w).Handle);
        double width=id=="hud"?hudRestSize.Width:w.Width,height=id=="hud"?hudRestSize.Height:w.Height;
        preferences.OverlayPositions[id]=new(Math.Clamp((w.Left-a.Left)/Math.Max(1,a.Width-width),0,1),Math.Clamp((w.Top-a.Top)/Math.Max(1,a.Height-height),0,1),screen.DeviceName);preferences.Save();
        if(id=="hud"){hudAnchorBounds=hudLogicalBounds=new Rect(w.Left,w.Top,hudRestSize.Width,hudRestSize.Height);preferences.Left=w.Left;preferences.Top=w.Top;preferences.Save();}
    }
    private void PositionOverlay(string id,double x,double y)
    {
        var w=OverlayWindow(id)??this;var screen=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(w).Handle);
        preferences.OverlayPositions[id]=new(x/100,y/100,screen.DeviceName);preferences.Save();
        if(id=="hud"){var point=OverlayPoint(this,id,hudRestSize.Width,hudRestSize.Height);hudAnchorBounds=hudLogicalBounds=new Rect(point.X,point.Y,hudRestSize.Width,hudRestSize.Height);RefreshUnifiedHud(false,true);}else ApplyOverlayPosition(OverlayWindow(id),id);
    }
    private void EditOverlay(string id,bool editing)
    {
        var w=OverlayWindow(id);if(w==null)return;
        if(id=="hud"){overlayEditing=editing?id:null;if(editing)BeginLayoutEdit();else{SaveOverlayPosition(w,id);FinishLayoutEdit(true);}return;}
        if(!editing){SaveOverlayPosition(w,id);overlayEditing=null;}else overlayEditing=id;
        var h=new WindowInteropHelper(w).Handle;long style=Native.GetWindowLongPtrW(h,-20).ToInt64();Native.SetWindowLongPtrW(h,-20,(nint)(editing?style&~0x20L:style|0x20L));w.IsHitTestVisible=editing;w.Cursor=editing?Cursors.SizeAll:null;
        if(overlayDragAttached.Add(w))w.PreviewMouseLeftButtonDown+=(_,e)=>{if(overlayEditing!=id)return;e.Handled=true;w.DragMove();SaveOverlayPosition(w,id);};
    }
    private void InitializeOverlayCustomization()
    {
        preferences.OverlayPositions??=[];GlobalTypography.Initialize(preferences.GlobalFontScale);
        Loaded+=(_,_)=>{GlobalTypography.Apply(GlobalTypography.Scale);if(FileLog.TestDirectoryOverride==null&&!preferences.OverlayPositions.ContainsKey("hud"))SaveOverlayPosition(this,"hud");};
        EventHandler changed=(_,_)=>Dispatcher.BeginInvoke(()=>{if(closing)return;ResizeAppearance(false);RefreshUnifiedHud(false,true);ApplyMinimapVisuals();ApplyRadarVisuals();ApplyOverlayPosition(approachWindow,"landing");ApplyOverlayPosition(attitudeWindow,"attitude");});
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=changed;Closed+=(_,_)=>Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=changed;
        var body=new StackPanel();var label=new TextBlock();var font=new Slider{Minimum=75,Maximum=175,Value=GlobalTypography.Scale*100,TickFrequency=5,IsSnapToTickEnabled=true};
        var autoPerformance=new CheckBox{Content="软件渲染时自动降低动效和刷新开销",IsChecked=preferences.AutoPerformance};autoPerformance.Click+=(_,_)=>{preferences.AutoPerformance=autoPerformance.IsChecked==true;preferences.Save();CompleteHudContentMotion();hudMorph?.Finish();};body.Children.Add(autoPerformance);
        void Label()=>label.Text=$"全局字号 {font.Value:0}%";Label();font.ValueChanged+=(_,_)=>{preferences.GlobalFontScale=font.Value/100;GlobalTypography.Apply(preferences.GlobalFontScale);preferences.Save();measuredHudKey=null;ResizeAppearance(false);UpdateTacticalMaps();approachWindow?.InvalidateVisual();};body.Children.Add(label);body.Children.Add(font);
        var adaptive=new CheckBox{Content="地图按任务状态自动取景（手动操作后暂停 12 秒）",IsChecked=preferences.AdaptiveMapCamera};adaptive.Click+=(_,_)=>{preferences.AdaptiveMapCamera=adaptive.IsChecked==true;preferences.Save();UpdateTacticalMaps();};body.Children.Add(adaptive);
        body.Children.Add(new TextBlock{Text="RTB：自机到选定机场；APPROACHING：进近路线；ENGAGING：自机周围 40 km；CLIMBING：全局。需要有效地图自机坐标。",TextWrapping=TextWrapping.Wrap});
        var radiusLabel=new TextBlock();var radius=new Slider{Minimum=5,Maximum=100,Value=Math.Clamp(preferences.CombatMapRadiusKm,5,100),TickFrequency=5,IsSnapToTickEnabled=true};void RadiusLabel()=>radiusLabel.Text=$"交战关注半径 {radius.Value:0} km";RadiusLabel();radius.ValueChanged+=(_,_)=>{preferences.CombatMapRadiusKm=radius.Value;preferences.Save();RadiusLabel();UpdateTacticalMaps();};body.Children.Add(radiusLabel);body.Children.Add(radius);
        var ids=new[]{new{Id="hud",Name="主胶囊"},new{Id="map",Name="地图"},new{Id="ghost",Name="Ghost"},new{Id="landing",Name="降落引导"},new{Id="attitude",Name="飞行姿态"}};
        var picker=new ComboBox{ItemsSource=ids,DisplayMemberPath="Name",SelectedValuePath="Id",SelectedIndex=0};body.Children.Add(picker);
        var x=new Slider{Minimum=0,Maximum=100,Value=50};var y=new Slider{Minimum=0,Maximum=100,Value=10};body.Children.Add(new TextBlock{Text="水平位置（左→右）"});body.Children.Add(x);body.Children.Add(new TextBlock{Text="垂直位置（上→下）"});body.Children.Add(y);
        picker.SelectionChanged+=(_,_)=>{if(overlayEditing is{} old)EditOverlay(old,false);var p=preferences.OverlayPositions.GetValueOrDefault(picker.SelectedValue?.ToString()??"hud")??new();x.Value=p.X*100;y.Value=p.Y*100;};
        var initial=preferences.OverlayPositions.GetValueOrDefault("hud")??new();x.Value=initial.X*100;y.Value=initial.Y*100;
        var apply=new Button{Content="保存相对屏幕位置"};apply.Click+=(_,_)=>PositionOverlay(picker.SelectedValue?.ToString()??"hud",x.Value,y.Value);body.Children.Add(apply);
        var drag=new Button{Content="拖动定位（先开启对应窗口）"};drag.Click+=(_,_)=>{string id=picker.SelectedValue?.ToString()??"hud";if(OverlayWindow(id)==null)return;bool editing=overlayEditing!=id;if(overlayEditing is{} old&&old!=id)EditOverlay(old,false);EditOverlay(id,editing);drag.Content=editing?"完成定位并保存":"拖动定位（先开启对应窗口）";};body.Children.Add(drag);
        SettingsPanel.Children.Add(new Expander{Header="全局字体 · 窗口位置 · 自动地图",Content=body,Margin=new Thickness(0,8,0,8)});
        router.Register("ui.font.scale","全局字号百分比 75–175",(r,ct)=>OnUi(r,()=>{if(!OverlayNumber(r,"value",out double n)||n is<75 or>175)return CommandResult.Fail(r,"invalid_font","value 为 75–175");font.Value=n;return CommandResult.Ok(r,"全局字号已保存");},ct));
        router.Register("ui.overlay.position","设置窗口相对屏幕位置百分比",(r,ct)=>OnUi(r,()=>{string id=r.String("window")??"hud";if(!ids.Any(i=>i.Id==id)||!OverlayNumber(r,"x",out double px)||!OverlayNumber(r,"y",out double py)||px is<0 or>100||py is<0 or>100)return CommandResult.Fail(r,"invalid_position","window=hud/map/ghost/landing/attitude，x/y=0–100");PositionOverlay(id,px,py);return CommandResult.Ok(r,"位置已保存");},ct));
        router.Register("ui.performance.status","当前硬件渲染与刷新预算",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"性能状态",new{renderTier=RenderCapability.Tier>>16,automatic=preferences.AutoPerformance,manualLow=preferences.LowPerformanceHud,effectiveLow=EffectiveLowPerformance,automaticLowUntil=automaticLowUntil,lastUiApplyMs=uiApplyMs,telemetryHz=EffectiveLowPerformance?4:10,mapHz=EffectiveLowPerformance?4:10,hiddenDiagnostics="not rendered",morphFrames=hudMorph?.GeometryFrames}),ct));
    }
}
