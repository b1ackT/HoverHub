using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using HoverHub.Core;
namespace HoverHub.App;

public partial class MainWindow
{
    private readonly ComboBox runwayPicker=new(){Margin=new Thickness(0,6,0,6),DisplayMemberPath="Label"};
    private readonly CheckBox runwayAuto=new(){Content="自动检测最近机场（选中后锁定，可手动改选）",Margin=new Thickness(0,6,0,6)};
    private FlightGuideRoute? guideRoute;
    private bool guideRouteFinal;
    private readonly CheckBox runwayAutoDirection=new(){Content="自动选择较近入口，飞过远端后允许换向",Margin=new Thickness(0,6,0,6)};
    private readonly RunwayEntrySelector runwayEntrySelector=new();
    private readonly ApproachRangeGate landingRange=new();
    private int guideProgress;
    private readonly TextBlock runwayNumbers=new(){Text="请连接 8111 并手选跑道",TextWrapping=TextWrapping.Wrap};
    private readonly CheckBox runwayShow=new(){Content="开启本机相对降落引导（透明 HUD）",Margin=new Thickness(0,6,0,6)};
    private readonly CheckBox runwayFullscreen=new(){Content="降落引导铺满当前屏幕（鼠标穿透）",Margin=new Thickness(0,6,0,6)};
    private readonly CheckBox runwayFrames=new(){Content="显示战机方向引导框（示意角度，非镜头三维投影）",IsChecked=true,Margin=new Thickness(0,6,0,6)};
    private readonly DispatcherTimer runwayExpiry=new(){Interval=TimeSpan.FromMilliseconds(250)};
    private readonly Dictionary<string,double> runwayElevations=[];
    private string runwayMap="",runwayList="";
    private bool runwayReverse;
    private RunwaySegment? selectedRunway;
    private MapAirfield? selectedAirfield;
    private LandingPath? landingPath;
    private (double X,double Y)? lockedAirport;
    private LandingGuidance? landingGuidance;
    private bool syncingRunwayPicker;
    private ApproachReading? runwayReading;
    private ApproachWindow? approachWindow;
    private DateTimeOffset runwayLastFrame;
    private sealed record RunwayChoice(RunwaySegment? Segment,MapAirfield? Airport,string Label);
    private void InitializeRunwayApproach()
    {
        var panel=new StackPanel();panel.Children.Add(new TextBlock{Text="自动锁定最近可见机场（未判定阵营），根据入场角生成接入转弯与对正路线；蓝色大框沿路线引导，不框住机场。可手动改选、反向。未校准标高时只作方向引导，不提供精确镜头投影。",TextWrapping=TextWrapping.Wrap,FontSize=11});
        runwayAuto.IsChecked=preferences.AutoNearestAirport;panel.Children.Add(runwayAuto);runwayAuto.Click+=(_,_)=>{preferences.AutoNearestAirport=runwayAuto.IsChecked==true;preferences.Save();if(preferences.AutoNearestAirport){selectedRunway=null;selectedAirfield=null;runwayList="";}UpdateRunwayApproach(warThunderSnapshot);};
        var nearest=new Button{Content="重新检测最近机场 / 重算接入路线",Margin=new Thickness(0,0,0,6)};nearest.Click+=(_,_)=>{selectedRunway=null;selectedAirfield=null;runwayList="";runwayAuto.IsChecked=true;preferences.AutoNearestAirport=true;preferences.Save();UpdateRunwayApproach(warThunderSnapshot);};panel.Children.Add(nearest);
        panel.Children.Add(runwayPicker);
        runwayAutoDirection.IsChecked=preferences.AutoRunwayDirection;panel.Children.Add(runwayAutoDirection);runwayAutoDirection.Click+=(_,_)=>{preferences.AutoRunwayDirection=runwayAutoDirection.IsChecked==true;preferences.Save();UpdateRunwayApproach(warThunderSnapshot);};
        preferences.LandingGuideDistanceKm=double.IsFinite(preferences.LandingGuideDistanceKm)?Math.Clamp(preferences.LandingGuideDistanceKm,2,30):10;
        var rangeLabel=new TextBlock{Text=$"降落框启用距离：{preferences.LandingGuideDistanceKm:0} km（远处只显示返航箭头）",TextWrapping=TextWrapping.Wrap};panel.Children.Add(rangeLabel);
        var range=new Slider{Minimum=2,Maximum=30,Value=preferences.LandingGuideDistanceKm,TickFrequency=1,IsSnapToTickEnabled=true};range.ValueChanged+=(_,_)=>{preferences.LandingGuideDistanceKm=range.Value;rangeLabel.Text=$"降落框启用距离：{range.Value:0} km（远处只显示返航箭头）";preferences.Save();UpdateRunwayApproach(warThunderSnapshot);};panel.Children.Add(range);
        runwayPicker.SelectionChanged+=(_,_)=>{if(syncingRunwayPicker)return;var choice=runwayPicker.SelectedItem as RunwayChoice;selectedRunway=choice?.Segment;selectedAirfield=choice?.Airport;if(choice!=null){runwayAuto.IsChecked=false;preferences.AutoNearestAirport=false;preferences.Save();}runwayReverse=false;LockLandingPath();approachWindow?.SetFrame(null,"");UpdateRunwayApproach(warThunderSnapshot);};
        var reverse=new Button{Content="反向 · 切换入口",Margin=new Thickness(0,0,0,6)};
        reverse.Click+=(_,_)=>{runwayAutoDirection.IsChecked=false;preferences.AutoRunwayDirection=false;preferences.Save();runwayReverse=!runwayReverse;LockLandingPath();approachWindow?.SetFrame(null,"");UpdateRunwayApproach(warThunderSnapshot);};panel.Children.Add(reverse);
        var calibrate=new Button{Content="记跑道高度（先在跑道停稳）",Margin=new Thickness(0,0,0,6)};
        calibrate.Click+=(_,_)=>CalibrateRunway();panel.Children.Add(calibrate);
        panel.Children.Add(runwayShow);panel.Children.Add(runwayNumbers);
        panel.Children.Add(runwayFullscreen);panel.Children.Add(runwayFrames);
        runwayFullscreen.Click+=(_,_)=>UpdateRunwayApproach(warThunderSnapshot);runwayFrames.Click+=(_,_)=>UpdateRunwayApproach(warThunderSnapshot);
        var backdrop=new CheckBox{Content="显示地图底图（关闭时仅保留透明标记层）",IsChecked=preferences.WarThunderMapBackdrop,Margin=new Thickness(0,6,0,6)};
        backdrop.Click+=(_,_)=>{preferences.WarThunderMapBackdrop=backdrop.IsChecked==true;preferences.Save();ApplyMinimapVisuals();UpdateTacticalMaps();};panel.Children.Add(backdrop);
        runwayShow.Checked+=(_,_)=>{guideRoute=null;guideProgress=0;runwayExpiry.Start();UpdateRunwayApproach(warThunderSnapshot);};
        runwayShow.Unchecked+=(_,_)=>SuspendRunwayApproach();
        runwayExpiry.Tick+=(_,_)=>{if((runwayReading!=null || landingGuidance!=null) && DateTimeOffset.UtcNow-runwayLastFrame>TimeSpan.FromMilliseconds(1200))ClearRunwayFrame("数据过期／断线，已清除引导");};
        WarThunderPanel.Children.Add(new Expander{Header="动态降落引导 · 目标锁定／本机相对方位",Content=panel,Margin=new Thickness(0,0,0,14)});
        router.Register("radar.approach.show","开关已有降落引导，不控制飞机",(r,ct)=>OnUi(r,()=>{if(r.String("value") is not("on" or "off"))return CommandResult.Fail(r,"invalid_arguments","value 为 on/off");runwayShow.IsChecked=r.String("value")=="on";return CommandResult.Ok(r,"降落引导开关已更新");},ct));
        router.Register("radar.approach.status","读取手选跑道、标高校准与虚拟进近状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"跑道进近状态",new
        {enabled=runwayShow.IsChecked==true,selected=selectedRunway,airport=selectedAirfield,path=landingPath,guidance=landingGuidance,reverse=runwayReverse,calibrated=selectedRunway!=null && runwayElevations.ContainsKey(selectedRunway.Key),reading=runwayReading,status=runwayNumbers.Text,runways=warThunderSnapshot?.Runways.Length??0}),ct));
        Closed+=(_,_)=>{runwayExpiry.Stop();approachWindow?.Close();};
    }
    private bool RunwayFresh(WarThunderSnapshot? snapshot)=>warThunderEnabled && snapshot!=null && snapshot.MapValid && snapshot.RunwayBounds!=null
        && snapshot.Player!=null && snapshot.Endpoints.Any(x=>x.Name=="map_obj.json" && x.State=="available")
        && snapshot.Time<=DateTimeOffset.UtcNow.AddSeconds(1) && DateTimeOffset.UtcNow-snapshot.Time<TimeSpan.FromMilliseconds(1200);
    private void ClearRunwayFrame(string status)
    {runwayReading=null;landingGuidance=null;runwayNumbers.Text=status;approachWindow?.SetFrame(null,status);}
    private void SuspendRunwayApproach()
    {runwayExpiry.Stop();ClearRunwayFrame("进近显示已关闭");approachWindow?.Hide();}
    private void UpdateRunwayApproach(WarThunderSnapshot? snapshot)
    {
        if(Volatile.Read(ref combatDead)){SuspendRunwayApproach();return;}
        if(snapshot?.MapValid==true && snapshot.MapKey!=runwayMap)
        {
            runwayMap=snapshot.MapKey;landingRange.Reset();runwayElevations.Clear();selectedRunway=null;selectedAirfield=null;landingPath=null;lockedAirport=null;guideRoute=null;guideProgress=0;runwayReverse=false;
            runwayList="";syncingRunwayPicker=true;runwayPicker.ItemsSource=null;syncingRunwayPicker=false;
        }
        if(voiceInteraction.Current.Assistance==AssistanceState.Normal && RunwayFresh(snapshot) && selectedRunway==null && selectedAirfield==null && runwayAuto.IsChecked==true && FlightRouteGuide.Nearest(snapshot!) is{} nearest)
        {selectedRunway=nearest.Runway;selectedAirfield=nearest.Airport;runwayReverse=nearest.Reverse;LockLandingPath();}
        string list=string.Join('|',(snapshot?.Runways.Select(x=>x.Key)??[]).Concat(snapshot?.Airfields.Select(x=>x.Key)??[]));
        if(list!=runwayList)
        {
            runwayList=list;
            var choices=(snapshot?.Runways??[]).Select((r,i)=>new RunwayChoice(r,null,$"跑道 {i+1} · ({r.Sx:0.###}, {r.Sy:0.###}) → ({r.Ex:0.###}, {r.Ey:0.###})"))
                .Concat((snapshot?.Airfields??[]).Select((a,i)=>new RunwayChoice(null,a,$"机场方向 {i+1} · 无跑道端点"))).ToList();
            if(selectedRunway!=null && choices.All(x=>x.Segment!=selectedRunway))choices.Add(new(selectedRunway,null,"已锁定跑道（本帧未返回）"));
            if(selectedAirfield!=null && choices.All(x=>x.Airport!=selectedAirfield))choices.Add(new(null,selectedAirfield,"已锁定机场（本帧未返回）"));
            syncingRunwayPicker=true;runwayPicker.ItemsSource=choices;
            runwayPicker.SelectedItem=choices.FirstOrDefault(x=>selectedRunway!=null && x.Segment==selectedRunway || selectedAirfield!=null && x.Airport==selectedAirfield);syncingRunwayPicker=false;
            // Selection is locked; discovery updates never replace an active target.
        }
        if(!RunwayFresh(snapshot)){ClearRunwayFrame("8111 位置／地图无效，已清除引导");return;}
        var returnState=Volatile.Read(ref returnFrame);
        bool returning=voiceInteraction.Current.Assistance is AssistanceState.RTB or AssistanceState.Landing;
        if(returning)
        {
            if(!returnState.Available||returnState.Target==null){ClearRunwayFrame(returnState.Reason);approachWindow?.Hide();return;}
            if(returnState.Stage!=ReturnStage.APPROACHING){ClearRunwayFrame(returnState.Reason);approachWindow?.Hide();return;}
            if(selectedRunway!=returnState.Target.Runway||selectedAirfield!=returnState.Target.Point||runwayReverse!=returnState.Reverse)
            {selectedRunway=returnState.Target.Runway;selectedAirfield=returnState.Target.Point;runwayReverse=returnState.Reverse;LockLandingPath();}
        }
        if(preferences.Module=="warthunder")runwayExpiry.Start();
        if(selectedRunway==null && selectedAirfield==null){ClearRunwayFrame("请手选并锁定机场／跑道；无目标坐标时不生成引导");return;}
        if(selectedRunway!=null&&!returning)
        {
            bool direction=runwayEntrySelector.Update(snapshot!,selectedRunway,runwayReverse,runwayAutoDirection.IsChecked==true,System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency,landingPath?.Elevation);
            if(direction!=runwayReverse){runwayReverse=direction;LockLandingPath();approachWindow?.SetFrame(null,"");PublishFeedback("warthunder:runway-entry","跑道入口已自动换向","按当前位置重新接入另一端；不会自动操纵飞机。");}
        }
        var guidance=AircraftLandingGuidance.Read(snapshot!,landingPath,lockedAirport);landingGuidance=guidance;
        bool near=guidance!=null && (returning||landingRange.Update(guidance.Runway.Distance,preferences.LandingGuideDistanceKm*1000));
        if(guidance!=null && !near)guidance=guidance with{Aim=guidance.Runway,PathCues=[],Phase=$"返航方向 · {preferences.LandingGuideDistanceKm:0} km 内启用降落路线框"};
        if(guidance!=null && near && landingPath!=null)
        {
            bool final=guidance.Reading is{Distance:>0 and <6500,Lateral:>-350 and <350} && guidance.HeadingError is >-35 and <35;
            if(guideRoute==null || final && !guideRouteFinal || guideRouteFinal && Math.Abs(guidance.Reading?.Lateral??0)>1500)
            {var p=snapshot!.RunwayBounds!.Meters(snapshot.Player!.X,snapshot.Player.Y);guideRoute=FlightRouteGuide.Landing(landingPath,p.X,p.Y,RunwayApproach.Altitude(snapshot),guidance.Heading);guideProgress=0;guideRouteFinal=final;approachWindow?.SetFrame(null,"");}
            guidance=FlightRouteGuide.Follow(guidance,guideRoute,snapshot!,ref guideProgress);landingGuidance=guidance;
        }
        landingGuidance=guidance;
        var reading=guidance?.Reading;
        // Numeric runway deviations remain available if the heading vector is missing.
        if(guidance==null && selectedRunway!=null)reading=RunwayApproach.Read(selectedRunway,snapshot!.RunwayBounds!,snapshot.Player!.X,snapshot.Player.Y,runwayReverse,RunwayApproach.Altitude(snapshot),landingPath?.Elevation);
        if(guidance==null){runwayReading=reading;runwayLastFrame=snapshot!.Time;runwayNumbers.Text=reading==null?"航向不可用，暂停方向引导":$"航向不可用 · 距入口 {reading.Distance:0} m · 横偏 {reading.Lateral:+0;-0;0} m";approachWindow?.SetFrame(null,runwayNumbers.Text);return;}
        runwayReading=reading;runwayLastFrame=snapshot!.Time;
        if(preferences.Module=="warthunder")runwayExpiry.Start();
        string distance=$"距{(landingPath==null?"机场":"入口")} {guidance.Runway.Distance:0} m · {(guidance.Runway.Behind?"后方":"前方")}";
        string lateral=reading==null?"无端点 · 仅方向":$"横偏 {reading.Lateral:+0;-0;0} m（+右/-左）";
        string vertical=reading?.HeightError is double error?$"下滑 {(error>=0?"高":"低")} {Math.Abs(error):0} m":"无标高／有效高度 · 仅方向";
        string heading=guidance.HeadingError is double e?$"航向修正 {e:+0;-0;0}°":"跑道航向未知";
        string text=$"{guidance.Phase}\n{distance}\n{lateral} · {heading}\n{vertical}";
        runwayNumbers.Text=text;
        if((runwayShow.IsChecked==true||returning&&returnState.Stage==ReturnStage.APPROACHING) && preferences.Module=="warthunder")
        {
            approachWindow??=new ApproachWindow();approachWindow.Opacity=1;approachWindow.SetFrame(guidance,text,HudMotion,runwayFrames.IsChecked==true && near,AircraftAttitudeEstimator.Pose(snapshot));
            if(!approachWindow.IsVisible)approachWindow.Show();
            approachWindow.SetFullscreen(runwayFullscreen.IsChecked==true,CopilotGameForeground()?Native.GetForegroundWindow():handle);
            if(runwayFullscreen.IsChecked!=true)ApplyOverlayPosition(approachWindow,"landing");
            runwayExpiry.Start();
        }
    }
    private void LockLandingPath()
    {
        guideRoute=null;guideProgress=0;
        landingPath=null;lockedAirport=null;var bounds=warThunderSnapshot?.RunwayBounds;if(bounds==null)return;
        if(selectedRunway!=null)landingPath=AircraftLandingGuidance.Path(selectedRunway,bounds,runwayReverse,runwayElevations.TryGetValue(selectedRunway.Key,out var h)?h:null);
        if(selectedAirfield!=null)lockedAirport=bounds.Meters(selectedAirfield.X,selectedAirfield.Y);
    }
    private void CalibrateRunway()
    {
        var s=warThunderSnapshot;
        if(!RunwayFresh(s) || selectedRunway==null || s!.StateValues==null || RunwayApproach.Altitude(s) is not double height)
        {runwayNumbers.Text="校准失败：先选跑道，并取得有效 H, m 与自机位置。";return;}
        bool stopped=s.StateValues.TryGetValue("TAS, km/h",out var raw) && double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out var speed) && double.IsFinite(speed) && speed>=0 && speed<=5;
        var a=s.RunwayBounds!.Meters(selectedRunway.Sx,selectedRunway.Sy);var b=s.RunwayBounds.Meters(selectedRunway.Ex,selectedRunway.Ey);
        double length=Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Y-a.Y,2));
        var reading=RunwayApproach.Read(selectedRunway,s.RunwayBounds,s.Player!.X,s.Player.Y,false,null,null);
        if(!stopped || reading==null || Math.Abs(reading.Lateral)>100 || reading.Distance>100 || reading.Distance< -length-100)
        {runwayNumbers.Text="请在所选跑道停稳后再记高度（TAS ≤ 5 km/h，跑道轴附近）。";return;}
        runwayElevations[selectedRunway.Key]=height;LockLandingPath();UpdateRunwayApproach(s);
    }
}

internal sealed class ApproachWindow : Window
{
    private readonly ApproachSurface surface=new();
    private readonly LandingRoute3DView routeScene=new();
    internal ApproachWindow()
    {
        Title="HoverHub · 本机相对动态降落引导";Width=480;Height=340;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
        ShowActivated=false;ShowInTaskbar=false;Topmost=true;Focusable=false;IsHitTestVisible=false;var root=new Grid();root.Children.Add(routeScene);root.Children.Add(surface);Content=root;
        Left=SystemParameters.WorkArea.Right-Width-24;Top=SystemParameters.WorkArea.Bottom-Height-24;
        SourceInitialized+=(_,_)=>{nint h=new WindowInteropHelper(this).Handle;Native.SetWindowLongPtrW(h,-20,(nint)(Native.GetWindowLongPtrW(h,-20).ToInt64()|Native.NoActivate|Native.ToolWindow|0x20));
            HwndSource.FromHwnd(h).AddHook((nint hwnd,int msg,nint wp,nint lp,ref bool handled)=>{if(msg==0x21){handled=true;return 3;}return 0;});};
    }
    private bool fullscreen;
    private Rect savedBounds;
    internal void SetFullscreen(bool value,nint owner)
    {
        if(fullscreen==value&&!value)return;if(value){if(!fullscreen)savedBounds=new(Left,Top,Width,Height);var bounds=System.Windows.Forms.Screen.FromHandle(owner).Bounds;var dpi=VisualTreeHelper.GetDpi(this);Left=bounds.X/dpi.DpiScaleX;Top=bounds.Y/dpi.DpiScaleY;Width=bounds.Width/dpi.DpiScaleX;Height=bounds.Height/dpi.DpiScaleY;}
        else{Left=savedBounds.Left;Top=savedBounds.Top;Width=savedBounds.Width;Height=savedBounds.Height;}fullscreen=value;
    }
    internal void SetFrame(LandingGuidance? frame,string status,bool animate=false,bool frames=true,AircraftAttitudeFrame? attitude=null)
    {routeScene.Update(frame,attitude,frames,animate);surface.SetFrame(frame,status,animate,frames);}
}
internal sealed class ApproachSurface : FrameworkElement
{
    private LandingGuidance? guidance;
    private string status="";
    internal void SetFrame(LandingGuidance? frame,string text,bool animate,bool frames)
    {guidance=frame;status=text;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;if(w<=0 || h<=0)return;
        void Text(string value,double y,double size)
        {var text=new FormattedText(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI Variable, Microsoft YaHei UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),Math.Max(14,size)*GlobalTypography.Scale,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=Math.Max(1,w-24)};
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(170,15,19,25)),null,new Rect(8,y-3,Math.Min(w-16,text.Width+12),text.Height+6),4,4);
            var geometry=text.BuildGeometry(new Point(12,y));dc.DrawGeometry(Brushes.Black,new Pen(Brushes.Black,2.5),geometry);dc.DrawGeometry(Brushes.White,null,geometry);}
        Text("3D 路线视图 · 自机参考虚拟相机",10,12);
        if(guidance!=null)
        {
            double bearing=guidance.Aim.Bearing;
            string direction=guidance.Aim.Behind?(bearing<0?"左后方":"右后方"):Math.Abs(bearing)<8?"前方":bearing<0?"左转方向":"右转方向";
            Text($"绿色3D箭头：路线在{direction} {Math.Abs(bearing):0}°",10+24*GlobalTypography.Scale,12);
        }
        Text(status,Math.Max(70*GlobalTypography.Scale,h-106*GlobalTypography.Scale),12);
    }
}
