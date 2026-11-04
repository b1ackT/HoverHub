using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using HoverHub.App;
using HoverHub.Core;

internal sealed class MorphChecks : Application
{
    private static bool mapMarkersOnly;
    private static bool copilotOnly;
    private static bool isolated;
    private static bool dogtagsOnly;
    private static bool minimapOnly;
    private static bool clippingOnly;
    private static bool widgetsOnly;
    private static bool companionOnly;
    private static bool heightsOnly;
    private static bool interactionOnly;
    private static bool capsuleNoticeOnly;
    private static bool capsuleProgressOnly;
    private static bool widgetResizeOnly;
    private static bool warThunderOnly;
    private static bool radarPositionOnly;
    private static bool radarMotionOnly;
    private static bool warThunderPanelOnly;
    [STAThread]
    public static void Main(string[] args)
    {
        mapMarkersOnly = args.Contains("--map-markers");
        copilotOnly = args.Contains("--copilot");
        isolated = args.Contains("--isolated");
        dogtagsOnly = args.Contains("--dogtags");
        minimapOnly = args.Contains("--minimap");
        clippingOnly = args.Contains("--clipping");
        widgetsOnly = args.Contains("--widgets");
        companionOnly = args.Contains("--companion");
        heightsOnly = args.Contains("--height-presets");
        interactionOnly = args.Contains("--interaction");
        capsuleNoticeOnly = args.Contains("--capsule-notice");
        capsuleProgressOnly = args.Contains("--capsule-progress");
        widgetResizeOnly = args.Contains("--widget-resize");
        warThunderOnly = args.Contains("--war-thunder");
        radarPositionOnly = args.Contains("--radar-position");
        radarMotionOnly = args.Contains("--radar-motion");
        warThunderPanelOnly = args.Contains("--war-thunder-panel");
        if (!isolated && Process.GetProcessesByName("HoverHub.App").Length != 0) throw new InvalidOperationException("请先退出 HoverHub。");
        var app = new MorphChecks(); XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var source = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "AppResources.source.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml"), source.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        app.Run();
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        string originalData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoverHub");
        string data = Path.Combine(Path.GetTempPath(), "HoverHub-MorphChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        if (!isolated && File.Exists(Path.Combine(originalData, "layout.json"))) File.Copy(Path.Combine(originalData, "layout.json"), Path.Combine(data, "layout.json"));
        typeof(MainWindow).Assembly.GetType("HoverHub.App.FileLog")!.GetProperty("TestDirectoryOverride", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, data);
        string[] files = ["layout.json", "information-history.json"];
        var backup = files.ToDictionary(x => x, x => File.Exists(Path.Combine(data, x)) ? File.ReadAllBytes(Path.Combine(data, x)) : null);
        string images = Path.Combine(Environment.CurrentDirectory, "artifacts", "morph", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        MainWindow? window = null;
        try
        {
            Directory.CreateDirectory(images); var router = new CommandRouter(); window = new MainWindow(router);
            FieldInfo Field(string name) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
            T Get<T>(string name) => (T)Field(name).GetValue(window)!;
            var preferences = Get<object>("preferences");
            void Preference(string name, object value) => preferences.GetType().GetProperty(name)!.SetValue(preferences, value);
            void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
            async Task<JsonElement> Call(string name, object? args = null)
            { var result = await router.ExecuteAsync(CommandRequest.Create(name, args)); Check(result.Success, result.Message); return JsonSerializer.SerializeToElement(result.Data, Wire.Json); }
            Field("closing").SetValue(window, true);
            Preference("AmbientEnabled", false); Preference("InformationQuiet", false); Preference("ListenToNotifications", false);
            Preference("Animations", true); Preference("LowPerformanceHud", false); Preference("AutoCapsuleWidth", false); Preference("StoreInformationHistory", false);
            window.Show(); if (isolated) { window.Left=-20000; window.Top=-20000; } await Task.Delay(350); Field("closing").SetValue(window, false);
            await Call("information.clear"); await Call("ui.mode", new { value = "capsule" }); await Call("ui.opacity.reset"); await Call("ui.corners", new { value = "100" });
            await Task.Delay(300);
            int windows = Windows.Count; string handle = (await Call("hud.presentation.status")).GetProperty("hwnd").GetString()!;
            var idle = new Rect(window.Left, window.Top, window.Width, window.Height);
            async Task Snapshot(string name)
            {
                await Call("ui.snapshot", new { path = Path.Combine(images, name + ".png"), scale = "1" });
            }
            if(widgetResizeOnly)
            {
                IEnumerable<T> Descendants<T>(DependencyObject root) where T:DependencyObject
                { for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++) { var child=VisualTreeHelper.GetChild(root,i); if(child is T typed) yield return typed; foreach(var nested in Descendants<T>(child)) yield return nested; } }
                var widgets=new List<CapsuleWidget> { new() { Kind="cpu" },new() { Kind="memory" },new() { Kind="lyrics" } };
                Preference("CapsuleWidgets",widgets); Preference("CapsuleWidth",680d); Preference("CapsuleHeight",40d); Preference("CapsuleRows",1); Preference("CapsuleBaseFont",12d); Preference("CapsuleScaleFont",false);
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                await Call("ui.mode",new { value="capsule" }); await Task.Delay(300);
                var savedSize=new Size(window.Width,window.Height);
                await Call("hud.widgets.resize",new { value="on" }); await Task.Delay(280);
                Check(Get<bool>("widgetResizeEditing") && Get<StackPanel>("WidgetResizeToolbar").Visibility==Visibility.Visible,"Module resize editor did not open.");
                Check(!Get<bool>("miniHudActive"),"Module editor left hover expansion active.");
                var tileGrid=Get<Grid>("widgetGrid");
                var grip=Descendants<System.Windows.Controls.Primitives.Thumb>(tileGrid).First(x=>x.Name=="WidgetSizeGrip" && x.Tag?.ToString()==widgets[0].Id);
                var views=Get<Dictionary<string,(TextBlock Label,TextBlock Value,Grid Viewport,TranslateTransform Transform)>>("widgetViews");
                double otherFont=views[widgets[1].Id].Value.FontSize;
                double initialWidth=Get<CapsuleWidgetLayout>("widgetLayout").Cells[0].Width;
                grip.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0) { RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent });
                grip.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(60,20) { RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent });
                Check(widgets[0].CustomWidth>initialWidth+59 && widgets[0].FontScale>1,"Grip did not change selected module width/scale.");
                Check(ReferenceEquals(grip,Descendants<System.Windows.Controls.Primitives.Thumb>(tileGrid).First(x=>x.Name=="WidgetSizeGrip" && x.Tag?.ToString()==widgets[0].Id)),"Drag rebuilt the captured handle.");
                Check(Math.Abs(views[widgets[1].Id].Value.FontSize-otherFont)<.01,"Resizing one module changed another module font.");
                Get<Border>("ShellBorder").RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount) { RoutedEvent=System.Windows.Input.Mouse.MouseEnterEvent });
                await Task.Delay(240); Check(!Get<bool>("miniHudActive"),"Hover disrupted module dragging.");
                grip.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(60,20,false) { RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent });
                await Snapshot("module-resize-editor");
                await Call("hud.widgets.resize",new { value="off" }); await Task.Delay(300);
                Check(Math.Abs(window.Width-savedSize.Width)<1 && Math.Abs(window.Height-savedSize.Height)<1,"Module editing changed saved capsule geometry.");
                Check(!Descendants<System.Windows.Controls.Primitives.Thumb>(tileGrid).Any(),"Resize handles remained after editing.");
                Check(File.ReadAllText(Path.Combine(data,"layout.json")).Contains("CustomWidth"),"Module width was not persisted.");
                foreach(var row in Get<CapsuleWidgetLayout>("widgetLayout").Cells.GroupBy(x=>x.Row))
                { var cells=row.OrderBy(x=>x.Left).ToArray(); for(int i=1;i<cells.Length;i++) Check(cells[i].Left>=cells[i-1].Left+cells[i-1].Width-.01,"Resized modules overlap."); }
                widgets[0].CustomWidth=10000;
                var tiny=CapsuleWidgets.Arrange(widgets,88,40,preferredRows:1);
                Check(tiny.Cells.All(x=>double.IsFinite(x.Width) && x.Width>=0 && x.Left+x.Width<=tiny.ContentWidth+.01),"Tiny capsule custom widths overflowed.");
                widgets[0].CustomWidth=initialWidth+60;
                await Snapshot("resized-data-modules");
                Console.WriteLine("PASS per-module native Thumb drag, live width/font change, stable captured handle, unchanged sibling typography, hover suppression, no overlap, saved width and unchanged capsule dimensions. Snapshots: "+images); return;
            }
            if(capsuleProgressOnly)
            {
                var clock=new CapsuleNoticeClock(); var epoch=DateTimeOffset.UtcNow;
                clock.Configure("one",epoch,380,38,6);
                Check(Math.Abs(clock.ReadingSeconds-11.4)<.001 && clock.Remaining(epoch.AddSeconds(10))==1,"Reading consumed dwell time.");
                Check(Math.Abs(clock.Remaining(epoch.AddSeconds(14.4))-.5)<.001,"Remaining fraction not based on post-reading dwell.");
                clock.Configure("one",epoch.AddSeconds(2),100,38,6); Check(clock.Started==epoch && Math.Abs(clock.ReadingSeconds-11.4)<.001,"Reflow restarted or shortened reading.");
                clock.Configure("two",epoch.AddSeconds(3),0,38,1); Check(clock.Started==epoch.AddSeconds(3) && clock.ReadingSeconds==0,"New notice did not reset clock.");
                var model=new HudPresentation(); var n=model.Submit("n","system","test","title","body",false,1,epoch); model.ExtendUntil(n.Id,epoch.AddSeconds(20));
                Check(model.Current(epoch.AddSeconds(2))?.Until==epoch.AddSeconds(20),"Presentation expired before extended reading.");
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                await Call("hud.height.preset",new { value="one" }); await Call("ui.mode",new { value="capsule" }); await Task.Delay(280);
                await Call("hud.progress.configure",new { source="notice",color="#F4A261",thickness="5",speed="100" });
                var bounds=new Rect(window.Left,window.Top,window.Width,window.Height);
                await Call("information.publish",new { category="system",source="测试",title="长通知",body=new string('测',35),level="basic",seconds="1" });
                var read=Get<CapsuleNoticeClock>("capsuleReadClock"); Check(read.ReadingSeconds>1,"Long text did not reserve a full scroll pass.");
                await Task.Delay(1100);
                Check(Get<Border>("CapsuleNoticeOverlay").Visibility==Visibility.Visible,"Notification expired during reading.");
                Check(Get<TextBlock>("CapsuleNoticeTitle").RenderTransform is TranslateTransform scroll && scroll.X<0,"Long notification did not scroll.");
                typeof(MainWindow).GetMethod("UpdateCapsuleProgress",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Check(Get<double?>("capsuleProgressValue")==1,"Countdown advanced while text was scrolling.");
                Check(Get<bool>("notificationPulseActive") && Math.Abs(Get<double>("notificationPulseRemaining")-1)<.001,"Notification glow did not share the reading hold.");
                Check(((SolidColorBrush)Get<Border>("CapsuleProgressFill").Background).Color==(Color)ColorConverter.ConvertFromString("#F4A261"),"Custom bar color missing.");
                await Snapshot("notification-reading-bar");
                await Task.Delay(Math.Max(0,(int)(read.ReadingUntil-DateTimeOffset.UtcNow).TotalMilliseconds)+250);
                typeof(MainWindow).GetMethod("UpdateCapsuleProgress",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Check(Get<double?>("capsuleProgressValue") is >0 and <1,"Post-reading countdown did not decrease.");
                Check(Get<double>("notificationPulseRemaining") is >0 and <1 && Math.Abs(Get<double>("notificationPulseRemaining")-Get<double?>("capsuleProgressValue")!.Value)<.15,"Glow did not follow post-reading countdown.");
                await Task.Delay(1100);
                Check(Get<Border>("CapsuleNoticeOverlay").Visibility==Visibility.Collapsed,"Read notification never expired.");
                Check(!Get<bool>("notificationPulseActive") && !Get<System.Windows.Threading.DispatcherTimer>("notificationPulseTimer").IsEnabled,"Glow continued repainting after notification expiry.");
                var screenType=typeof(MainWindow).Assembly.GetType("HoverHub.App.ScreenPulseWindow")!;
                var followStyle=PulseStyle.Default with { Laps=1 };
                var screenFrame=(Window)Activator.CreateInstance(screenType,BindingFlags.NonPublic|BindingFlags.Instance,null,
                    [new System.Drawing.Rectangle(-20000,-20000,220,180),followStyle,"orbit",500d,100d,100d,true],null)!;
                try
                {
                    screenFrame.Show(); await Task.Delay(60);
                    screenType.GetMethod("NoticeProgress",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(screenFrame,[followStyle,"orbit",500d,100d,.2,.5,true]);
                    await Task.Delay(650);
                    Check(screenFrame.IsVisible,"Following screen glow still closed after its old fixed lap count.");
                    var track=(System.Windows.Shapes.Path)screenType.GetField("track",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(screenFrame)!;
                    Check(Math.Abs(track.StrokeDashArray[0]/track.StrokeDashArray.Sum()-.5)<.001,"Screen glow did not render the same remaining fraction.");
                    Check((ClipNative.GetWindowLongPtrW(new System.Windows.Interop.WindowInteropHelper(screenFrame).Handle,-20).ToInt64()&0x08000020)==0x08000020,"Following screen glow lost noactivate/click-through.");
                }
                finally { screenFrame.Close(); }
                Check(new Rect(window.Left,window.Top,window.Width,window.Height)==bounds,"Bar changed capsule geometry.");
                object sampler=Get<object>("systemPerformance"); var snapshotType=typeof(MainWindow).Assembly.GetType("HoverHub.App.SystemPerformanceSnapshot")!;
                sampler.GetType().GetProperty("Current",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(sampler,Activator.CreateInstance(snapshotType,42d,75d,3072UL,4096UL));
                await Call("hud.progress.configure",new { source="cpu",style="fill" });
                Check(Math.Abs(Get<double?>("capsuleProgressValue")!.Value-.42)<.001 && Get<Grid>("CapsuleProgressBackground").Visibility==Visibility.Visible && Get<Grid>("CapsuleProgressTrack").Visibility==Visibility.Collapsed,"CPU background fill incorrect.");
                Check(Panel.GetZIndex(Get<Grid>("CapsuleProgressBackground"))<Panel.GetZIndex(Get<StackPanel>("BaseHudContent")),"Background coverage is above the data text/icons.");
                await Call("hud.progress.configure",new { style="both",color="#F4A261",fillColor="#71D7BE" });
                Check(Get<Grid>("CapsuleProgressTrack").Visibility==Visibility.Visible && Get<Grid>("CapsuleProgressBackground").Visibility==Visibility.Visible,"Combined progress style did not render both layers.");
                Check(((SolidColorBrush)Get<Border>("CapsuleProgressFill").Background).Color!=((SolidColorBrush)Get<Border>("CapsuleProgressBackgroundFill").Background).Color,"Combined layers lost distinct colors.");
                Check(Math.Abs(Get<Border>("CapsuleProgressFill").Width-Get<Border>("CapsuleProgressBackgroundFill").Width)<.1,"Combined layers show different progress fractions.");
                await Snapshot("combined-progress-behind-data");
                await Call("hud.progress.configure",new { source="memory",style="line" });
                Check(Get<double?>("capsuleProgressValue")==.75 && Get<Grid>("CapsuleProgressTrack").Height==5,"Memory percentage or thickness incorrect.");
                var mediaType=typeof(MainWindow).Assembly.GetType("HoverHub.App.MediaState")!; var sessions=Array.CreateInstance(mediaType,1);
                sessions.SetValue(Activator.CreateInstance(mediaType,"fixture","test.player","song","artist","Paused",true,true,true,true,true,"album",100d),0); Field("mediaStates").SetValue(window,sessions);
                Field("capsuleTimelineId").SetValue(window,"fixture"); Field("nextCapsuleTimelineRead").SetValue(window,DateTimeOffset.UtcNow.AddMinutes(1));
                Field("capsuleProgressTimeline").SetValue(window,new HoverHub.Core.MediaTimeline(25,100,false,1,DateTimeOffset.UtcNow));
                await Call("hud.progress.configure",new { source="music" }); Check(Get<double?>("capsuleProgressValue")==.25,"Music progress did not use selected timeline.");
                await Call("hud.progress.configure",new { source="gpu" }); Check(Get<double?>("capsuleProgressValue")==null,"Unavailable GPU was reported as zero.");
                await Call("hud.progress.configure",new { enabled="off" }); Check(Get<Grid>("CapsuleProgressTrack").Visibility==Visibility.Collapsed,"Bar off switch failed.");
                Console.WriteLine("PASS read-then-dwell clock, reflow/latest identity, actual marquee movement beyond original expiry, full bar until read, countdown/restore, CPU/memory/music percentages, missing GPU, color/style/thickness and disable. Snapshots: "+images); return;
            }
            if(capsuleNoticeOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Preference("CapsuleWidgets",new List<CapsuleWidget> { new() { Kind="lyrics" },new() { Kind="cpu" },new() { Kind="memory" } });
                Get<Button>("CapsuleOneRowButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Call("ui.mode",new { value="capsule" }); await Task.Delay(300);
                var bounds=new Rect(window.Left,window.Top,window.Width,window.Height);
                await Call("information.publish",new { category="system",source="ChatGPT",title="通知标题",body="正文也要在主胶囊中显示",level="basic",seconds="3" });
                await Task.Delay(220);
                Check(Get<Border>("CapsuleNoticeOverlay").Visibility==Visibility.Visible,"Main capsule did not preview basic notification.");
                Check(Get<TextBlock>("CapsuleNoticeTitle").Text.Contains("通知标题") && Get<TextBlock>("CapsuleNoticeTitle").Text.Contains("正文也要"),"One-line capsule lost title/body.");
                Check(new Rect(window.Left,window.Top,window.Width,window.Height)==bounds,"Preview moved/resized main capsule.");
                var detached=Get<Window>("notificationHud"); var edge=Get<Window>("notificationEdge");
                Check(detached.IsVisible && edge.IsVisible,"Capsule preview removed existing card or edge reminder.");
                for(int i=0;i<5;i++) await Call("information.publish",new { category="system",source="ChatGPT",title="最新通知 "+i,body="连续更新正文 "+i,level="basic",seconds="3" });
                Check(Get<TextBlock>("CapsuleNoticeTitle").Text.Contains("最新通知 4") && ReferenceEquals(detached,Get<Window>("notificationHud")),"Burst retained stale content or replaced card window.");
                await Call("hud.mini",new { value="on" }); await Task.Delay(250);
                Check(Get<TextBlock>("MiniHudMetrics").Text.Contains("连续更新正文 4"),"Hover mini HUD did not show notification body.");
                Get<StackPanel>("MiniHudContent").RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left) { RoutedEvent=UIElement.MouseLeftButtonUpEvent });
                await Task.Delay(280); Check((await Call("hud.presentation.status")).GetProperty("detail").GetBoolean(),"Mini HUD click did not open notification details.");
                await Call("hud.detail",new { value="off" }); await Call("hud.mini",new { value="off" });
                await Call("information.clear");
                Get<Button>("CapsuleTwoRowsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(280);
                await Call("information.publish",new { category="system",source="ChatGPT",title="两行通知",body="第二行显示正文",level="important",seconds="1" }); await Task.Delay(200);
                Check(Get<TextBlock>("CapsuleNoticeBody").Visibility==Visibility.Visible && Get<TextBlock>("CapsuleNoticeBody").Text=="第二行显示正文","Two-line capsule failed to show body separately.");
                await Snapshot("capsule-notice-two-rows");
                await Task.Delay(1000);
                Check(Get<Border>("CapsuleNoticeOverlay").Visibility==Visibility.Collapsed,"Expired notification did not restore widgets.");
                Check(((List<CapsuleWidget>)preferences.GetType().GetProperty("CapsuleWidgets")!.GetValue(preferences)!).Select(x=>x.Kind).SequenceEqual(new[] { "lyrics","cpu","memory" }),"Preview changed configured data modules.");
                await Call("ambient.configure",new { enabled="on",privacy="off",defer="off",pointer="off" });
                Check(Get<Border>("CapsuleNoticeOverlay").Visibility==Visibility.Collapsed,"Old unread afterglow occupied main capsule.");
                await Call("information.publish",new { category="system",source="ChatGPT",title="环境通知",body="环境模式也显示新正文",level="basic",seconds="1" }); await Task.Delay(180);
                Check(Get<TextBlock>("CapsuleNoticeBody").Text=="环境模式也显示新正文" && Get<Border>("CapsuleNoticeOverlay").Visibility==Visibility.Visible,"Ambient glow suppressed fresh capsule preview.");
                await Task.Delay(1150);
                Check(Get<Border>("CapsuleNoticeOverlay").Visibility==Visibility.Collapsed,"Ambient afterglow permanently replaced data modules.");
                await Call("ambient.configure",new { privacy="on" });
                await Call("information.publish",new { category="system",source="ChatGPT",title="隐私标题",body="不得泄露的正文",level="basic",seconds="2" }); await Task.Delay(180);
                Check(!Get<TextBlock>("CapsuleNoticeTitle").Text.Contains("隐私标题") && !Get<TextBlock>("CapsuleNoticeBody").Text.Contains("不得泄露"),"Capsule bypassed ambient privacy.");
                Console.WriteLine("PASS main capsule + existing card/edge coexistence, title/body, stable bounds, latest of five, hover body, detail click, two rows and expiry restore. Snapshots: "+images); return;
            }
            if(mapMarkersOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Get<WarThunderClient>("warThunder").Dispose(); Field("warThunder").SetValue(window,new WarThunderClient(new MinimapImageHandler()));
                await Call("ui.module",new { value="warthunder" });
                typeof(MainWindow).GetMethod("EnsureRadarWindow",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Field("warThunderEnabled").SetValue(window,true); Preference("RadarOwnOverlay",true);
                var player=new WarThunderMapObject("ground_model","Player","#fac81e",.5,.5,1,0);
                var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"fixture","tank",800,10,3,3,0),player,
                    [player,new("ground_model","MediumTank","#174DFF",.6,.5,null,null),new("ground_model","MediumTank","#fa0C00",.5,.6,null,null),new("ground_model","TankDestroyer","#56D7D7",.4,.5,null,null),new("respawn_base_tank","respawn_base_tank","#fa0C00",.5,.4,null,null)],"markers",true,false,"running",0,0,[new("map_obj.json","available",[])],[]);
                var apply=typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.NonPublic|BindingFlags.Instance)!;
                await Call("radar.configure",new { mapRadius="0.2",size="220" }); apply.Invoke(window,[sample]);
                var ghost=Get<Window>("radarWindow"); ghost.Left=-20000; ghost.Top=-20000;
                await Task.Delay(80);
                byte[] Pixels(Window target,int size,string name)
                {
                    var bitmap=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32); bitmap.Render(target);
                    var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using(var file=File.Create(Path.Combine(images,name+".png"))) encoder.Save(file);
                    byte[] pixels=new byte[size*size*4]; bitmap.CopyPixels(pixels,size*4,0); return pixels;
                }
                bool Blue(byte[] pixels,int width,int x,int y) { int n=(y*width+x)*4; return pixels[n]>pixels[n+2]+50; }
                bool Red(byte[] pixels,int width,int x,int y) { int n=(y*width+x)*4; return pixels[n+2]>pixels[n]+50; }
                byte[] ground=Pixels(ghost,220,"ground-team-radar");
                Check(Blue(ground,220,146,100) && Blue(ground,220,146,99) && !Blue(ground,220,150,97),"Ground own mode failed to render a blue triangle.");
                Check(Red(ground,220,110,136) && !Red(ground,220,110,64),"Returned red vehicle or excluded spawn marker rendered incorrectly.");
                Check((await Call("radar.status")).GetProperty("mapMarkers").GetArrayLength()==3,"Radar diagnostics counted facilities as vehicles.");
                await Call("minimap.configure",new { value="on",size="300" }); var mini=Get<Window>("minimapWindow"); mini.Left=-20000; mini.Top=-20000; await Task.Delay(120);
                byte[] miniPixels=Pixels(mini,300,"team-minimap"); Check(Blue(miniPixels,300,175,155) && Red(miniPixels,300,150,180),"Minimap did not use the same source-color marker scheme.");
                apply.Invoke(window,[sample with { Vehicle=sample.Vehicle with { Army="air" } }]); await Task.Delay(50);
                Check(Blue(Pixels(ghost,220,"air-team-radar"),220,146,100),"Air mode lost friendly triangle rendering.");
                int count=Windows.Count; apply.Invoke(window,[sample]); apply.Invoke(window,[sample]); Check(Windows.Count==count,"Marker updates created extra overlay windows.");
                Console.WriteLine("PASS real WPF pixels: ground and air blue triangles, returned red points, facility exclusion, shared Minimap scheme and stable window reuse. Snapshots: "+images); return;
            }
            if(copilotOnly)
            {
                Check(isolated,"Copilot UI tests must use --isolated to preserve the running assistant.");
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Preference("WarThunderPlayerName","=TEST= Pilot"); Preference("CopilotVolume",0);
                await Call("ui.module",new { value="warthunder" });
                await Call("ui.mode",new { value="capsule" }); await Task.Delay(350);
                var originalBounds=new Rect(window.Left,window.Top,window.Width,window.Height);
                var speech=new RecordingCopilotSpeech(); Field("copilotSpeech").SetValue(window,speech);
                int windowCount=Windows.Count;
                Get<Button>("CopilotEnableButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Get<System.Windows.Threading.DispatcherTimer>("copilotTimer").Stop();
                var apply=typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.NonPublic|BindingFlags.Instance)!;
                var tick=typeof(MainWindow).GetMethod("TickCopilot",BindingFlags.NonPublic|BindingFlags.Instance)!;
                var ask=typeof(MainWindow).GetMethod("AskCopilot",BindingFlags.NonPublic|BindingFlags.Instance)!;
                Field("warThunderEnabled").SetValue(window,true);
                WarThunderSnapshot Sample(int id)=>new(DateTimeOffset.UtcNow,new(true,"fixture","air",1000,null,null,null,100),null,[],"copilot-map",true,false,"running",0,0,[new("hudmsg","available",[])],[new("damage",id,id,"=TEST= Pilot (Plane) 击落了 Enemy (Plane)")]);
                apply.Invoke(window,[Sample(1)]);
                for(int id=2;id<=11;id++) apply.Invoke(window,[Sample(id)]);
                var state=await Call("copilot.status");
                Check(state.GetProperty("count").GetInt32()==10 && state.GetProperty("queued").GetInt32()==1,"Ten kills were lost or queued as ten speeches.");
                tick.Invoke(window,null); await Task.Delay(30);
                Check(speech.Texts.Count==1 && Windows.Count==windowCount && Get<TextBlock>("WarThunderCapsuleText").ToolTip.ToString()!.Contains("10次"),$"Caption mismatch: spoken={speech.Texts.Count}; windows={Windows.Count}/{windowCount} [{string.Join(",",Windows.Cast<Window>().Select(x=>x.Title))}]; caption={Get<TextBlock>("WarThunderCapsuleText").Text}; state={await Call("copilot.status")}");
                Check(Get<TextBlock>("WarThunderCapsuleText").Visibility==Visibility.Visible && Math.Abs(window.Width-originalBounds.Width)<1 && Math.Abs(window.Height-originalBounds.Height)<1,"Caption was hidden or changed capsule geometry.");
                await Snapshot("copilot-caption-isolated");
                Get<Button>("CopilotMuteButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(40);
                Check(speech.Cancelled>0,"Mute failed to interrupt speech.");
                Get<Button>("CopilotMuteButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await (Task)ask.Invoke(window,["刚才发生了什么",false])!;
                Check((await Call("copilot.status")).GetProperty("state").GetString()=="local","No-key local mode did not work.");
                var secrets=Get<object>("copilotSecrets"); secrets.GetType().GetMethod("Save")!.Invoke(secrets,["test-only-secret"]);
                var provider=new TestCopilotProvider(); Field("copilotProviderOverride").SetValue(window,provider);
                Preference("CopilotTier","chat"); Preference("CopilotProvider",new CopilotProviderOptions(DailyTokenLimit:100000));
                await (Task)ask.Invoke(window,["最近总结",false])!;
                Check(provider.Calls==0,"Cloud called without explicit data consent.");
                Preference("CopilotCloudConsent",true);
                await (Task)ask.Invoke(window,["=TEST= Pilot 最近总结 test-only-secret",false])!;
                Check(provider.Calls==1 && provider.Last!=null && !provider.Last.UserRequest.Contains("Pilot") && !provider.Last.UserRequest.Contains("secret"),"Cloud question leaked known nickname or key.");
                Check(Get<TextBlock>("CopilotSubtitleText").Text.Contains("10次"),"Summary did not use actual local facts.");
                provider.Malicious=true;
                await (Task)ask.Invoke(window,["最近总结",false])!;
                Check((await Call("copilot.status")).GetProperty("state").GetString()=="rejected_response","Provider boundary accepted invented enemy threat.");
                string layout=File.ReadAllText(Path.Combine(data,"layout.json")); Check(!layout.Contains("test-only-secret"),"Key was saved to plain settings.");
                typeof(MainWindow).GetMethod("CopilotReplayClick",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[window,new RoutedEventArgs()]);
                Check((await Call("copilot.status")).GetProperty("count").GetInt32()==10,"Simulation changed real session statistics.");
                Get<Button>("CopilotEnableButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!(await Call("copilot.status")).GetProperty("enabled").GetBoolean(),"Copilot did not stop independently.");
                Check((await Call("system.status")).GetProperty("focus").GetProperty("overlayActivations").GetInt64()==0,"Speech/captions activated the overlay.");
                var vaultType=typeof(MainWindow).Assembly.GetType("HoverHub.App.CopilotSecrets")!;
                var vault=Activator.CreateInstance(vaultType,BindingFlags.Instance|BindingFlags.NonPublic,null,["HoverHub/Test/"+Guid.NewGuid().ToString("N")],null)!;
                try
                {
                    vaultType.GetMethod("Save")!.Invoke(vault,["temporary-test-only-key"]);
                    Check((string)vaultType.GetMethod("Read")!.Invoke(vault,null)! == "temporary-test-only-key","Windows credential roundtrip failed.");
                }
                finally { vaultType.GetMethod("Delete")!.Invoke(vault,null); }
                var installed=await Task.Run(()=>
                {
                    using var synth=new System.Speech.Synthesis.SpeechSynthesizer();
                    var voices=synth.GetInstalledVoices();
                    var chinese=voices.FirstOrDefault(x=>x.Enabled && x.VoiceInfo.Culture.TwoLetterISOLanguageName=="zh");
                    if(chinese!=null) synth.SelectVoice(chinese.VoiceInfo.Name);
                    string wave=Path.Combine(images,"copilot-local-tts.wav"); synth.SetOutputToWaveFile(wave); synth.Speak("本地语音测试。"); synth.SetOutputToNull();
                    Check(new FileInfo(wave).Length>44,"TTS did not generate a WAV file.");
                    return new { voices=voices.Count,recognizers=System.Speech.Recognition.SpeechRecognitionEngine.InstalledRecognizers().Count };
                });
                Console.WriteLine("PASS offline WAV synthesis (no playback), separate temporary Windows vault roundtrip; installed speech capability="+JsonSerializer.Serialize(installed));
                await Snapshot("copilot-isolated");
                Console.WriteLine("PASS isolated UI: ten-event aggregation, same capsule, no activation, cancel/mute, local/no-key, cloud consent, secret/nickname redaction and provider rejection. No real audio, microphone, game polling or paid API calls."); return;
            }
            if(dogtagsOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Preference("WarThunderPlayerName","=TEST= Pilot"); Preference("DogtagsEnabled",true);
                Field("warThunderEnabled").SetValue(window,true);
                var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"fixture","tank",800,10,3,3,0),null,[],"dogs-one",true,false,"running",0,0,[new("hudmsg","available",[])],
                    [new("damage",1,1,"=TEST= Pilot (T-90M) 击毁了 Historical (M1A2)")]);
                var apply=typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.NonPublic|BindingFlags.Instance)!;
                apply.Invoke(window,[sample]); Check((await Call("dogtags.status")).GetProperty("total").GetInt64()==0,"Dogtags replayed startup history.");
                var fresh=sample with { HudRecords=[new("damage",2,2,"=TEST= Pilot (T-90M) 击毁了 Victim (M1A2)")] };
                apply.Invoke(window,[fresh]); apply.Invoke(window,[fresh]);
                Check((await Call("dogtags.status")).GetProperty("total").GetInt64()==1,"Dogtag was lost or duplicated across identical polls.");
                apply.Invoke(window,[fresh with { HudRecords=[new("damage",3,3,"=TEST= Pilot (苏-30SM2) 击落了 Victim (F-16)")] }]);
                Check((await Call("dogtags.status")).GetProperty("total").GetInt64()==2 && Get<StackPanel>("DogtagHistoryList").Children.Count==2,"Air kill or history UI missing.");
                Get<TextBox>("DogtagFilterInput").Text="absent"; Check(Get<StackPanel>("DogtagHistoryList").Children.Count==1,"Dogtag filter did not replace visible history."); Get<TextBox>("DogtagFilterInput").Text="";
                var before=(await Call("dogtags.status")).GetProperty("total").GetInt64();
                apply.Invoke(window,[fresh with { MapKey="dogs-two", HudRecords=[new("damage",4,4,"=TEST= Pilot (T-90M) 击毁了 OldMap (M1A2)")] }]);
                Check((await Call("dogtags.status")).GetProperty("total").GetInt64()==before,"Changed map replayed existing logs.");
                Get<CheckBox>("DogtagsEnabledCheck").IsChecked=false;
                apply.Invoke(window,[fresh with { HudRecords=[new("damage",5,5,"=TEST= Pilot (T-90M) 击毁了 Disabled (M1A2)")] }]);
                Check((await Call("dogtags.status")).GetProperty("total").GetInt64()==before,"Disabled dogtags kept recording.");
                await Call("radar.stop"); Check((await Call("dogtags.status")).GetProperty("total").GetInt64()==2,"Stopping source cleared saved history.");
                string path=Path.Combine(data,"war-thunder-dogtags.jsonl"); Check(new WarThunderDogtagJournal(path).Total==2,"Dogtag file could not reload.");
                Console.WriteLine("PASS dogtag startup baseline/exact-player air and ground kills/poll dedup/map reset/filter/disable/persistent history."); return;
            }
            if (minimapOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Get<WarThunderClient>("warThunder").Dispose();
                var maps = new MinimapImageHandler(); Field("warThunder").SetValue(window,new WarThunderClient(maps));
                typeof(MainWindow).GetMethod("EnsureRadarWindow",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Field("warThunderEnabled").SetValue(window,true); Preference("RadarOwnOverlay",true);
                var own = new WarThunderMapObject("aircraft","Player","",.5,.5,1,0);
                var sample = new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"fixture","air",1000,null,null,null,100),own,[own,new("aircraft","plane","",.6,.6,0,1)],"minimap-one",true,true,"running",0,0,[new("map_obj.json","available",[])],[]);
                var apply=typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.NonPublic|BindingFlags.Instance)!;
                apply.Invoke(window,[sample]);
                await Call("minimap.configure",new { value="on",size="320" }); await Task.Delay(250);
                var mapWindow=Get<Window>("minimapWindow"); var ghost=Get<Window>("radarWindow");
                Check(mapWindow!=ghost && mapWindow!=window && mapWindow.IsVisible && ghost.IsVisible,"Minimap replaced the existing Ghost window.");
                Check((await Call("minimap.status")).GetProperty("imageLoaded").GetBoolean() && maps.Reads==1,"Minimap image did not load or was fetched repeatedly.");
                long Style(Window w)=>ClipNative.GetWindowLongPtrW(new System.Windows.Interop.WindowInteropHelper(w).Handle,-20).ToInt64();
                Check((Style(mapWindow)&0x08000020)==0x08000020,"Minimap lost noactivate/click-through styles.");
                await Call("radar.configure",new { mapRadius="0.5",size="220" });
                double originalRange=(await Call("radar.status")).GetProperty("mapRadius").GetDouble(), ghostSize=ghost.Width;
                var wheel=Get<object>("radarWheel"); var wheelType=wheel.GetType();
                Check((bool)wheelType.GetProperty("Installed",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(wheel)!,"Native wheel hook failed to install.");
                ClipNative.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(ghost).Handle,out var rectangle);
                var handleWheel=wheelType.GetMethod("HandleWheel",BindingFlags.NonPublic|BindingFlags.Instance)!;
                bool Wheel(int delta,bool ctrl,int x,int y)=>(bool)handleWheel.Invoke(wheel,[delta,ctrl,x,y])!;
                Check(!Wheel(120,false,rectangle.Left+5,rectangle.Top+5) && !Wheel(120,true,rectangle.Right+5,rectangle.Bottom+5),"Wheel consumed input outside Ctrl+Ghost.");
                Check(Wheel(120,true,rectangle.Left+5,rectangle.Top+5),"Ctrl+wheel inside Ghost was ignored."); await Task.Delay(50);
                Check((await Call("radar.status")).GetProperty("mapRadius").GetDouble()<originalRange && ghost.Width==ghostSize,$"Ctrl+wheel mismatch: before={originalRange}, after={(await Call("radar.status")).GetProperty("mapRadius")}, oldSize={ghostSize}, newSize={ghost.Width}.");
                Wheel(12000,true,rectangle.Left+5,rectangle.Top+5); await Task.Delay(40);
                Check((await Call("radar.status")).GetProperty("mapRadius").GetDouble()==.02,"Zoom minimum not clamped.");
                Wheel(-12000,true,rectangle.Left+5,rectangle.Top+5); await Task.Delay(40);
                Check((await Call("radar.status")).GetProperty("mapRadius").GetDouble()==1,"Zoom maximum not clamped.");
                apply.Invoke(window,[sample]); await Task.Delay(60); Check(maps.Reads==1,"Same map refetched the image.");
                var bitmap=new RenderTargetBitmap(320,320,96,96,PixelFormats.Pbgra32); bitmap.Render(mapWindow);
                var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using(var file=File.Create(Path.Combine(images,"independent-minimap.png"))) encoder.Save(file);
                apply.Invoke(window,[sample with { MapKey="minimap-two" }]);
                Check(!(await Call("minimap.status")).GetProperty("imageLoaded").GetBoolean(),"New map displayed stale background."); await Task.Delay(150);
                Check(maps.Reads==2 && (await Call("minimap.status")).GetProperty("imageLoaded").GetBoolean(),"Changed map did not refresh background.");
                double ghostX=ghost.Left;
                typeof(MainWindow).GetMethod("SetMinimapEditing",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[true]);
                mapWindow.Left=SystemParameters.WorkArea.Left+40; mapWindow.Top=SystemParameters.WorkArea.Top+40;
                typeof(MainWindow).GetMethod("SetMinimapEditing",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[false]);
                Check(ghost.Left==ghostX && (Style(mapWindow)&0x20)!=0,"Minimap positioning moved Ghost or lost click-through.");
                var stored=preferences.GetType().GetMethod("Load",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,null)!;
                Check((bool)stored.GetType().GetProperty("MinimapPositionCustom")!.GetValue(stored)!,"Minimap position did not persist.");
                await Call("minimap.configure",new { value="off" }); Check(!mapWindow.IsVisible && ghost.IsVisible,"Turning off Minimap also hid Ghost.");
                window.Hide(); Check(!(bool)wheelType.GetProperty("Installed",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(wheel)!,"Hidden Ghost retained wheel hook.");
                Check((await Call("system.status")).GetProperty("focus").GetProperty("overlayActivations").GetInt64()==0,"Minimap or zoom activated an overlay.");
                Console.WriteLine("PASS independent Minimap/image cache/map change/position/lifecycle, native Ctrl+wheel hit filtering/range/limits and noactivation."); Console.WriteLine("Snapshots: "+images); return;
            }
            if (radarPositionOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                await Call("ui.module", new { value = "warthunder" });
                void Click(string name) => Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Click("RadarPositionEditButton");
                var rw = Get<Window>("radarWindow");
                long Style() => ClipNative.GetWindowLongPtrW(new System.Windows.Interop.WindowInteropHelper(rw).Handle, -20).ToInt64();
                Check(rw.IsVisible && rw.IsHitTestVisible && (Style() & 0x20) == 0 && (Style() & 0x08000000) != 0, "Position editing must show a nonactivating interactive preview.");
                double x = SystemParameters.WorkArea.Left + 80, y = SystemParameters.WorkArea.Top + 100;
                rw.Left = x; rw.Top = y;
                typeof(MainWindow).GetMethod("SaveRadarPosition",BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window,null);
                Click("RadarPositionEditButton");
                Check(!rw.IsVisible && !rw.IsHitTestVisible && (Style() & 0x20) != 0, "Completing position edit must restore click-through and hide stopped preview.");
                var stored = preferences.GetType().GetMethod("Load",BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null,null)!;
                Check((bool)stored.GetType().GetProperty("RadarPositionCustom")!.GetValue(stored)! && Math.Abs((double)stored.GetType().GetProperty("RadarLeft")!.GetValue(stored)! - x) < .1, "Radar custom position was not saved.");
                Get<TextBox>("RadarLeftInput").Text = "NaN";
                typeof(MainWindow).GetMethod("RadarPositionApplyClick",BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window,[window,new RoutedEventArgs()]);
                Check(Math.Abs(rw.Left-x)<.1,"Invalid coordinate moved radar.");
                Get<TextBox>("RadarLeftInput").Text = "20000"; Get<TextBox>("RadarTopInput").Text = "20000";
                typeof(MainWindow).GetMethod("RadarPositionApplyClick",BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window,[window,new RoutedEventArgs()]);
                Check(rw.Left+rw.Width <= SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth+.1 && rw.Top+rw.Height <= SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight+.1,"Offscreen position was not clamped.");
                await Call("radar.configure",new { left = "-100",top = "50" });
                Check((await Call("radar.status")).GetProperty("position").GetProperty("custom").GetBoolean(),"Negative coordinate command not supported.");
                typeof(MainWindow).GetMethod("RadarPositionResetClick",BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window,[window,new RoutedEventArgs()]);
                Check(!(bool)preferences.GetType().GetProperty("RadarPositionCustom")!.GetValue(preferences)! && Math.Abs(rw.Left-SystemParameters.WorkArea.Left-20)<.1,"Default position reset failed.");
                Check((await Call("system.status")).GetProperty("focus").GetProperty("overlayActivations").GetInt64() == 0,"Position edit activated overlay.");
                Console.WriteLine("PASS radar position preview, native click-through/noactivate, saved coordinates, invalid input, desktop clamping, negative-coordinate command and reset.");
                return;
            }
            if (warThunderPanelOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                string WidgetChoices(JsonElement status) => JsonSerializer.Serialize(status.GetProperty("items").EnumerateArray().Select(x => new { id = x.GetProperty("id").GetString(), kind = x.GetProperty("kind").GetString(), font = x.GetProperty("fontScale").GetDouble(), span = x.GetProperty("span").GetInt32(), label = x.GetProperty("showLabel").GetBoolean() }));
                string originalWidgets = WidgetChoices(await Call("hud.widgets.status"));
                await Call("ui.module",new { value = "warthunder" }); await Task.Delay(300);
                Check(Get<StackPanel>("WarThunderPanel").Visibility == Visibility.Visible && Get<StackPanel>("SettingsPanel").Visibility == Visibility.Collapsed,"War Thunder tab did not select its own module.");
                Field("warThunderEnabled").SetValue(window,true);
                var player = new WarThunderMapObject("ground_model","Player","#fac81e",.4,.5,.6,.8);
                var panelSample = new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"tankModels/ussr_t_90m_2020","tank",800,13,2,3,1.2),player,[player],"panel-check",true,false,"running",0,0,[new("indicators","available",[],null,true),new("state","available",[],null,false)],[],
                    new Dictionary<string,string> { ["rpm"]="800",["first_stage_ammo"]="13",["crew_current"]="2",["lws"]="0",["ircm"]="-1" },new Dictionary<string,string>{["map_generation"]="1",["map_max"]="[4096,4096]"});
                var apply = typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.NonPublic | BindingFlags.Instance)!; apply.Invoke(window,[panelSample]); await Task.Delay(80);
                Check(Get<TextBlock>("WarThunderRpmText").Text == "800 RPM" && Get<TextBlock>("WarThunderAmmoText").Text == "13 发" && Get<TextBlock>("WarThunderCrewText").Text == "2/3","Live fields did not bind to module data.");
                Check(Get<TextBlock>("WarThunderKillsText").Text == "未启用" && Get<StackPanel>("WarThunderRawFields").Children.Count == 5,"Unknown kill capability or raw field values were misrepresented.");
                Check(Get<TextBlock>("WarThunderMapDetailsText").Text.Contains("4096"),"Map parameters did not reach the module.");
                var recordFrame = panelSample with { HudRecords = [new("damage",42,100,"Fixture player 击毁记录")] };
                apply.Invoke(window,[recordFrame]); apply.Invoke(window,[recordFrame]);
                Check(Get<TextBlock>("WarThunderHudRecordsText").Text.Split("damage #42").Length == 2,"Recent HUD records were lost or duplicated.");
                await Snapshot("war-thunder-data-panel");
                Preference("AutoCapsuleWidth",true); Preference("CapsuleWidth",900d); await Call("hud.height.preset",new { value = "one" });
                await Call("ui.mode",new { value = "capsule" }); await Task.Delay(300);
                Check(Get<TextBlock>("WarThunderCapsuleText").Visibility == Visibility.Visible && Get<TextBlock>("WarThunderCapsuleText").Text.Contains("800转") && Get<ScrollViewer>("CapsuleWidgetViewport").Visibility == Visibility.Collapsed,"Collapsed WT capsule still displayed music/global widgets.");
                await Snapshot("war-thunder-data-capsule");
                await Call("hud.mini",new { value = "on" }); await Task.Delay(300);
                Check(Get<TextBlock>("MiniMediaTitle").Text.StartsWith("War Thunder") && Get<TextBlock>("MiniHudMetrics").Text.Contains("13") && Get<TextBlock>("MiniHudMetrics").Text.Contains("2/3"),"Hover HUD did not show WT data."); await Snapshot("war-thunder-data-mini");
                var aircraft = panelSample with { Vehicle = new(true,"su_30sm2","air",13662,null,null,null,206), StateValid = true,
                    StateValues = new Dictionary<string,string> { ["IAS, km/h"]="743", ["TAS, km/h"]="1475",["H, m"]="12350",["M"]="1.41",["Ny"]="1.14",["Vy, m/s"]="9.6",["Mfuel, kg"]="4798",["gear, %"]="0",["throttle 1, %"]="100",["throttle 2, %"]="100" } };
                apply.Invoke(window,[aircraft]);
                Check(Get<System.Windows.Controls.Primitives.UniformGrid>("WarThunderAirMetrics").Visibility == Visibility.Visible && Get<System.Windows.Controls.Primitives.UniformGrid>("WarThunderGroundMetrics").Visibility == Visibility.Collapsed,"Aircraft retained tank-specific metrics.");
                Check(Get<TextBlock>("WarThunderIasText").Text == "743 km/h" && Get<TextBlock>("WarThunderAltitudeText").Text == "12350 m","Flight values used cockpit needle values or wrong units.");
                Check(Get<TextBlock>("MiniHudMetrics").Text.Contains("IAS") && !Get<TextBlock>("MiniHudMetrics").Text.Contains("乘员"),"Aircraft mini HUD kept tank metrics.");
                await Call("hud.mini",new { value = "off" }); await Task.Delay(250);
                Check(Get<TextBlock>("WarThunderCapsuleText").Text.Contains("IAS"),"Aircraft capsule did not switch layout.");
                await Call("ui.mode",new { value="expanded" }); await Task.Delay(250); await Snapshot("war-thunder-air-panel");
                typeof(MainWindow).GetMethod("EnsureRadarWindow",BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window,null);
                Get<CheckBox>("RadarOwnOverlayCheck").IsChecked = true; await Call("radar.configure",new { size="440",mapRadius="0.2" });
                apply.Invoke(window,[aircraft]); await Task.Delay(100);
                var aircraftRadar = Get<Window>("radarWindow");
                Check(aircraftRadar.IsVisible && aircraftRadar.Width == 440 && Get<Slider>("RadarRangeSlider").Value == .2,"Aircraft map overlay or size/range controls failed.");
                var bitmap = new RenderTargetBitmap(440,440,96,96,PixelFormats.Pbgra32); bitmap.Render(aircraftRadar);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using(var imageFile=File.Create(Path.Combine(images,"war-thunder-air-radar.png"))) encoder.Save(imageFile);
                await Call("radar.configure",new { size="800",mapRadius="0.02" });
                Check(aircraftRadar.Width == 800,"Enlarged Ghost radar size was rejected.");
                apply.Invoke(window,[aircraft with { StateValid=false }]);
                Check(Get<TextBlock>("WarThunderIasText").Text == "—" && !Get<TextBlock>("WarThunderStateText").Text.Contains("743"),"Invalid aircraft state retained stale numbers.");
                await Call("radar.configure",new { size="220",mapRadius="0.5",ownOverlay="off" });
                Check(!aircraftRadar.IsVisible && Get<CheckBox>("RadarOwnOverlayCheck").IsChecked == false,"Own radar command did not update window and controls.");
                apply.Invoke(window,[panelSample with { Vehicle = panelSample.Vehicle with { Valid = false } }]);
                Check(Get<TextBlock>("WarThunderRpmText").Text == "—" && Get<StackPanel>("WarThunderRawFields").Children.Count == 1,"Invalid data left stale valid numbers visible.");
                apply.Invoke(window,[panelSample]); await Call("radar.stop");
                Check(Get<TextBlock>("WarThunderRpmText").Text == "—" && Get<TextBlock>("WarThunderConnectionText").Text.StartsWith("已停止"),"Stopped source kept live-looking values.");
                await Call("ui.module",new { value = "media" }); await Call("ui.mode",new { value = "capsule" }); await Task.Delay(300);
                Check(Get<TextBlock>("WarThunderCapsuleText").Visibility == Visibility.Collapsed && Get<ScrollViewer>("CapsuleWidgetViewport").Visibility == Visibility.Visible,"Leaving WT failed to restore the selected data modules.");
                Check(WidgetChoices(await Call("hud.widgets.status")) == originalWidgets,"WT module overwrote the user's global widget choices.");
                await Call("ui.module",new { value = "warthunder" });
                var stored = preferences.GetType().GetMethod("Load",BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null,null)!;
                Check((string)stored.GetType().GetProperty("Module")!.GetValue(stored)! == "warthunder","WT module selection did not persist.");
                Console.WriteLine("PASS dedicated WT tab, live and raw fields, capsule/hover views, invalid/stopped values, restoring global widgets and module persistence.");
                Console.WriteLine("Snapshots: " + images); return;
            }
            if (radarMotionOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop(); Preference("RadarMapRadius",.1);
                typeof(MainWindow).GetMethod("EnsureRadarWindow",BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window,null);
                Field("warThunderEnabled").SetValue(window,true); Field("warThunderTestDrive").SetValue(window,true);
                var apply = typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.NonPublic | BindingFlags.Instance)!;
                var player = new WarThunderMapObject("ground_model","Player","#fac81e",.5,.5,1,0);
                WarThunderSnapshot Sample(double x) => new(DateTimeOffset.UtcNow,new(true,"tankModels/fixture","tank",800,17,3,3,0),player,
                    [player,new("ground_model","MediumTank","#fa3200",x,.5,null,null)],"motion-check",true,false,"running",0,0,[new("map_obj.json","available",[])],[]);
                apply.Invoke(window,[Sample(.52)]); await Task.Delay(110);
                apply.Invoke(window,[Sample(.54)]);
                var radarWindow = Get<Window>("radarWindow"); var surface = radarWindow.Content;
                var propertyFlags = BindingFlags.Instance | BindingFlags.NonPublic;
                var motion = (RadarMotion)surface.GetType().GetProperty("Motion",propertyFlags)!.GetValue(surface)!;
                var drawProperty = surface.GetType().GetProperty("DrawCount",propertyFlags)!;
                long before = (long)drawProperty.GetValue(surface)!;
                Check(motion.Active(DateTimeOffset.UtcNow) && Get<System.Windows.Threading.DispatcherTimer>("warThunderAnimation").Interval.TotalMilliseconds == 16,"Coordinate transition did not schedule smooth frames.");
                await Task.Delay(120); long during = (long)drawProperty.GetValue(surface)! - before;
                Check(during >= 2,"Radar still rendered like a low-frequency sampler.");
                await Task.Delay(650);
                Check(!Get<System.Windows.Threading.DispatcherTimer>("warThunderAnimation").IsEnabled,"Static radar kept high-rate repainting.");
                before = (long)drawProperty.GetValue(surface)!; await Task.Delay(150);
                Check((long)drawProperty.GetValue(surface)! - before <= 1,"Static radar continued rendering high-frequency frames.");
                await Call("ui.motion",new { value = "off" }); apply.Invoke(window,[Sample(.56)]); await Task.Delay(60);
                Check(!Get<System.Windows.Threading.DispatcherTimer>("warThunderAnimation").IsEnabled && !motion.Active(DateTimeOffset.UtcNow),"Reduced motion kept interpolation active.");
                await Call("radar.stop");
                Console.WriteLine("PASS WPF smooth drawing frames=" + during + " in 120ms, static timer stops, reduced motion snaps, no game source required."); return;
            }
            if (warThunderOnly)
            {
                await Call("ui.module",new { value = "media" }); await Call("ui.mode",new { value = "capsule" });
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                var started = await Call("radar.live", new { value = "on" });
                Check(started.GetProperty("enabled").GetBoolean() && started.GetProperty("snapshot").GetProperty("connected").GetBoolean(), "Actual 8111 source failed to start.");
                await Task.Delay(1200); var state = await Call("radar.status");
                Check(state.GetProperty("refresh").GetProperty("targetPositionHz").GetInt32() == 10 && Get<System.Windows.Threading.DispatcherTimer>("warThunderTimer").Interval.TotalMilliseconds == 100,"Position timer did not use the fast lane.");
                Check(state.GetProperty("mode").GetString() == "live_own_telemetry" && state.GetProperty("connected").GetBoolean(), "Live mode incorrectly reported simulation/offline.");
                Check(state.GetProperty("snapshot").GetProperty("enemyCapability").GetString() == "unverified_disabled" && state.GetProperty("contacts").GetArrayLength() == 0, "Unverified objects became enemy contacts.");
                Window radarWindow = Get<Window>("radarWindow");
                long style = ClipNative.GetWindowLongPtrW(new System.Windows.Interop.WindowInteropHelper(radarWindow).Handle,-20).ToInt64();
                Check(radarWindow.IsVisible && !radarWindow.ShowActivated && (style & 0x08000020) == 0x08000020, "Live telemetry can take focus or intercept game input.");
                var surface = (FrameworkElement)radarWindow.Content; surface.UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth),(int)Math.Ceiling(surface.ActualHeight),96,96,PixelFormats.Pbgra32); bitmap.Render(surface);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using(var file = File.Create(Path.Combine(images,"war-thunder-live-own.png"))) encoder.Save(file);
                await Call("radar.live",new { value = "on", profile = "test-drive", player = "FixtureExactName" }); await Task.Delay(650);
                var trial = await Call("radar.status");
                Check(trial.GetProperty("testDrive").GetBoolean() && trial.GetProperty("contacts").GetArrayLength() > 0 && trial.GetProperty("kills").GetArrayLength() == 0,"Verified current test-drive targets did not connect, or kills were fabricated.");
                surface.UpdateLayout(); bitmap = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth),(int)Math.Ceiling(surface.ActualHeight),96,96,PixelFormats.Pbgra32); bitmap.Render(surface);
                encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using(var file = File.Create(Path.Combine(images,"war-thunder-verified-trial.png"))) encoder.Save(file);
                var liveTimer = Get<System.Windows.Threading.DispatcherTimer>("warThunderTimer"); liveTimer.Stop();
                var observed = Get<WarThunderSnapshot>("warThunderSnapshot");
                var applySample = typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.NonPublic | BindingFlags.Instance)!;
                var time = DateTimeOffset.UtcNow;
                Field("warThunderKillPrimed").SetValue(window,false);
                var baselineEvent = new WarThunderHudEvent("damage",123456,10,"FixtureExactName (T-90M) 击毁了 Old baseline");
                applySample.Invoke(window,[observed with { Time = time.AddMilliseconds(-10), HudRecords = [baselineEvent] }]);
                Check(Get<GhostRadar>("radar").Kills.Count == 0,"Startup baseline was replayed.");
                var transient = observed with { Time = time, Vehicle = observed.Vehicle with { Valid = false }, HudRecords = [baselineEvent,new("damage",987654,100,"FixtureExactName (T-90M) 击毁了 Fixture target")] };
                applySample.Invoke(window,[transient]);
                var paused = await Call("radar.status");
                Check(paused.GetProperty("testDrive").GetBoolean() && !Get<GhostRadar>("radar").Connected && Get<GhostRadar>("radar").Contacts.All(x => x.Lost == null),"Transient vehicle loss disarmed the trial or invented Ghosts.");
                applySample.Invoke(window,[observed with { Time = time.AddMilliseconds(20), HudRecords = [] }]);
                Check(Get<GhostRadar>("radar").Kills.Count == 1 && Get<GhostRadar>("radar").Connected,"A kill received during suspension was lost on resume.");
                applySample.Invoke(window,[observed with { Time = time.AddMilliseconds(40), HudRecords = transient.HudRecords }]);
                Check(Get<GhostRadar>("radar").Kills.Count == 1,"Resumed event was counted twice.");
                liveTimer.Start();
                Field("warThunderBoundMap").SetValue(window,"fixture-prior-map"); await Task.Delay(650);
                var changed = await Call("radar.status"); Check(!changed.GetProperty("testDrive").GetBoolean() && changed.GetProperty("contacts").GetArrayLength() == 0,"Map transition did not revoke trial calibration.");
                window.Hide(); await Task.Delay(120); Check(!radarWindow.IsVisible,"Hiding the main tool left live telemetry on screen.");
                window.Show(); await Task.Delay(600); Check(radarWindow.IsVisible,"Restoring the tool lost the live panel.");
                await Call("radar.demo"); var demo = await Call("radar.status");
                Check(demo.GetProperty("mode").GetString() == "simulation" && !demo.GetProperty("live").GetBoolean(), "Demo and live polling overlapped.");
                await Call("radar.live",new { value = "on" });
                Check(!(await Call("radar.status")).GetProperty("playing").GetBoolean(),"Starting live mode left demo timer running.");
                await Call("radar.stop"); await Task.Delay(120);
                Check(!radarWindow.IsVisible && !(await Call("radar.status")).GetProperty("live").GetBoolean(),"Stop failed to hide/cancel live mode.");
                Console.WriteLine("PASS actual 8111 HUD connection, live-vs-demo capability, no invented enemies, noactivate/clickthrough, render, hide/restore, source switching and stop.");
                Console.WriteLine("Snapshots: " + images); return;
            }
            if (interactionOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Preference("CapsuleWidgets", new List<CapsuleWidget> { new() { Kind = "cpu" }, new() { Kind = "memory" }, new() { Kind = "lyrics", ShowLabel = false } });
                Preference("AutoCapsuleWidth", true); Preference("CapsuleWidth", 900d); Preference("CapsuleColumns", 0);
                await Call("hud.height.preset", new { value = "one" }); await Call("ui.mode", new { value = "capsule" }); await Task.Delay(330);
                Check(Math.Abs(window.ActualWidth - 280) < 2 && Math.Abs(window.ActualHeight - 40) < 2, "Preset inherited large automatic width.");
                await Snapshot("compact-capsule");
                var baseContent = Get<StackPanel>("BaseHudContent");
                void Pointer(bool enter) => Get<Border>("ShellBorder").RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = enter ? System.Windows.Input.Mouse.MouseEnterEvent : System.Windows.Input.Mouse.MouseLeaveEvent });
                Pointer(true); await Task.Delay(450);
                Check(Get<bool>("miniHudActive") && window.Height > 100 && window.Width >= 320, "Hover did not expand to micro HUD.");
                var pref = await Call("hud.widgets.status");
                Check(pref.GetProperty("height").GetDouble() == 40, "Hover overwrote the saved capsule size."); await Snapshot("hover-mini-hud");
                Pointer(false); await Task.Delay(650);
                Check(!Get<bool>("miniHudActive") && Math.Abs(window.Width - 280) < 2 && Math.Abs(window.Height - 40) < 2, "Leave did not smoothly restore capsule.");
                Preference("CapsuleWidth",680d); Preference("CapsuleHeight",56d); Preference("CapsuleRows",2);
                await Call("ui.mode",new { value="capsule" }); await Task.Delay(300);
                var wideBounds=new Rect(window.Left,window.Top,window.Width,window.Height);
                double wideFont=Get<CapsuleWidgetLayout>("widgetLayout").FontSize;
                Pointer(true); await Task.Delay(190);
                for(int sample=0;sample<9;sample++)
                {
                    Check(window.Width>=wideBounds.Width-.5,"Hover shrank a wide capsule instead of unfolding.");
                    Check(Math.Abs(Get<CapsuleWidgetLayout>("widgetLayout").FontSize-wideFont)<.01,"Hover scaled existing data typography.");
                    await Task.Delay(35);
                }
                Check(Get<bool>("miniHudActive") && window.Height>wideBounds.Height && Math.Abs(window.Top-wideBounds.Top)<1,"Wide capsule failed to expand from its existing top anchor.");
                Check(Math.Abs(Get<Grid>("CompactHeader").Height-54)<.1 && baseContent.Opacity>.99,"Hover collapsed header rows or faded/scaled the data strip.");
                Pointer(false); await Task.Delay(650);
                Check(Math.Abs(window.Width-680)<1 && Math.Abs(window.Height-56)<1,"Wide capsule did not return to saved dimensions.");
                await Call("hud.height.preset",new { value="one" }); await Task.Delay(300);
                Pointer(true); await Task.Delay(450);
                Get<StackPanel>("MiniHudContent").RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                await Task.Delay(330); Check(!Get<bool>("miniHudActive") && !(bool)preferences.GetType().GetProperty("Compact")!.GetValue(preferences)!, "Mini HUD click did not open the full panel.");
                await Snapshot("click-full-panel"); await Call("ui.mode", new { value = "capsule" }); await Task.Delay(330);
                var idleBounds = new Rect(window.Left, window.Top, window.Width, window.Height);
                await Call("ambient.configure", new { enabled = "on", pointer = "off", glow = "on", privacy = "on", quiet = "off" });
                await Call("ambient.context", new { value = "focus" });
                await Call("information.publish", new { category = "system", source = "system:fixture", title = "独立通知", body = "完整正文独立显示，不占用数据胶囊。", level = "important" }); await Task.Delay(350);
                Window floating(string name) => Get<Window>(name);
                Check(floating("notificationHud").IsVisible && floating("notificationEdge").IsVisible, "Independent notice and edge must coexist.");
                Check(new Rect(window.Left,window.Top,window.Width,window.Height) == idleBounds && baseContent.Opacity == 1, "Notification modified the data capsule.");
                Check(Get<Grid>("UnifiedHudHost").Parent is Border, "Notification host is still inside the data window.");
                var card = floating("notificationHud"); var edgeWindow = floating("notificationEdge");
                long Style(Window w) => ClipNative.GetWindowLongPtrW(new System.Windows.Interop.WindowInteropHelper(w).Handle, -20).ToInt64();
                Check((Style(card) & 0x08000000) != 0 && (Style(edgeWindow) & 0x08000000) != 0, "Notification surfaces can activate on arrival.");
                await Call("ambient.open"); await Task.Delay(350);
                await Call("information.snapshot", new { path = Path.Combine(images, "independent-notice-detail.png") });
                Check(card.Height >= 300 && new Rect(window.Left,window.Top,window.Width,window.Height) == idleBounds, "Details grew the data capsule.");
                for (int i = 0; i < 5; i++)
                {
                    await Call("information.publish", new { source = "fixture", title = "连续更新 " + i, body = "独立卡片复用", level = "important" });
                    await Task.Delay(70);
                }
                await Task.Delay(300); Check(ReferenceEquals(card, floating("notificationHud")), "Continuous messages replaced the notification window.");
                await Call("ambient.retreat"); await Task.Delay(75); await Call("ambient.open"); await Task.Delay(330);
                Check(ReferenceEquals(card, floating("notificationHud")) && card.Height >= 300 && new Rect(window.Left,window.Top,window.Width,window.Height) == idleBounds, "Interrupted retreat reset the data capsule or replaced the notice.");
                var dp = VisualTreeHelper.GetDpi(card); ClipNative.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(card).Handle, out var nativeCard);
                Check(Math.Abs((nativeCard.Right-nativeCard.Left) - card.ActualWidth*dp.DpiScaleX) < 3 && Math.Abs((nativeCard.Bottom-nativeCard.Top) - card.ActualHeight*dp.DpiScaleY) < 3, "Detached card native geometry remained clipped.");
                await Call("ui.motion", new { value = "off" }); await Call("ambient.retreat"); await Call("ambient.open"); await Task.Delay(80);
                Check(card.Height >= 300 && new Rect(window.Left,window.Top,window.Width,window.Height) == idleBounds, "Reduced motion failed to commit the detached layout.");
                window.Hide(); await Task.Delay(120); Check(!card.IsVisible && !edgeWindow.IsVisible, "Hide left notification surfaces on screen.");
                window.Show(); await Task.Delay(160); await Call("ambient.read"); await Task.Delay(300);
                Check(!card.IsVisible && !edgeWindow.IsVisible, "Read left stale notification windows.");
                Console.WriteLine("PASS compact preset, real hover enter/leave, temporary geometry, click to full panel, separate notice+edge, stable data bounds, noactivate styles, interrupted reuse, native geometry, hide/read lifecycle.");
                Console.WriteLine("Snapshots: " + images); return;
            }
            if (heightsOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Preference("CapsuleWidgets", new List<CapsuleWidget> { new() { Kind = "cpu" }, new() { Kind = "memory" } });
                Preference("CapsuleColumns", 0); Preference("CapsuleWidth", 680d);
                Preference("CapsuleBaseFont", 27d); Preference("CapsuleScaleFont", true);
                Get<Button>("CapsuleOneRowButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Call("ui.mode", new { value = "capsule" }); await Task.Delay(300);
                var one = await Call("hud.widgets.status");
                Check(one.GetProperty("layout").GetProperty("rows").GetInt32() == 1 && Math.Abs(window.ActualHeight - 40) < 2, "One-line preset did not override wide automatic rows/height.");
                Check(one.GetProperty("font").GetDouble() == 13 && !one.GetProperty("scale").GetBoolean() && one.GetProperty("layout").GetProperty("fontSize").GetDouble() == 13, "One-line preset did not apply its font.");
                Preference("CapsuleWidth", 260d);
                Get<Button>("CapsuleTwoRowsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Call("ui.mode", new { value = "capsule" }); await Task.Delay(300);
                var two = await Call("hud.widgets.status");
                Check(two.GetProperty("layout").GetProperty("rows").GetInt32() == 2 && Math.Abs(window.ActualHeight - 56) < 2, "Two-line preset failed on a narrow capsule.");
                Check(two.GetProperty("font").GetDouble() == 12 && !two.GetProperty("scale").GetBoolean() && two.GetProperty("layout").GetProperty("fontSize").GetDouble() == 12, "Two-line preset did not apply its font.");
                var loaded = preferences.GetType().GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
                Check((int)loaded.GetType().GetProperty("CapsuleRows")!.GetValue(loaded)! == 2 && (double)loaded.GetType().GetProperty("CapsuleHeight")!.GetValue(loaded)! == 56, "Height preset was not persisted.");
                Check((double)loaded.GetType().GetProperty("CapsuleBaseFont")!.GetValue(loaded)! == 12 && !(bool)loaded.GetType().GetProperty("CapsuleScaleFont")!.GetValue(loaded)!, "Preset typography did not persist.");
                await Call("hud.widgets.configure", new { font = "11" });
                Check((await Call("hud.widgets.status")).GetProperty("layout").GetProperty("fontSize").GetDouble() == 11, "Preset prevented manual font adjustment.");
                await Call("hud.height.preset", new { value = "auto" }); await Task.Delay(300);
                var automatic = await Call("hud.widgets.status");
                Check(automatic.GetProperty("rows").GetInt32() == 0 && automatic.GetProperty("layout").GetProperty("rows").GetInt32() == 1 && Math.Abs(window.ActualHeight - 40) < 2, "Automatic rows did not restore narrow layout.");
                Check(automatic.GetProperty("font").GetDouble() == 12 && automatic.GetProperty("scale").GetBoolean(), "Auto preset did not restore responsive typography.");
                Console.WriteLine("PASS height/font preset buttons, rendered one/two-line typography, persistence, manual font adjustment and automatic restore."); return;
            }
            if (companionOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                var modules = new List<CapsuleWidget> { new() { Kind = "cpu" }, new() { Kind = "lyrics", ShowLabel = false }, new() { Kind = "memory" }, new() { Kind = "clock" } };
                var narrow = CapsuleWidgets.Arrange(modules, 260, 40);
                var wide = CapsuleWidgets.Arrange(modules, 680, 40);
                Check(narrow.Rows == 1 && !narrow.HorizontalOverflow && wide.Rows == 2, "Capsule must use one/two lines without whole-strip scrolling.");
                Check(wide.FontSize > narrow.FontSize && wide.Cells.Length == 4 && narrow.Cells.Length < 4, "Visible capacity or adaptive typography incorrect.");
                var fixedSize = CapsuleWidgets.Arrange([new() { FontScale = 2 }, new()], 680, 40, autoHeight: false);
                Check(fixedSize.ContentHeight <= 32 && fixedSize.FontSize * 2 * 1.4 + 4 <= fixedSize.RowHeight + .1, "Two-line fixed-height clipping.");
                Preference("CapsuleWidgets", modules); Preference("CapsuleWidth", 680d); Preference("CapsuleHeight", 40d);
                Preference("CapsuleColumns", 0); Preference("CapsuleAutoHeight", true); Preference("ScrollOverflow", true);
                Field("lyricSummary").SetValue(window, "这是一句足够长的歌词，只允许这一个模块独立滚动，不移动 CPU 内存或时间，也不影响原有数据位置。重复歌词重复歌词重复歌词重复歌词");
                await Call("ui.mode", new { value = "capsule" }); await Task.Delay(320);
                var baseContent = Get<StackPanel>("BaseHudContent"); var header = Get<Grid>("CompactHeader");
                var anchor = baseContent.PointToScreen(new Point(0, 0)); double idleHeight = window.Height;
                var views = Get<Dictionary<string, (TextBlock Label, TextBlock Value, Grid Viewport, TranslateTransform Transform)>>("widgetViews");
                Check(views.Count == 4 && views[modules[1].Id].Transform.HasAnimatedProperties, "Lyrics did not scroll independently.");
                Check(!views[modules[0].Id].Transform.HasAnimatedProperties && !Get<TranslateTransform>("widgetStripTranslate").HasAnimatedProperties, "Stationary modules are scrolling.");
                await Call("ambient.configure", new { enabled = "on", pointer = "off", glow = "on", privacy = "on", quiet = "off" });
                await Call("ambient.context", new { value = "focus" });
                string fullBody = "授权后的完整通知正文，隐私选项只遮住预览，主动打开详情必须可以查看。" + new string('详', 1100);
                await Call("information.publish", new { category = "system", source = "system:ChatGPT-fixture", title = "原通知标题", body = fullBody, level = "important" });
                await Task.Delay(340);
                Check(baseContent.Opacity > .99 && baseContent.IsHitTestVisible && window.Height > idleHeight, "Notification replaced or hid the data capsule.");
                Check((baseContent.PointToScreen(new Point(0, 0)) - anchor).Length < 2, "Data capsule moved on notification arrival.");
                await Snapshot("companion-unread");
                await Call("ambient.open"); await Task.Delay(340);
                IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
                {
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                    {
                        var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match;
                        foreach (var nested in Descendants<T>(child)) yield return nested;
                    }
                }
                Check(Descendants<TextBlock>(Get<Grid>("UnifiedHudHost")).Any(x => x.Text.Contains(fullBody)), "Explicit details still hide/truncate the authorized body.");
                Check(baseContent.Opacity > .99 && views[modules[1].Id].Transform.HasAnimatedProperties, "Details interrupted the data or lyric capsule.");
                Check(Descendants<Button>(Get<Grid>("UnifiedHudHost")).Any(x => x.Content?.ToString() == "Windows 原通知／回复"), "Native reply handoff missing for system notifications.");
                var fullText = Descendants<TextBlock>(Get<Grid>("UnifiedHudHost")).First(x => x.Text.Contains(fullBody) && x.TextWrapping == TextWrapping.Wrap);

                Check(fullText.ActualHeight > 80, $"Body failed to wrap: {fullText.ActualWidth}x{fullText.ActualHeight}.");
                Check(wide.Cells.Any(x => x.Row == 1), "Second row was allocated but never populated.");
                await Snapshot("companion-full-details");
                await Call("ambient.retreat"); await Task.Delay(220);
                await Call("information.publish", new { source = "ChatGPT fixture", title = "动画中抵达的新消息", body = "第二条正文", level = "important" });
                await Call("ambient.open"); await Task.Delay(340);
                Check(baseContent.Opacity > .99 && Windows.Count == windows, "Interrupted companion created another window or hid data.");
                await Call("information.clear"); await Task.Delay(340);
                Check(Math.Abs(window.Height - idleHeight) < 2, $"Cleared companion failed to restore data dimensions: {window.Height} vs {idleHeight}.");
                await Call("ambient.configure", new { enabled = "off" });
                await Call("ui.mode", new { value = "expanded" }); await Task.Delay(300);
                await Call("hud.preview", new { type = "message", title = "展开设置时收到通知", body = "通知区域仍须完整放进工作区", seconds = "3" }); await Task.Delay(300);
                var noticeHost = Get<Grid>("UnifiedHudHost");
                Check(noticeHost.Margin.Top + noticeHost.Height <= window.ActualHeight + 2, "Expanded settings clipped the companion below the window.");
                await Snapshot("expanded-settings-companion");
                Console.WriteLine("PASS one/two rows, capacity, font fit, independent lyrics, data coexistence/anchor, private preview/full details, interrupted updates, idle restore and expanded settings bounds.");
                Console.WriteLine("Snapshots: " + images); return;
            }
            if (widgetsOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                var layoutSmall = CapsuleWidgets.Arrange([new() { Kind = "cpu" }, new() { Kind = "memory" }], 200, 40);
                var layoutWide = CapsuleWidgets.Arrange([new() { Kind = "cpu" }, new() { Kind = "memory" }], 1000, 40);
                Check(layoutWide.FontSize > layoutSmall.FontSize && layoutWide.Cells.Any(x => x.Row == 1) && !layoutSmall.HorizontalOverflow && layoutSmall.Rows == 1 && layoutWide.Rows == 2, "Responsive font, columns or narrow overflow calculation failed.");
                var fixedLayout = CapsuleWidgets.Arrange([new() { Kind = "cpu", FontScale = 2 }], 1000, 40, autoHeight: false);
                Check(fixedLayout.RowHeight <= 40 && !fixedLayout.StackedLabels, "Fixed-height modules would be cut in half.");
                var initial = await Call("hud.widgets.status");
                foreach (var item in initial.GetProperty("items").EnumerateArray().ToArray()) await Call("hud.widget.remove", new { id = item.GetProperty("id").GetString() });
                Check((await Call("hud.widgets.status")).GetProperty("items").GetArrayLength() == 0, "Removing all modules silently restored a preset.");
                var picker = Get<ComboBox>("CapsuleWidgetPicker");
                picker.SelectedItem = CapsuleWidgets.Catalog.First(x => x.Kind == "cpu");
                Get<Button>("CapsuleWidgetAddButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(80);
                string cpuId = (await Call("hud.widgets.status")).GetProperty("items")[0].GetProperty("id").GetString()!;
                await Call("hud.widget.add", new { kind = "memory" });
                var clock = await Call("hud.widget.add", new { kind = "clock" }); string clockId = clock.GetProperty("id").GetString()!;
                await Call("hud.widget.add", new { kind = "media" }); await Call("hud.widget.add", new { kind = "unread" });
                Preference("CapsuleWidth", 200d); Preference("CapsuleHeight", 40d); await Call("ui.mode", new { value = "capsule" }); await Task.Delay(310);
                var small = await Call("hud.widgets.status"); double smallFont = small.GetProperty("layout").GetProperty("fontSize").GetDouble();
                Preference("CapsuleWidth", 1000d); await Call("ui.mode", new { value = "capsule" }); await Task.Delay(320);
                var wide = await Call("hud.widgets.status");
                Check(wide.GetProperty("layout").GetProperty("fontSize").GetDouble() > smallFont && wide.GetProperty("layout").GetProperty("columns").GetInt32() > 1, "Widening changed only the border.");
                Check(Get<Grid>("widgetGrid").Children.Count == 5 && Get<ScrollViewer>("CapsuleWidgetViewport").ActualWidth > 700, "Actual module layout lost selected items or viewport width.");
                var views = Get<Dictionary<string, (TextBlock Label, TextBlock Value, Grid Viewport, TranslateTransform Transform)>>("widgetViews");
                double cpuFont = views[cpuId].Value.FontSize;
                await Call("hud.widget.configure", new { id = clockId, fontScale = "1.5", span = "2", label = "off" });
                Check(Math.Abs(views[clockId].Value.FontSize / views[cpuId].Value.FontSize - 1.5) < .1 && views[clockId].Label.Visibility == Visibility.Collapsed, "Per-module font or label leaked into other modules.");
                await Call("hud.widget.move", new { id = clockId, index = "0" });
                Check((await Call("hud.widgets.status")).GetProperty("items")[0].GetProperty("id").GetString() == clockId, "Module reorder failed.");
                await Call("hud.widgets.configure", new { columns = "2" }); await Task.Delay(310);
                Check((await Call("hud.widgets.status")).GetProperty("layout").GetProperty("columns").GetInt32() == 2, "Explicit columns ignored.");
                await Snapshot("modular-wide");
                await Call("hud.widgets.configure", new { autoHeight = "off" }); await Task.Delay(310);
                Check(window.Height <= 42, "Fixed module height was not respected.");
                await Call("hud.widgets.configure", new { autoHeight = "on", columns = "0" });
                var stored = Get<object>("preferences").GetType().GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
                var storedItems = (List<CapsuleWidget>)stored.GetType().GetProperty("CapsuleWidgets")!.GetValue(stored)!;
                Check(storedItems.Count == 5 && storedItems[0].Id == clockId && storedItems[0].Span == 2 && !storedItems[0].ShowLabel, "Module instances or customization did not persist.");
                await Call("hud.preview", new { type = "message", title = "大胶囊中的消息排版", body = "字号、图标和间距随宽度调整。", seconds = "2" }); await Task.Delay(310); await Snapshot("modular-notification-scale");
                Check(window.Height > 100 && Windows.Count == windows, "Notification typography did not scale within the existing container.");
                Console.WriteLine("PASS targeted module add/remove/reorder, empty state, font growth, responsive/explicit columns, per-instance font/span/label, fixed height and persistence");
                Console.WriteLine("Snapshots: " + images); return;
            }
            if (clippingOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                void CheckClipping(string phase)
                {
                    nint hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                    ClipNative.GetWindowRect(hwnd, out var native);
                    nint region = ClipNative.CreateRectRgn(0, 0, 0, 0);
                    try
                    {
                        Check(ClipNative.GetWindowRgn(hwnd, region) > 0, "Missing native clip"); ClipNative.GetRgnBox(region, out var cut);
                        var clip = Get<Grid>("Shell").Clip.Bounds;
                        var dpi = VisualTreeHelper.GetDpi(window);
                        var morph = Get<object>("hudMorph");
                        var target = morph.GetType().GetProperty("Target", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(morph)!;
                        var currentTarget = (Rect)target.GetType().GetProperty("Bounds")!.GetValue(target)!;
                        Check(Math.Abs(window.ActualWidth - currentTarget.Width) <= 2 && Math.Abs(window.ActualHeight - currentTarget.Height) <= 2,
                            $"{phase}: layout remained {window.ActualWidth}x{window.ActualHeight}, target {currentTarget.Width}x{currentTarget.Height}");
                        Check(Math.Abs((native.Right - native.Left) - currentTarget.Width * dpi.DpiScaleX) <= 3 && Math.Abs((native.Bottom - native.Top) - currentTarget.Height * dpi.DpiScaleY) <= 3,
                            $"{phase}: native size differs from target at DPI {dpi.DpiScaleX}");
                        Check(Math.Abs((cut.Right - cut.Left) - (native.Right - native.Left)) <= 2 && Math.Abs((cut.Bottom - cut.Top) - (native.Bottom - native.Top)) <= 2,
                            $"{phase}: stale native clip {cut.Right - cut.Left}x{cut.Bottom - cut.Top}, window {native.Right - native.Left}x{native.Bottom - native.Top}");
                        Check(Math.Abs(clip.Width - window.ActualWidth) < 2 && Math.Abs(clip.Height - window.ActualHeight) < 2, $"{phase}: stale WPF clip {clip}, actual {window.ActualWidth}x{window.ActualHeight}");
                    }
                    finally { ClipNative.DeleteObject(region); }
                }
                await Call("ambient.configure", new { enabled = "on", pointer = "off", glow = "on", quiet = "off" });
                await Call("ambient.context", new { value = "focus" });
                for (int i = 0; i < 8; i++)
                {
                    await Call("information.publish", new { source = "裁剪定位", title = "第 " + i + " 条完整通知，检查文字和窗口是否同时展开", body = "正文应在本次形变结束时完整显示，不等待下一秒刷新。", level = "important" });
                    await Task.Delay(260); await Call("ambient.open"); await Task.Delay(i % 2 == 0 ? 75 : 130);
                    await Call("hud.detail", new { value = "on" });
                    await Task.Delay(320); CheckClipping("expanded-" + i);
                    await Call("ambient.retreat"); await Task.Delay(190); CheckClipping("retreat-" + i);
                }
                await Call("ambient.configure", new { enabled = "off" }); await Call("information.clear");
                foreach (var size in new[] { (160d, 40d), (680d, 40d), (200d, 200d), (1000d, 120d) })
                {
                    Preference("CapsuleWidth", size.Item1); Preference("CapsuleHeight", size.Item2);
                    await Call("ui.mode", new { value = "capsule" }); await Task.Delay(310);
                    await Call("hud.preview", new { type = "message", title = "宽高变化中的完整通知", body = "尺寸变化不应留下半个裁剪区域", seconds = "2" });
                    await Task.Delay(310); CheckClipping("custom-size-" + size);
                    await Call("information.clear"); await Task.Delay(330);
                }
                Preference("AutoCapsuleWidth", true); Preference("CapsuleContent", "hud");
                void Summary(string text)
                {
                    Preference("CapsuleWidgets", new List<CapsuleWidget> { new() { Kind = "cpu" }, new() { Kind = "media" }, new() { Kind = "clock" } });
                    var stateType = typeof(MainWindow).Assembly.GetType("HoverHub.App.MediaState")!;
                    var state = Activator.CreateInstance(stateType, ["fixture", "fixture", text, "", "Playing", true, true, true, true, true, "", 0d])!;
                    var states = Array.CreateInstance(stateType, 1); states.SetValue(state, 0); Field("mediaStates").SetValue(window, states);
                    typeof(MainWindow).GetMethod("UpdateSummary", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                }
                Summary(new string('W', 100)); await Task.Delay(310);
                await Call("hud.preview", new { type = "message", title = "自适应宽度变化时完整显示", seconds = "3" });
                for (int i = 0; i < 5; i++) { await Task.Delay(55); Summary(i % 2 == 0 ? "CPU 1%" : new string('W', 100)); }
                await Task.Delay(320); CheckClipping("automatic-width-redirection");
                await Call("hud.performance", new { value = "on" }); await Task.Delay(50); CheckClipping("no-animation-native-commit");
                Console.WriteLine("PASS targeted native/WPF clipping after edge expansion, redirection and retreat, with periodic status refresh stopped");
                return;
            }
            string Cover(string name, Color color)
            {
                var visual = new DrawingVisual(); using (var dc = visual.RenderOpen()) { dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, 64, 64)); dc.DrawEllipse(Brushes.White, null, new Point(32, 32), 15, 15); }
                var bitmap = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); string file = Path.Combine(images, name + ".png"); using var stream = File.Create(file); encoder.Save(stream); return file;
            }
            string red = Cover("red-cover", Colors.IndianRed), blue = Cover("blue-cover", Colors.SteelBlue);
            await Call("hud.preview", new { type = "music", title = "第一首", body = "原创测试歌手", cover = red, seconds = "2" });
            await Task.Delay(95); double halfway = window.Width;
            Check(halfway > idle.Width && halfway < 270, $"Expansion jumped instead of interpolating: {halfway}");
            await Call("hud.preview", new { type = "music", title = "更长的第二首歌曲标题，用来验证连续尺寸形变", body = "第二位原创歌手", cover = blue, seconds = "2" });
            Check(Math.Abs(window.Width - halfway) < 6, "Redirect reset width to its initial or final value.");
            Check(Get<Grid>("UnifiedHudHost").Children.Count <= 2, "Interrupted content transitions queued extra layers.");
            await Task.Delay(90);
            Check(window.Width > halfway, "Redirect did not continue toward the new width.");
            for (int i = 3; i <= 10; i++)
            {
                double before = window.Width;
                await Call("hud.preview", new { type = "music", title = $"第 {i} 首原创曲目" + (i % 2 == 0 ? "，长标题测试" : ""), body = "连续切歌测试", cover = i % 2 == 0 ? blue : red, seconds = "2" });
                Check(Math.Abs(window.Width - before) < 6 && Windows.Count == windows, "Rapid music change reset geometry or created another window.");
                await Task.Delay(65);
            }
            await Task.Delay(260);
            var status = await Call("hud.presentation.status");
            Check(status.GetProperty("current").GetProperty("title").GetString()!.StartsWith("第 10 首") && status.GetProperty("channels").GetArrayLength() == 1, "Latest music was replaced by an older queued track.");
            Check(status.GetProperty("hwnd").GetString() == handle && !status.GetProperty("transitioning").GetBoolean(), "Container identity changed or idle clocks kept running.");
            string latestId = status.GetProperty("current").GetProperty("id").GetString()!;
            Check(Get<Dictionary<string, ImageSource>>("hudArtwork").ContainsKey(latestId), "Bounded artwork cache evicted the newest cover during rapid switching.");
            await Snapshot("music-latest");
            Console.WriteLine("PASS 10 rapid songs: same HWND, latest-only channel, bounded crossfade layers, interpolated and redirected geometry");
            await Call("information.clear"); await Task.Delay(350);
            double stableCenter = window.Left + window.Width / 2;
            for (int i = 1; i <= 5; i++)
            { await Call("information.publish", new { source = "原创消息来源", title = $"消息 {i}", body = "同一 HUD 更新摘要，历史保留全部消息。", level = "important", seconds = "3" }); await Task.Delay(55); }
            await Task.Delay(260); status = await Call("hud.presentation.status");
            Check(status.GetProperty("current").GetProperty("title").GetString() == "消息 5", "Message summary is stale.");
            Check(Math.Abs(window.Left + window.Width / 2 - stableCenter) < 3 && Windows.Count == windows, "Message bursts moved the anchor or created another capsule.");
            Check((await Call("information.history")).GetArrayLength() == 5, "Aggregation lost message history.");
            double oldRadius = status.GetProperty("visual").GetProperty("radius").GetDouble();
            await Call("ui.corners", new { value = "0" });
            var cornerState = await Call("hud.presentation.status");
            Check(cornerState.GetProperty("visual").GetProperty("radius").GetDouble() > oldRadius - 3, "Corner setting snapped: before=" + oldRadius + ", after=" + cornerState);
            await Task.Delay(110); double radius = (await Call("hud.presentation.status")).GetProperty("visual").GetProperty("radius").GetDouble();
            Check(radius > 0 && radius < oldRadius, "Corner radius did not interpolate: " + radius + "; " + await Call("hud.presentation.status"));
            await Call("ui.corners", new { value = "100" }); await Call("hud.detail", new { value = "on" }); await Task.Delay(95);
            Check(window.Height > 76 && window.Height < 360, "Detail appeared as an instant independent rectangle.");
            await Task.Delay(250); await Snapshot("message-detail");
            await Call("hud.detail", new { value = "off" }); await Task.Delay(85);
            double shrinkingHeight = window.Height;
            await Call("hud.preview", new { type = "message", title = "收缩途中更新", body = "从当前视觉状态继续", seconds = "3" });
            Check(Math.Abs(window.Height - shrinkingHeight) < 6, "New event reset a running shrink animation.");
            await Task.Delay(250);
            await Call("information.clear"); await Task.Delay(110); double shrinkingWidth = window.Width;
            await Call("hud.preview", new { type = "message", title = "返回待机途中重新展开的较长消息", seconds = "1" });
            Check(Math.Abs(window.Width - shrinkingWidth) < 6, "Reversing idle shrink jumped to a default size.");
            await Task.Delay(1550); status = await Call("hud.presentation.status");
            Check(status.GetProperty("kind").GetString() == "Idle" && Math.Abs(window.Width - idle.Width) < 2, "Automatic dwell did not return naturally to idle.");
            Console.WriteLine("PASS five-message aggregation, stable anchor, continuous corners, inline detail and shrink/reopen interruption");
            await Call("information.clear"); await Call("ambient.configure", new { enabled = "on", pointer = "off", glow = "on", quiet = "off" }); await Call("ambient.context", new { value = "focus" });
            await Call("information.publish", new { source = "边缘测试", title = "待处理消息", level = "important" }); await Task.Delay(400);
            Check((await Call("hud.presentation.status")).GetProperty("kind").GetString() == "AmbientGlow" && Windows.Count == windows, "Edge glow created a separate window.");
            await Call("ambient.open"); await Task.Delay(95); Check(window.Width > 6 && Windows.Count == windows, "Edge-to-detail continuity lost the main container.");
            await Task.Delay(250); await Snapshot("edge-detail");
            await Call("ambient.retreat"); await Task.Delay(180); Check(window.Width < 9, "Fast retreat did not interrupt the detail.");
            await Call("ambient.read"); await Call("ambient.configure", new { enabled = "off" }); await Call("information.clear"); await Task.Delay(300);
            await Call("hud.performance", new { value = "on" });
            await Call("hud.preview", new { type = "volume", title = "音量 50%", seconds = "1" });
            Check(!(await Call("hud.presentation.status")).GetProperty("transitioning").GetBoolean(), "Low performance mode still created animation clocks.");
            await Call("hud.performance", new { value = "off" }); await Call("ui.motion", new { value = "off" });
            await Call("hud.preview", new { type = "music", title = "减少动态效果", seconds = "1" });
            Check(!(await Call("hud.presentation.status")).GetProperty("transitioning").GetBoolean(), "Reduced motion still animated.");
            Check(Windows.Count == windows && (await Call("system.status")).GetProperty("focus").GetProperty("overlayActivations").GetInt64() == 0, "HUD animations activated or created a notification window.");
            Console.WriteLine("PASS shared edge/peek/detail/retreat, low performance/reduced motion and zero unexpected activation");
            Console.WriteLine("Snapshots: " + images);
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
        finally
        {
            if (window != null) { typeof(MainWindow).GetField("closing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, true); window.Close(); }
            foreach (string file in files) { string path = Path.Combine(data, file); if (backup[file] is byte[] bytes) File.WriteAllBytes(path, bytes); else if (File.Exists(path)) File.Delete(path); }
            Shutdown();
        }
    }
}

internal static class ClipNative
{
    [DllImport("user32.dll")] internal static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out Rect rectangle);
    [DllImport("user32.dll")] internal static extern int GetWindowRgn(nint hwnd, nint region);
    [DllImport("gdi32.dll")] internal static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] internal static extern int GetRgnBox(nint region, out Rect rectangle);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(nint region);
}

internal sealed class MinimapImageHandler : System.Net.Http.HttpMessageHandler
{
    internal int Reads;
    protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken ct)
    {
        if(request.RequestUri!.AbsolutePath!="/map.img") throw new Exception("Unexpected map request.");
        Reads++; await Task.Delay(60,ct);
        var bitmap=BitmapSource.Create(2,2,96,96,PixelFormats.Bgr32,null,new byte[]{40,60,30,0,70,90,40,0,70,90,40,0,40,60,30,0},8);
        var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var data=new MemoryStream(); encoder.Save(data);
        return new(System.Net.HttpStatusCode.OK) { Content=new System.Net.Http.ByteArrayContent(data.ToArray()) };
    }
}

sealed class RecordingCopilotSpeech : ICopilotSpeech
{
    internal List<string> Texts=[]; internal int Cancelled;
    public async Task SpeakAsync(string text,int volume,CancellationToken ct)
    { Texts.Add(text); try { await Task.Delay(10000,ct); } catch(OperationCanceledException) { Cancelled++; throw; } }
    public Task<string> ListenAsync(CancellationToken ct)=>Task.FromResult("");
}
sealed class TestCopilotProvider : ILLMProvider
{
    internal int Calls; internal bool Malicious; internal CopilotContext? Last;
    public Task<CopilotProviderResult> CompleteAsync(CopilotContext context,CancellationToken ct)
    {
        Calls++; Last=context;
        return Task.FromResult(new CopilotProviderResult(new("answer",Malicious ? "前方500米有敌人" : "稳住节奏。","calm",true,["recent_kills"]),"ok",1));
    }
}
