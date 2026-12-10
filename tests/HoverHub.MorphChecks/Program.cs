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
    private static bool runwayOnly;
    private static bool behaviorOnly;
    private static bool attitudeOnly;
    private static bool tileGalleryOnly;
    private static bool islandOnly,ambientKitOnly,motionStabilityOnly,contentSizingOnly,lyricScrollOnly;
    private static bool copilotOnly;
    private static bool voiceOnly;
    private static bool aircraftImportOnly;
    private static bool stateLaneOnly;
    private static bool authoringOnly;
    private static bool combatFeedbackOnly;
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
    private static IEnumerable<T> FindVisual<T>(DependencyObject root) where T:DependencyObject
    {for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var child=VisualTreeHelper.GetChild(root,i);if(child is T typed)yield return typed;foreach(var nested in FindVisual<T>(child))yield return nested;}}
    [STAThread]
    public static void Main(string[] args)
    {
        mapMarkersOnly = args.Contains("--map-markers");
        tileGalleryOnly = args.Contains("--tile-gallery");
        runwayOnly = args.Contains("--runway");
        behaviorOnly = args.Contains("--behavior");
        attitudeOnly = args.Contains("--attitude");
        islandOnly = args.Contains("--island");ambientKitOnly=args.Contains("--ambient-kit");motionStabilityOnly=args.Contains("--motion-stability");
        lyricScrollOnly=args.Contains("--lyrics-scroll");
        contentSizingOnly=args.Contains("--content-sizing");
        copilotOnly = args.Contains("--copilot");
        voiceOnly = args.Contains("--voice");
        aircraftImportOnly = args.Contains("--aircraft-import");
        stateLaneOnly = args.Contains("--state-lane");
        authoringOnly = args.Contains("--authoring");
        combatFeedbackOnly = args.Contains("--combat-feedback");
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
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WheelRect{public int Left,Top,Right,Bottom;public int Width=>Right-Left;public int Height=>Bottom-Top;}
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowRect")]
    private static extern bool NativeWheelRect(nint hwnd,out WheelRect rect);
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
            if(combatFeedbackOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();Get<System.Windows.Threading.DispatcherTimer>("copilotTimer").Stop();Preference("CopilotEnabled",false);Preference("HudFeedbackSeconds",1.2d);
                Preference("CapsuleWidth",520d);Preference("CapsuleHeight",60d);typeof(MainWindow).GetMethod("ResizeAppearance",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[false]);await Task.Delay(150);
                await Call("information.publish",new{title="检查另一台电脑生成的内容",body="模块编辑器已打开。现在可以逐项添加、排序和调整组件；通知详情沿用同一个 HUD 向下展开。",level="important",seconds="6"});await Task.Delay(420);await Snapshot("notification-refined");
                int history=Get<InformationCenter>("information").History.Count;await Call("hud.feedback",new{title="Over G!",body="7.5 G"});await Task.Delay(350);
                Check(Get<HudNotice>("unifiedNotice").Transient&&Get<InformationCenter>("information").History.Count==history,"Feedback entered history or failed to use main HUD");Check(window.Width>=519&&window.Height>=59,"Feedback shrank the user's existing capsule");await Snapshot("flight-feedback");
                Field("capsulePointerInside").SetValue(window,true);await Task.Delay(1500);
                typeof(MainWindow).GetMethod("RefreshUnifiedHud",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[true,false]);
                Check(!Get<HudNotice>("unifiedNotice").Transient,"Hover/scroll clock kept short feedback alive");
                Check(Get<InformationCenter>("information").History.Count==history,"Feedback polluted notification history");
                Field("capsulePointerInside").SetValue(window,false);await Call("hud.combat.configure",new{markerSeconds=.2,infoSeconds=.8,marker="diamond",infoIcon="star"});await Call("hud.combat.preview",new{rating="streak5"});await Task.Delay(120);
                var fx=Get<Window>("combatFeedbackWindow");Check(fx.IsVisible&&!fx.ShowActivated&&!fx.IsHitTestVisible,"Combat overlay can steal focus or mouse input");
                var bitmap=new RenderTargetBitmap((int)fx.Width,(int)fx.Height,96,96,PixelFormats.Pbgra32);bitmap.Render(fx);var pixels=new byte[(int)fx.Width*(int)fx.Height*4];bitmap.CopyPixels(pixels,(int)fx.Width*4,0);int transparent=Enumerable.Range(0,pixels.Length/4).Count(i=>pixels[i*4+3]==0);Check(transparent>pixels.Length/4*.65&&pixels[3]==0,"Combat effect retained a background panel");var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(Path.Combine(images,"combat-marker.png")))png.Save(stream);

                Grid Layer(string name)=>(Grid)fx.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(fx)!;
                await Task.Delay(200);Check(fx.IsVisible&&Layer("markerLayer").Opacity==0&&Layer("infoLayer").Opacity>0,"Marker/info lifetimes are coupled");
                await Task.Delay(600);Check(!fx.IsVisible,"Combat information failed to expire");
                await Call("hud.combat.configure",new{markerSeconds=.9,infoSeconds=.4});await Call("hud.combat.preview");await Task.Delay(500);
                Check(fx.IsVisible&&Layer("infoLayer").Opacity==0&&Layer("markerLayer").Opacity>0,"Short info hid longer marker");
                await Call("hud.combat.preview");await Task.Delay(500);Check(fx.IsVisible,"Old animation hid newest effect");await Task.Delay(500);Check(!fx.IsVisible,"Newest marker did not expire");
                var rejected=await router.ExecuteAsync(CommandRequest.Create("hud.combat.configure",new{markerSeconds=-1}));Check(!rejected.Success,"Invalid duration accepted");
                Check((await Call("hud.combat.status")).GetProperty("options").GetProperty("markerSeconds").GetDouble()==.9,"Rejected options modified preferences");
                string custom=Path.Combine(images,"combat-marker.png");await Call("hud.combat.configure",new{markerImage=custom});await Call("hud.combat.preview");await Task.Delay(90);Check(fx.IsVisible,"Custom PNG failed");
                string invalid=Path.Combine(images,"invalid.png");File.WriteAllText(invalid,"invalid");Check(!(await router.ExecuteAsync(CommandRequest.Create("hud.combat.configure",new{infoImage=invalid}))).Success,"Invalid PNG accepted");
                await Task.Delay(1000);

                Preference("WarThunderPlayerName","Pilot");var process=typeof(MainWindow).GetMethod("ProcessHudKillFeedback",BindingFlags.Instance|BindingFlags.NonPublic)!;
                var kill=new WarThunderHudEvent("damage",1,10,"Pilot (F-15E) 击落了 Enemy (Su-30SM2)");
                void Feed(WarThunderHudEvent item)=>process.Invoke(window,[new WarThunderSnapshot(DateTimeOffset.UtcNow,new(false,"","",null,null,null,null,null),null,[],"combat-test",false,false,"running",0,1,[new("hudmsg","available",[])],[item])]);
                Feed(kill);Feed(kill with{Id=2,ServerTime=20});Feed(kill with{Id=2,ServerTime=20});var counter=Get<CombatAccoladeTracker>("combatAccolades");Check(counter.ObservedStreak==1,"Historical/duplicate kill changed rating");Feed(kill with{Id=3,ServerTime=25});Check(counter.RapidKills==2,"Host did not rate rapid kills");
                Feed(kill with{Id=4,ServerTime=27,Message="Enemy (Su-30SM2) 击落了 Pilot (F-15E)"});Check(counter.ObservedStreak==0&&counter.StreakStartKnown,"Host ignored own death");
                Check(Get<bool>("combatDead")&&!fx.IsVisible,"Own death did not immediately hide combat feedback");
                Check(Get<HudPresentation>("hudPresentation").Current(DateTimeOffset.UtcNow)?.Transient!=true,"Death retained active HUD feedback");
                Get<CancellationTokenSource>("lifetime").Cancel();await Task.Delay(250);Preference("CopilotEnabled",true);Preference("CopilotVoiceLocale","en-US");var queue=Get<CopilotQueue>("copilotQueue");queue.Clear();var registry=BlackboardRegistry.Flight();var now=DateTimeOffset.UtcNow;
                await Call("copilot.mission.state",new{value="ENTRY"});await Call("copilot.mission.state",new{value="auto"});
                var voiceObserve=typeof(MainWindow).GetMethod("ObserveCopilotVoice",BindingFlags.Instance|BindingFlags.NonPublic)!;
                var residue=registry.Snapshot(now,("telemetry.valid",false,"test",BoardValidity.Valid),("aircraft.fuel_percent",0d,"test",BoardValidity.Valid));
                queue.Submit(new("old-fuel","phrase:fuel.critical","Fuel critical",100,now.AddSeconds(12)));
                for(int i=0;i<5;i++)voiceObserve.Invoke(window,[residue,new CopilotSensedState("Ended",FlightPhase.Unknown,"Valid","mission ended",now)]);
                Check(queue.Count==0,"Ended game retained/requeued critical fuel from valid leftover fields");
                for(int i=0;i<5;i++)voiceObserve.Invoke(window,[residue,new CopilotSensedState("Loading",FlightPhase.Unknown,"Valid","zero fuel menu residue",now)]);
                Check(queue.Count==0,"Menu residue resumed fuel warnings without driving evidence");
                var fontProbe=new TextBlock{Text="全局字体检查",FontSize=12};Get<Grid>("Shell").Children.Add(fontProbe);await Task.Delay(60);
                await Call("ui.font.scale",new{value=150});Check(Math.Abs(fontProbe.FontSize-18)<.01,"Global font scale did not reach an existing text element");
                await Call("ui.font.scale",new{value=150});Check(Math.Abs(fontProbe.FontSize-18)<.01,"Global font scale compounded");
                fontProbe.Visibility=Visibility.Collapsed;await Snapshot("global-font-150");await Call("ui.font.scale",new{value=100});Check(Math.Abs(fontProbe.FontSize-12)<.01,"Font reset lost original size");Get<Grid>("Shell").Children.Remove(fontProbe);
                var perf=typeof(MainWindow).GetMethod("RecordUiCost",BindingFlags.Instance|BindingFlags.NonPublic)!;for(int i=0;i<8;i++)perf.Invoke(window,[20d]);Check((await Call("ui.performance.status")).GetProperty("effectiveLow").GetBoolean(),"Slow UI frames did not trigger performance fallback");Field("automaticLowUntil").SetValue(window,DateTimeOffset.MinValue);
                int rawRows=Get<StackPanel>("WarThunderRawFields").Children.Count;Preference("Compact",true);var updatePanel=typeof(MainWindow).GetMethod("UpdateWarThunderPanel",BindingFlags.Instance|BindingFlags.NonPublic)!;var panelWatch=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<200;i++)updatePanel.Invoke(window,null);Console.WriteLine($"MEASURE 200 compact WT refresh calls {panelWatch.Elapsed.TotalMilliseconds:0.##} ms; hidden raw fields not rebuilt. Not an in-game FPS measurement.");Check(Get<StackPanel>("WarThunderRawFields").Children.Count==rawRows,"Compact telemetry rebuilt hidden diagnostics");
                var surfaceType=typeof(MainWindow).Assembly.GetType("HoverHub.App.MinimapSurface")!;var mapSurface=(FrameworkElement)Activator.CreateInstance(surfaceType,true)!;
                var mapFixture=new WarThunderSnapshot(now,new(true,"air","air",null,null,null,null,null),new("aircraft","Player","",.2,.3,1,0),[],"map",true,true,"running",0,0,[new("state","available",[])],[]){RunwayBounds=new(0,0,100000,100000)};
                surfaceType.GetProperty("Snapshot",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(mapSurface,mapFixture);surfaceType.GetProperty("AdaptiveView",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(mapSurface,new AdaptiveMapView(.2,.3,80000,"ENGAGING"));mapSurface.Measure(new Size(300,300));mapSurface.Arrange(new Rect(0,0,300,300));var mapPoint=(Point?)surfaceType.GetMethod("MapPoint",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(mapSurface,[new Point(150,155)]);Check(mapPoint is{} mp&&Math.Abs(mp.X-.2)<.001&&Math.Abs(mp.Y-.3)<.001,"Auto-zoomed minimap picking no longer matches map coordinates");
                BoardSnapshot G(double t,double g)=>registry.Snapshot(now.AddSeconds(t),("telemetry.valid",true,"test",BoardValidity.Valid),("aircraft.type","test","test",BoardValidity.Valid),("flight.load",g,"test",BoardValidity.Valid));
                var observe=typeof(MainWindow).GetMethod("ObserveAircraftAlerts",BindingFlags.Instance|BindingFlags.NonPublic)!;
                observe.Invoke(window,[G(0,8),0d]);observe.Invoke(window,[G(.6,8),.6d]);
                var over=queue.Take(DateTimeOffset.UtcNow,true,false,"natural");Check(over?.Text=="Over G!","Over G voice not submitted");queue.Complete(over!.Id,true);observe.Invoke(window,[G(1,1),1d]);
                Check(queue.Count==0,"G recovery speech still queued");
                Check(queue.Count==0,"Unexpected automatic voice before maneuver test");
                BoardSnapshot Turn(double t,double heading)=>registry.Snapshot(now.AddSeconds(t),("telemetry.valid",true,"test",BoardValidity.Valid),("aircraft.type","jet","test",BoardValidity.Valid),("flight.load",5d,"test",BoardValidity.Valid),("flight.heading",heading,"test",BoardValidity.Valid),("flight.pitch",0d,"test",BoardValidity.Valid),("flight.tas",600d,"test",BoardValidity.Valid));
                for(int i=0;i<=8;i++)observe.Invoke(window,[Turn(2+i*.2,i*10),2+i*.2]);
                Check(queue.Take(DateTimeOffset.UtcNow,true,false,"natural")?.PhraseId=="combat.engaging","Engaging depended on paused behavior tree");queue.Clear();
                await Call("copilot.voice.command",new{text="winchester"});queue.Clear();for(int i=0;i<=8;i++)observe.Invoke(window,[Turn(10+i*.2,i*10),10+i*.2]);Check(queue.Count==0,"RTB still emitted automatic Engaging");Check((await Call("copilot.voice.state")).GetProperty("interaction").GetProperty("assistance").GetInt32()==1,"Winchester did not enter RTB");
                var testNow=DateTimeOffset.UtcNow;var airport=new FriendlyAirport("friendly-1","我方参考机场 1",10000,50000,new(.09,.5,.11,.5),null,0);
                var fakeReturn=new ReturnFrame(testNow,"return-test",ReturnStage.RTB,"RTB route only"){Available=true,Target=airport,Airports=[airport],Distance=50000,Route=[new(60000,50000,null),new(10000,50000,null)]};Field("returnFrame").SetValue(window,fakeReturn);
                var fakeMap=new WarThunderSnapshot(testNow,new(true,"jet","air",null,null,null,null,null),new("aircraft","Player","",.6,.5,-1,0),[],"return-test",true,true,"running",0,0,[new("map_obj.json","available",[])],[]){RunwayBounds=new(0,0,100000,100000)};
                Field("warThunderEnabled").SetValue(window,true);typeof(MainWindow).GetMethod("UpdateRunwayApproach",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[fakeMap]);
                Check(Field("approachWindow").GetValue(window) is not Window approach||!approach.IsVisible,"RTB displayed landing guidance before APPROACHING");Field("warThunderEnabled").SetValue(window,false);
                Preference("CopilotCommandWheel",true);typeof(MainWindow).GetMethod("RefreshCommandWheelInput",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null);
                Field("wheelChordHeld").SetValue(window,1);Field("wheelCancelled").SetValue(window,false);
                typeof(MainWindow).GetMethod("BeginCommandWheel",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[200,200]);Get<System.Windows.Threading.DispatcherTimer>("commandWheelTimer").Stop();
                var wheel=Get<Window>("commandWheelWindow");Check(wheel.IsVisible&&!wheel.ShowActivated&&!wheel.IsHitTestVisible,"Wheel can activate or block game mouse");
                var model=(VoiceCommandWheel)wheel.GetType().GetField("Model",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(wheel)!;model.Move(0,-145);wheel.GetType().GetMethod("Refresh",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(wheel,null);wheel.UpdateLayout();
                double menuAngle=3*Math.PI/4;model.Move(145*Math.Sin(menuAngle),-145*Math.Cos(menuAngle));wheel.GetType().GetMethod("Refresh",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(wheel,null);wheel.UpdateLayout();
                var menuImage=new RenderTargetBitmap(720,720,96,96,PixelFormats.Pbgra32);menuImage.Render(wheel);var menuPng=new PngBitmapEncoder();menuPng.Frames.Add(BitmapFrame.Create(menuImage));using(var stream=File.Create(Path.Combine(images,"airport-submenu.png")))menuPng.Save(stream);
                model.Move(0,-145);wheel.GetType().GetMethod("Refresh",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(wheel,null);
                var wheelImage=new RenderTargetBitmap(720,720,96,96,PixelFormats.Pbgra32);wheelImage.Render(wheel);var wheelPng=new PngBitmapEncoder();wheelPng.Frames.Add(BitmapFrame.Create(wheelImage));using(var stream=File.Create(Path.Combine(images,"command-wheel.png")))wheelPng.Save(stream);
                var release=typeof(MainWindow).GetMethod("ReleaseCommandWheel",BindingFlags.Instance|BindingFlags.NonPublic)!;var beforeCommand=Get<string>("lastWheelCommand");release.Invoke(window,[200,200,false]);Check(!wheel.IsVisible&&Get<string>("lastWheelCommand")==beforeCommand,"Cancelled wheel executed command");
                typeof(MainWindow).GetMethod("BeginCommandWheel",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[200,200]);Get<System.Windows.Threading.DispatcherTimer>("commandWheelTimer").Stop();
                var helper=new System.Windows.Interop.WindowInteropHelper(wheel);NativeWheelRect(helper.Handle,out var wheelBounds);
                typeof(MainWindow).GetMethod("ResetPlayerStatsSession",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null);
                var statsFeed=typeof(MainWindow).GetMethod("ProcessPlayerStats",BindingFlags.Instance|BindingFlags.NonPublic)!;
                WarThunderSnapshot DeathStats(long id)=>new(DateTimeOffset.UtcNow,new(false,"","",null,null,null,null,null),null,[],"dwell-test",false,false,"running",0,1,[new("hudmsg","available",[])],[new("damage",id,id,"Enemy (T-80) 击毁了 Pilot (M1A2)")]);
                statsFeed.Invoke(window,[DeathStats(80)]);statsFeed.Invoke(window,[DeathStats(81)]);var statsUntil=Get<DateTimeOffset>("playerStatsCaptionUntil");Check((statsUntil-DateTimeOffset.UtcNow).TotalSeconds is>14 and<=15,"Killer identified caption did not use 15 seconds");
                statsFeed.Invoke(window,[DeathStats(81)]);Check(Get<DateTimeOffset>("playerStatsCaptionUntil")==statsUntil,"Repeated snapshot restarted killer caption timer");
                Field("playerStatsCaptionUntil").SetValue(window,DateTimeOffset.UtcNow.AddSeconds(-1));typeof(MainWindow).GetMethod("ExpirePlayerStatsCaption",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null);Check((string)typeof(MainWindow).GetProperty("PlayerStatsCapsuleCaption",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)! == ""&&Get<object>("playerStatsKiller")!=null,"Expired killer caption remained visible or erased details");
                release.Invoke(window,[wheelBounds.Left+wheelBounds.Width/2,wheelBounds.Top+wheelBounds.Height/2-(int)(145*wheelBounds.Width/720d),true]);Check(Get<string>("lastWheelCommand")=="Status"&&!wheel.IsVisible,"Selected wheel command not dispatched exactly on release");
                await Call("playerstats.auto",new{value="on"});Check((await Call("playerstats.status")).GetProperty("autoLookup").GetBoolean(),"Auto-lookup switch failed");await Call("copilot.voice.command",new{text="toggle auto lookup"});Check(!(await Call("playerstats.status")).GetProperty("autoLookup").GetBoolean(),"Wheel/voice auto-lookup did not update shared switch");
                Get<TextBox>("playerStatsNameInput").Text="FixturePlayer";await Call("copilot.voice.command",new{text="killer stats"});Check(File.Exists(Path.Combine(data,"player-stats-settings.json")),"Stats switch not persisted in isolated test");
                typeof(MainWindow).GetMethod("OnCombatDeath",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null);
                var groundS=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"tank-test","tank",null,null,3,3,null),new("tank","Player","",.1,.2,1,0),[],"ground-test",true,false,"running",0,0,[new("indicators","available",[])],[]){RunwayBounds=new(0,0,10000,10000)};
                BoardSnapshot GroundBoard()=>registry.Snapshot(DateTimeOffset.UtcNow,("telemetry.valid",false,"test",BoardValidity.Valid));var sortieGate=typeof(MainWindow).GetMethod("ApplyCombatSortieGate",BindingFlags.Instance|BindingFlags.NonPublic)!;
                sortieGate.Invoke(window,[GroundBoard(),groundS]);sortieGate.Invoke(window,[GroundBoard(),groundS with{Vehicle=groundS.Vehicle with{Valid=false}}]);var groundBoard=(BoardSnapshot)sortieGate.Invoke(window,[GroundBoard(),groundS])!;
                Check(!Get<bool>("combatDead")&&!groundBoard.Bool("telemetry.valid"),"Ground respawn remained dead or fabricated aircraft telemetry");
                var groundCue=CombatFeedback.Parse(new("damage",22,31,"Pilot (Leopard 2A7V) 击毁了 EnemyTank (T-80BVM)"),"Pilot")!;typeof(MainWindow).GetMethod("ShowCombatFeedback",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[groundCue,true]);Check(Get<Window>("combatFeedbackWindow").IsVisible,"Ground COD feedback did not render after respawn");
                typeof(MainWindow).GetMethod("ResetHudKillFeedback",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null);typeof(MainWindow).GetMethod("ResetCopilotSession",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null);queue.Clear();
                var processVoice=typeof(MainWindow).GetMethod("ProcessCopilot",BindingFlags.Instance|BindingFlags.NonPublic)!;
                void GroundKill(long id,long time){var record=new WarThunderHudEvent("damage",id,time,"Pilot (Leopard 2A7V) 击毁了 EnemyTank (T-80BVM)");var snap=groundS with{HudRecords=[record],Endpoints=[new("hudmsg","available",[])]};process.Invoke(window,[snap]);processVoice.Invoke(window,[snap]);}
                GroundKill(1000,100);Check(queue.Count==0,"Historical ground record played voice");GroundKill(1001,110);queue.Prune(DateTimeOffset.UtcNow,false);var firstKillVoice=queue.Take(DateTimeOffset.UtcNow,true,false,"natural");Check(firstKillVoice is{PhraseId:"combat.confirmed",RequiresTelemetry:false},"Ground kill was dropped by aircraft telemetry validity");queue.Complete(firstKillVoice!.Id,true);queue.Clear();
                GroundKill(1002,114);var doubleVoice=queue.Take(DateTimeOffset.UtcNow,true,false,"natural");Check(doubleVoice?.PhraseId=="combat.double","Real ground double kill still routed to generic voice");queue.Complete(doubleVoice!.Id,true);queue.Clear();GroundKill(1002,114);Check(queue.Count==0,"Duplicate ground record repeated voice");GroundKill(1003,117);Check(queue.Take(DateTimeOffset.UtcNow,true,false,"natural")?.PhraseId=="combat.triple","Real third kill not routed to triple quip");queue.Clear();
                queue.Clear();await Call("hud.combat.audio.configure",new{voiceEnabled="on",effectsEnabled="on",style="soft"});
                string customWave=Path.Combine(data,"custom-kill.wav");using(var writer=new BinaryWriter(File.Create(customWave))){writer.Write("RIFF"u8);writer.Write(36+24000);writer.Write("WAVEfmt "u8);writer.Write(16);writer.Write((short)1);writer.Write((short)1);writer.Write(24000);writer.Write(48000);writer.Write((short)2);writer.Write((short)16);writer.Write("data"u8);writer.Write(24000);writer.Write(new byte[24000]);}
                await Call("hud.combat.audio.configure",new{grade="double",voice=customWave,effect=customWave});await Call("hud.combat.audio.preview",new{grade="double"});var customCue=queue.Take(DateTimeOffset.UtcNow,true,false,"natural");Check(customCue is{AudioPath:not null,EffectPath:not null}&&File.Exists(customCue.AudioPath)&&customCue.PhraseId=="combat.double","Custom grade voice/effect not copied or routed");queue.Clear();
                var invalidAudio=await router.ExecuteAsync(CommandRequest.Create("hud.combat.audio.configure",new{grade="double",voice=Path.Combine(images,"invalid.png")}));Check(!invalidAudio.Success,"Non-WAV accepted as kill audio");
                await Call("hud.combat.audio.configure",new{voiceEnabled="off",effectsEnabled="off"});Check(!(await router.ExecuteAsync(CommandRequest.Create("hud.combat.audio.preview",new{grade="double"}))).Success,"Disabled audio preview falsely reported success");
                Preference("CopilotAircraftAlerts",false);await Task.Delay(150);Get<HudPresentation>("hudPresentation").ClearFeedback();int noticeWindows=Windows.Count;await Call("information.clear");await Call("hud.notice.layout",new{value="card"});await Call("information.publish",new{title="下方卡片测试",body="胶囊数据与这张通知卡并存。",level="important",seconds="5"});await Task.Delay(420);
                Check(Get<StackPanel>("BaseHudContent").Opacity>.9&&Get<Grid>("UnifiedHudHost").Margin.Top>=60,"Below-card layout replaced or obscured resting capsule");Check(window.Width<=521,"Below-card layout widened resting capsule");await Snapshot("notice-card");
                await Call("hud.notice.layout",new{value="flow"});await Call("information.publish",new{title="第二条信息",body="数据流测试",level="important",seconds="5"});await Call("information.publish",new{title="第三条信息",body="同时保留最近多条",level="important",seconds="5"});await Task.Delay(420);
                var flow=typeof(MainWindow).GetMethod("FlowRows",BindingFlags.Instance|BindingFlags.NonPublic)!;Check(((HudNotice[])flow.Invoke(window,[Get<HudNotice>("unifiedNotice")])!).Length>=2,"Data-flow layout lost concurrent entries");Check(Windows.Count==noticeWindows,"Notification layouts created additional windows");await Snapshot("notice-flow");
                await Call("hud.notice.layout",new{value="morph"});await Call("information.clear");
                Preference("AmbientPrivacy",false);Preference("NotificationContent",true);queue.Clear();
                await Call("information.publish",new{category="system",source="system:OpenAI.ChatGPT_abc!App",title="ChatGPT · 下载完成",body="文件已保存到桌面。",level="important",seconds="5"});await Task.Delay(350);
                IEnumerable<string> NoticeTexts(DependencyObject node){if(node is TextBlock block)yield return block.Text;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var value in NoticeTexts(VisualTreeHelper.GetChild(node,i)))yield return value;}
                var displayed=NoticeTexts(Get<Grid>("UnifiedHudHost")).ToArray();Check(displayed.Contains("ChatGPT")&&displayed.Contains("下载完成")&&!displayed.Any(t=>t.Contains("system:")||t.Contains("_abc")),"Notification HUD leaked raw app ID or lost actual title");
                var messageVoice=queue.Take(DateTimeOffset.UtcNow,true,false,"natural");Check(messageVoice is{Locale:"zh-CN"}&&messageVoice.Text.Contains("文件已保存")&&!messageVoice.Text.Contains("system:"),"Notification speech not specific or still raw system ID");queue.Clear();await Snapshot("notification-readable-source");
                Preference("AmbientPrivacy",true);Preference("NotificationContent",false);await Call("information.clear");
                Console.WriteLine("PASS WPF feedback: shared capsule, short lifetime despite hover/scroll, notification history isolation/restoration, no-focus click-through kill effect, expiry, Over G and no recovery speech.");return;
            }
            if(authoringOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();Get<System.Windows.Threading.DispatcherTimer>("copilotTimer").Stop();Preference("CopilotEnabled",true);Preference("CopilotMuted",false);Preference("CopilotVolume",0);
                var path=Path.GetFullPath("presets/copilot-authoring-example.json");
                await Call("copilot.authoring.validate",new{path});await Call("copilot.authoring.apply",new{path});
                var caps=await Call("copilot.authoring.capabilities");
                Check(caps.GetProperty("variables").EnumerateArray().Any(x=>x.GetProperty("key").GetString()=="custom.climb.state"),"Custom variable not exposed");
                Check(caps.GetProperty("actions").EnumerateArray().Any(x=>x.GetProperty("id").GetString()=="SpeakCustom"),"Custom speech action not exposed");
                string persisted=File.ReadAllText(Path.Combine(data,"copilot-authoring.json"));
                var bad=CopilotAuthoring.Parse(persisted) with{Speech=[]};string badPath=Path.Combine(data,"bad-authoring.json");File.WriteAllText(badPath,CopilotAuthoring.Serialize(bad));
                var failure=await router.ExecuteAsync(CommandRequest.Create("copilot.authoring.apply",new{path=badPath}));
                Check(!failure.Success&&persisted==File.ReadAllText(Path.Combine(data,"copilot-authoring.json")),"Invalid package changed active/saved config");
                var exportPath=Path.Combine(data,"export.json");await Call("copilot.authoring.export",new{path=exportPath});Check(CopilotAuthoring.Parse(File.ReadAllText(exportPath)).Machines.Single().Id=="climb","Export lost state machine");
                await Call("copilot.authoring.run",new{value="on"});Check(Get<bool>("behaviorEnabled"),"Run API failed");await Call("copilot.authoring.run",new{value="off"});
                Check(!Get<bool>("behaviorEnabled"),"Pause API failed");
                var force=await router.ExecuteAsync(CommandRequest.Create("copilot.authoring.state",new{machine="climb",value="long_climb"}));Check(!force.Success,"State forcing bypassed missing telemetry");
                var package=CopilotAuthoring.Parse(persisted);var noTelemetry=package with{Speech=package.Speech.Select(s=>s with{RequiresTelemetry=false}).ToArray()};
                typeof(MainWindow).GetMethod("ApplyAuthoring",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[noTelemetry,true]);
                var queue=Get<CopilotQueue>("copilotQueue");queue.Clear();await Call("copilot.authoring.speak",new{id="long_climb"});Check(queue.Count==1,"Speech API bypassed/failed unified queue");
                Console.WriteLine("PASS WPF authoring APIs: capabilities, validate/apply, registered custom variables, export/persistence, invalid-package rollback, run/pause, telemetry-gated forcing and queued custom speech.");return;
            }
            if(stateLaneOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();Get<System.Windows.Threading.DispatcherTimer>("copilotTimer").Stop();Preference("CopilotEnabled",false);
                Field("warThunderEnabled").SetValue(window,true);
                Preference("WarThunderObservedFields",new List<string>{"indicator:speed_01"});
                var values=new Dictionary<string,string>{{"IAS, km/h","724"},{"TAS, km/h","881"},{"H, m","3898"},{"Vy, m/s","16"},{"Ny","7.53"},{"M","0.75"},{"Mfuel, kg","4218"}};
                var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(false,"","",null,null,null,null,null),null,[],"map",true,true,"running",0,0,[new("state","available",values.Keys.ToArray(),null,true),new("indicators","available",["valid"],null,false)],[],new Dictionary<string,string>{{"valid","false"}},null,values);
                typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[sample]);
                Check((bool)typeof(MainWindow).GetProperty("WtAir",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!,"State-only HUD not using aircraft widgets");
                string FieldValue(string key)=>(string)typeof(MainWindow).GetMethod("WtFieldValue",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[key])!;
                Check(FieldValue("ias").Contains("724")&&FieldValue("altitude").Contains("3898"),"HUD hides valid state flight values");
                var raw=Get<Dictionary<string,TextBlock>>("warThunderRawViews");
                Check(raw["state:IAS, km/h"].Text.Contains("724")&&raw["indicator:speed_01"].Text.Contains("暂无数据"),"Raw state/indicator lanes crossed or old fields removed");
                await Task.Delay(350);var b=Get<BoardSnapshot>("behaviorSnapshot");
                Check(b.Bool("telemetry.valid")&&b.Get("flight.ias") is{Value:724d,Validity:BoardValidity.Valid}&&b.Text("aircraft.type")==null&&b.Get("flight.heading")?.Value==null,"Copilot telemetry still tied to map/model or invented missing data");
                sample=sample with{Time=DateTimeOffset.UtcNow,StateValid=false};typeof(MainWindow).GetMethod("ApplyWarThunderSnapshot",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[sample]);
                Check(!FieldValue("ias").Contains("724")&&!raw["state:IAS, km/h"].Text.Contains("724"),"Invalid state retained last reading");
                Console.WriteLine("PASS WPF state-only fallback: aircraft widgets, independent raw lanes, retained historical field names, live Copilot values without model/map and invalid-state clearing.");return;
            }
            if(aircraftImportOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();Get<System.Windows.Threading.DispatcherTimer>("copilotTimer").Stop();
                var method=typeof(MainWindow).GetMethod("ImportAircraftData",BindingFlags.NonPublic|BindingFlags.Instance)!;
                int Import(string json)=>(int)method.Invoke(window,[json])!;
                var row=AircraftPerformanceCatalog.BuiltIn[1] with{IasLimitKmh=1500,Aliases=["import-test"]};
                Check(Import(AircraftPerformanceCatalog.Export([row]))==1,"App import failed");
                var active=Get<AircraftPerformanceData[]>("aircraftPerformanceData");
                Check(active.Single().IasLimitKmh==1500,"App import not activated");
                string saved=File.ReadAllText(Path.Combine(data,"layout.json"));
                using(var json=JsonDocument.Parse(saved))Check(json.RootElement.GetProperty("CopilotAircraftData")[0].GetProperty("IasLimitKmh").GetDouble()==1500,"Import not persisted");
                try{Import("{\"speedUnit\":\"knots\",\"aircraft\":[]}");throw new Exception("Bad file accepted");}
                catch(TargetInvocationException ex)when(ex.InnerException is InvalidDataException){}
                Check(ReferenceEquals(active,Get<AircraftPerformanceData[]>("aircraftPerformanceData"))&&saved==File.ReadAllText(Path.Combine(data,"layout.json")),"Invalid import changed running/saved data");
                var testLog=typeof(MainWindow).Assembly.GetType("HoverHub.App.FileLog")!.GetProperty("TestDirectoryOverride",BindingFlags.Static|BindingFlags.NonPublic)!;
                string blocked=Path.Combine(data,"blocked-save");File.WriteAllText(blocked,"file instead of directory");testLog.SetValue(null,blocked);
                try
                {
                    try{Import(AircraftPerformanceCatalog.Export(AircraftPerformanceCatalog.BuiltIn));throw new Exception("Failed save accepted");}
                    catch(TargetInvocationException ex)when(ex.InnerException is IOException){}
                    Check(ReferenceEquals(active,Get<AircraftPerformanceData[]>("aircraftPerformanceData")),"Failed save replaced running data");
                    Check(((AircraftPerformanceData[])preferences.GetType().GetProperty("CopilotAircraftData")!.GetValue(preferences)!).Single().IasLimitKmh==1500,"Failed save did not roll back preferences");
                }
                finally{testLog.SetValue(null,data);}
                var reloaded=preferences.GetType().GetMethod("Load",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,null)!;
                Check(((AircraftPerformanceData[])preferences.GetType().GetProperty("CopilotAircraftData")!.GetValue(reloaded)!).Single().Id=="f_15e","Restart loses imported library");
                Console.WriteLine("PASS WPF aircraft import: activation, persistence/reload, invalid-file rejection, failed-save rollback and original library preservation.");return;
            }
            if(voiceOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();Get<System.Windows.Threading.DispatcherTimer>("copilotTimer").Stop();
                Preference("CopilotEnabled",true);Preference("CopilotMuted",false);Preference("CopilotVolume",0);var speaker=new RecordingCopilotSpeech();Field("copilotSpeech").SetValue(window,speaker);
                string Command(string text,double confidence=1)=> (string)typeof(MainWindow).GetMethod("ExecuteLocalVoice",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[text,confidence,false])!;
                var interaction=Get<CopilotInteractionState>("voiceInteraction");Command("RTB");Check(interaction.Current.Assistance==AssistanceState.RTB,"RTB failed");Command("Landing",.7);Check(interaction.Current.Assistance==AssistanceState.RTB,"Low confidence changed assistance");Command("Landing");Check(interaction.Current.Assistance==AssistanceState.Landing,"Landing failed");Command("Radio silence");Check(interaction.Current.Radio==RadioState.Silent,"Silence failed");Command("Cancel navigation");Check(interaction.Current.Assistance==AssistanceState.Normal&&interaction.Current.Radio==RadioState.Silent,"Cancel coupled independent states");
                var queue=Get<CopilotQueue>("copilotQueue");queue.Clear();string offline=Command("Status report");Check(offline.Contains("不可用")||offline.Contains("没有可用"),"Offline data fabricated");Check(queue.Count==1,"Offline reply was suppressed");Command("Resume radio");Check(interaction.Current.Radio==RadioState.Active,"Resume failed");queue.Clear();
                Field("warThunderEnabled").SetValue(window,true);var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"voice-test","air",null,null,null,null,null),new("aircraft","Player","",.5,.5,0,-1),[],"voice-map",true,true,"running",0,0,[new("state","available",[])],[],null,null,new Dictionary<string,string>{{"H, m","1500"},{"IAS, km/h","300"},{"TAS, km/h","350"},{"Vy, m/s","0"},{"Mfuel, kg","40"},{"Mfuel0, kg","100"}});
                typeof(MainWindow).GetMethod("FeedBehaviorTelemetry",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[sample]);await Task.Delay(300);Check(Command("Status report").Contains("1500"),"Command did not use live board");
                queue.Clear();Command("Fuel check");var tick=typeof(MainWindow).GetMethod("TickCopilot",BindingFlags.NonPublic|BindingFlags.Instance)!;tick.Invoke(window,null);await Task.Delay(30);Check(speaker.Texts.Count==1,"Unified scheduler did not play request");
                var critical=Get<CopilotVoiceBank>("voiceBank").Create("fuel.critical","zh-CN",DateTimeOffset.UtcNow)!;queue.Submit(critical);tick.Invoke(window,null);await Task.Delay(30);tick.Invoke(window,null);await Task.Delay(30);Check(speaker.Cancelled>0&&speaker.Texts.Count==2,"Critical did not preempt query");
                typeof(MainWindow).GetMethod("CancelCopilotWork",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);await Task.Delay(30);queue.Clear();
                var node=new BehaviorNode{Type=BehaviorNodeType.Action,Name="BT test",Parameters=new(){{"action",JsonSerializer.SerializeToElement("Speak")},{"phrase",JsonSerializer.SerializeToElement("telemetry.restored")}}};var dispatcher=Get<CopilotActionDispatcher>("behaviorActions");var work=dispatcher.Dispatch(node,Get<BoardSnapshot>("behaviorSnapshot"),0,CancellationToken.None);await Task.Delay(30);Check(queue.Count==1&&speaker.Texts.Count==2,"Behavior speech bypassed shared queue");
                queue.Clear();Check(!(await work).Success,"Cleared queue reported fake completion");
                Field("aircraftAlertProfiles").SetValue(window,new Dictionary<string,AircraftAlertProfile>{{"voice-test",new(){MaxIas=200}}});
                for(int i=0;i<7;i++){typeof(MainWindow).GetMethod("FeedBehaviorTelemetry",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[sample with{Time=DateTimeOffset.UtcNow}]);await Task.Delay(220);}
                Check(Get<BoardSnapshot>("behaviorSnapshot").Bool("warnings.overspeed"),"Aircraft alert adapter did not update Blackboard");
                var alerts=await Call("copilot.alerts.status");Check(alerts.GetProperty("states").EnumerateArray().Any(s=>s.GetProperty("id").GetString()=="overspeed"&&s.GetProperty("active").ValueKind==JsonValueKind.True),"Alert diagnostic state missing");
                typeof(MainWindow).GetMethod("FeedBehaviorTelemetry",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[sample with{Time=DateTimeOffset.UtcNow.AddSeconds(-5)}]);await Task.Delay(300);Check(Get<BoardSnapshot>("behaviorSnapshot").Get("warnings.overspeed")?.Value==null,"Stale aircraft warning remained valid");queue.Clear();
                Field("aircraftAlertProfiles").SetValue(window,new Dictionary<string,AircraftAlertProfile>{{"voice-test",new(){AfterburnerThrottleVerified=true}}});
                var maneuver=sample with{StateValues=new Dictionary<string,string>(sample.StateValues!){{"Ny","4"},{"throttle 1, %","110"},{"Wx, deg/s","0"},{"Wy, deg/s","0"},{"Wz, deg/s","0"}}};
                for(int i=0;i<14;i++){typeof(MainWindow).GetMethod("FeedBehaviorTelemetry",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[maneuver with{Time=DateTimeOffset.UtcNow}]);await Task.Delay(220);}
                Check(Get<BoardSnapshot>("behaviorSnapshot").Bool("combat.engaging")&&Get<BoardSnapshot>("behaviorSnapshot").Bool("aircraft.afterburner_requested"),"Real adapter did not derive independent Engaging context");
                var unavailable=Get<BlackboardRegistry>("behaviorBoard").Snapshot(DateTimeOffset.UtcNow,("telemetry.valid",true,"test",BoardValidity.Valid));var guarded=new BehaviorNode{Type=BehaviorNodeType.Action,Name="guard",Parameters=new(){{"action",JsonSerializer.SerializeToElement("Speak")},{"phrase",JsonSerializer.SerializeToElement("combat.engaging")}}};
                Check(!(await dispatcher.Dispatch(guarded,unavailable,10,CancellationToken.None)).Success,"Engaging voice bypassed fact requirement");
                await Call("copilot.behavior.editor");await Task.Delay(100);var editor=Get<Window>("behaviorEditor");var search=(TextBox)editor.GetType().GetField("search",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(editor)!;search.Text="OnTelemetry";Check(FindVisual<ComboBox>(editor).Any(x=>x.Items.Cast<object>().Any(v=>v.ToString()=="Cockpit Companion")),"Preset picker missing");
                var documentField=editor.GetType().GetField("document",BindingFlags.NonPublic|BindingFlags.Instance)!;int beforeTemplate=((BehaviorTreeDefinition)documentField.GetValue(editor)!).Nodes.Count;
                editor.GetType().GetMethod("AddSustainedTemplate",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(editor,["Climb",60d,"flight.long_climb"]);var edited=(BehaviorTreeDefinition)documentField.GetValue(editor)!;Check(edited.Nodes.Count>beforeTemplate&&BehaviorTreeValidator.Validate(edited,Get<BlackboardRegistry>("behaviorBoard"),dispatcher.Definitions).Length==0,"Continuous climb template invalid");
                editor.GetType().GetMethod("History",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(editor,[editor.GetType().GetField("undo",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(editor),editor.GetType().GetField("redo",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(editor)]);Check(((BehaviorTreeDefinition)documentField.GetValue(editor)!).Nodes.Count==beforeTemplate,"Template undo did not undo the entire insert");
                editor.GetType().GetMethod("AddSustainedTemplate",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(editor,["Engaging",1d,"combat.engaging"]);edited=(BehaviorTreeDefinition)documentField.GetValue(editor)!;Check(edited.Nodes.Any(n=>n.Text("variable")=="combat.engaging")&&BehaviorTreeValidator.Validate(edited,Get<BlackboardRegistry>("behaviorBoard"),dispatcher.Definitions).Length==0,"Engaging editor template invalid");
                var pixels=new RenderTargetBitmap(1240,840,96,96,PixelFormats.Pbgra32);pixels.Render(editor);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(pixels));using(var file=File.Create(Path.Combine(images,"copilot-v03-editor.png")))png.Save(file);editor.Close();
                Console.WriteLine("PASS V0.3 real WPF command path, RTB/Landing/cancel/radio separation, confidence gate, offline/live reports, one shared speech sink, critical preemption, behavior enqueue/cancel and editor preset/search UI.");return;
            }
            if(attitudeOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();Field("warThunderEnabled").SetValue(window,true);
                var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"pose","air",0,0,0,0,0),new("aircraft","Player","",.5,.5,0,-1),[],"pose-map",true,true,"running",0,0,[new("state","available",[])],[],new Dictionary<string,string>{{"aviahorizon_pitch","-10"},{"aviahorizon_roll","-20"},{"compass","0"}},null,new Dictionary<string,string>{{"H, m","1000"},{"TAS, km/h","300"},{"IAS, km/h","280"},{"Vy, m/s","10"}}){RunwayBounds=new(0,0,10000,20000)};
                Field("warThunderSnapshot").SetValue(window,sample);var type=typeof(MainWindow).Assembly.GetType("HoverHub.App.AircraftAttitudeWindow")!;var overlay=(Window)Activator.CreateInstance(type,true)!;overlay.Left=overlay.Top=-20000;Field("attitudeWindow").SetValue(window,overlay);Get<CheckBox>("attitudeShow").IsChecked=true;
                Check(Get<AircraftAttitudeFrame>("attitudeFrame").TrackHeading==null,"First sample fabricated track.");await Task.Delay(350);
                sample=sample with{Time=DateTimeOffset.UtcNow,Player=sample.Player! with{X=.51}};typeof(MainWindow).GetMethod("UpdateAircraftAttitude",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[sample]);await Task.Delay(140);
                var frame=Get<AircraftAttitudeFrame>("attitudeFrame");Check(frame.Heading==0 && Math.Abs(frame.TrackHeading!.Value-90)<.01 && frame.Pitch==10 && frame.Roll==20,"3D attitude did not separate nose from ground track.");
                Check(overlay.IsVisible && !overlay.ShowActivated && !overlay.IsHitTestVisible,"3D attitude window can steal game input.");
                var rotation=type.GetMethod("Rotation",BindingFlags.NonPublic|BindingFlags.Static)!;var q=(System.Windows.Media.Media3D.Quaternion)rotation.Invoke(null,[0d,10d,0d])!;var transform=new System.Windows.Media.Media3D.RotateTransform3D(new System.Windows.Media.Media3D.QuaternionRotation3D(q));Check(transform.Transform(new System.Windows.Media.Media3D.Vector3D(0,0,1)).Y>0,"Positive pitch tips nose down.");
                q=(System.Windows.Media.Media3D.Quaternion)rotation.Invoke(null,[0d,0d,20d])!;transform=new(new System.Windows.Media.Media3D.QuaternionRotation3D(q));Check(transform.Transform(new System.Windows.Media.Media3D.Vector3D(1,0,0)).Y<0,"Positive bank raises right wing.");
                var camera=type.GetField("camera",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(overlay)!;var before=(System.Windows.Media.Media3D.Point3D)camera.GetType().GetProperty("Position")!.GetValue(camera)!;type.GetProperty("CameraMode",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(overlay,1);type.GetMethod("SetFrame",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(overlay,[frame with{Heading=90},false]);Check((System.Windows.Media.Media3D.Point3D)camera.GetType().GetProperty("Position")!.GetValue(camera)!!=before,"Follow camera is static.");
                type.GetProperty("CameraMode",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(overlay,0);type.GetMethod("SetFrame",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(overlay,[frame,false]);await Task.Delay(60);
                var bitmap=new RenderTargetBitmap(430,390,96,96,PixelFormats.Pbgra32);bitmap.Render(overlay);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(images,"aircraft-attitude-3d.png")))encoder.Save(file);
                var invalid=sample with{Time=DateTimeOffset.UtcNow,MapValid=false,Player=null};typeof(MainWindow).GetMethod("UpdateAircraftAttitude",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[invalid]);Check(Get<AircraftAttitudeFrame>("attitudeFrame").TrackHeading==null,"Missing map retained course.");var green=(System.Windows.Media.Media3D.ModelVisual3D)type.GetField("track",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(overlay)!;Check(green.Content==null,"Unknown course was replaced by nose arrow.");
                Get<CheckBox>("attitudeShow").IsChecked=false;Check(!overlay.IsVisible,"Independent attitude window did not close.");Console.WriteLine("PASS independent 3D aircraft pose, source convention, measured course separation, quaternion signs, following camera, nonactivation, unavailable-track clearing and disable cleanup.");return;
            }
            if(behaviorOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                await Call("ui.opacity",new{value="25"});await Task.Delay(250);
                Check(window.Opacity==1 && Math.Abs(Get<Border>("ShellBorder").Background.Opacity-.25)<.01 && Get<TextBlock>("StatusText").Opacity==1 && Get<TextBlock>("StatusText").Foreground.Opacity==1,"Surface opacity faded text/window or missed background.");
                Preference("HoverSurfacePercent",70d);Field("hoverSurfaceActive").SetValue(window,true);typeof(MainWindow).GetMethod("ApplyWindowVisuals",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);Check(Math.Abs(Get<Border>("ShellBorder").Background.Opacity-.7)<.01 && window.Opacity==1,"Hover reveal did not respect configured background alpha.");Field("hoverSurfaceActive").SetValue(window,false);typeof(MainWindow).GetMethod("ApplyWindowVisuals",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);Check(Math.Abs(Get<Border>("ShellBorder").Background.Opacity-.25)<.01,"Hover exit did not restore base alpha.");
                foreach(string menuName in new[]{"settingsPages","warThunderPages"})
                {var menus=Get<object>(menuName);var pages=(IReadOnlyDictionary<string,StackPanel>)menus.GetType().GetProperty("Pages",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(menus)!;Check(pages.Count>=5 && pages.Values.Count(x=>x.Visibility==Visibility.Visible)==1,"Menus were not split into independent pages.");}
                var warMenus=Get<object>("warThunderPages");warMenus.GetType().GetMethod("Select",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(warMenus,["导航"]);Check(warMenus.GetType().GetProperty("Selected",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(warMenus)?.ToString()=="导航","Navigation menu could not be selected.");
                await Call("ui.module",new{value="settings"});Check(Get<StackPanel>("MainTileEditorBody").Visibility==Visibility.Collapsed && Get<Expander>("MainHudSettings").IsExpanded,"Preferences still mix widget editor and all settings in one page.");
                await Call("ui.opacity",new{value="0"});Check(window.Opacity==1 && Get<Border>("ShellBorder").Background.Opacity==0 && Get<TextBlock>("StatusText").Foreground.Opacity==1,"Zero background opacity hid text.");
                await Call("ui.opacity.reset");await Call("ui.module",new{value="warthunder"});
                Field("warThunderEnabled").SetValue(window,true);
                var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"behavior-aircraft","air",0,0,0,0,0),new("aircraft","Player","",.5,.5,0,-1),[],"map",true,true,"running",0,0,[new("state","available",[])],[],null,null,new Dictionary<string,string>{{"H, m","1500"},{"IAS, km/h","300"},{"TAS, km/h","350"},{"Vy, m/s","0"},{"Mfuel, kg","10"},{"Mfuel0, kg","100"}});
                typeof(MainWindow).GetMethod("FeedBehaviorTelemetry",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[sample]);await Task.Delay(300);
                Check(Get<BoardSnapshot>("behaviorSnapshot").Bool("telemetry.valid") && (double)Get<BoardSnapshot>("behaviorSnapshot").Get("aircraft.fuel_percent")!.Value! ==10,"Real telemetry adapter did not update typed board.");
                await Call("copilot.behavior.editor");await Task.Delay(300);var editor=Get<Window>("behaviorEditor");
                object E(string name)=>editor.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(editor)!;
                void Method(string name,params object?[] a)=>editor.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(editor,a);
                int initial=((BehaviorTreeDefinition)E("document")).Nodes.Count;Method("AddNode",BehaviorNodeType.Action,new Point(120,180));Check(((BehaviorTreeDefinition)E("document")).Nodes.Count==initial+1,"Node creation failed.");Method("Copy");Check(((BehaviorTreeDefinition)E("document")).Nodes.Count==initial+2,"Copy failed.");Method("Delete");Method("History",E("undo"),E("redo"));Check(((BehaviorTreeDefinition)E("document")).Nodes.Count==initial+2,"Undo failed.");Method("History",E("redo"),E("undo"));
                Method("Save",true);Check(!Get<bool>("behaviorEnabled"),"Invalid orphan tree was run.");
                editor.GetType().GetField("document",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(editor,DefaultCopilotTree.Create());Method("Draw");
                var definition=(BehaviorTreeDefinition)E("document");var threshold=definition.Nodes.First(n=>n.Name=="低燃油阈值");threshold.Parameters["value"]=JsonSerializer.SerializeToElement(5);Method("Save",false);
                Check(File.Exists(Path.Combine(data,"copilot-behavior-v1.json")),"Behavior persistence missing.");
                ((CheckBox)E("simToggle")).IsChecked=true;Method("ApplySimulation");Method("Save",true);await Task.Delay(650);
                var runtime=Get<BehaviorTreeRuntime>("behaviorRuntime");Check(runtime.Traces[threshold.Id].Status==BehaviorStatus.Failure,"Simulation threshold not applied.");
                threshold.Parameters["value"]=JsonSerializer.SerializeToElement(25);await Task.Delay(250);Check(runtime.Traces[threshold.Id].Status==BehaviorStatus.Failure,"Draft edit mutated active tree.");Method("Save",true);await Task.Delay(650);
                Check(runtime.Traces[threshold.Id].Status==BehaviorStatus.Success && Get<BoardSnapshot>("behaviorSnapshot").Simulated,"Validated tree did not atomically replace running version.");
                Check(((string[])typeof(MainWindow).GetMethod("BehaviorLogs",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null)!).Any(x=>x.Contains("模拟动作 ShowNotification")),"Simulated action was not dispatched.");
                editor.GetType().GetField("selected",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(editor,threshold);Method("Draw");await Task.Delay(50);var pixels=new RenderTargetBitmap(1240,840,96,96,PixelFormats.Pbgra32);pixels.Render(editor);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(pixels));using(var f=File.Create(Path.Combine(images,"copilot-behavior-editor.png")))encoder.Save(f);
                ((CheckBox)E("simToggle")).IsChecked=false;Method("ApplySimulation");Check(!Get<bool>("behaviorEnabled"),"Mode switch did not pause actions.");
                typeof(MainWindow).GetMethod("FeedBehaviorTelemetry",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[sample with{Time=DateTimeOffset.UtcNow.AddSeconds(-5)}]);await Task.Delay(300);Check(!Get<BoardSnapshot>("behaviorSnapshot").Bool("telemetry.valid") && Get<BoardSnapshot>("behaviorSnapshot").Get("flight.altitude")!.Value==null,"Expired telemetry remained live.");
                editor.Close();Console.WriteLine("PASS background-only opacity, real telemetry Blackboard, executable editor create/copy/delete/undo/redo, validation, JSON persistence, simulation dispatch, threshold changes, atomic runtime isolation and stale-data suspension.");return;
            }
            if(runwayOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Check(Get<CheckBox>("runwayAuto").IsChecked==true,"Nearest-airport detection is not enabled by default.");Get<CheckBox>("runwayAuto").IsChecked=false;
                await Call("ui.module",new{value="warthunder"});Field("warThunderEnabled").SetValue(window,true);
                var runway=new RunwaySegment(.5,.5,.5,.4);
                var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"test-aircraft","air",0,0,0,0,0),new("aircraft","Player","",.5,.48,0,-1),[],"runway-map",true,true,"running",0,0,[new("map_obj.json","available",[])],[],null,null,new Dictionary<string,string>{{"H, m","300"},{"TAS, km/h","0"}}){Runways=[runway],RunwayBounds=new(-1000,2000,9000,22000)};
                void Update(WarThunderSnapshot s){Field("warThunderSnapshot").SetValue(window,s);typeof(MainWindow).GetMethod("UpdateRunwayApproach",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[s]);}
                Update(sample);var picker=Get<ComboBox>("runwayPicker");
                Check(picker.Items.Count==1 && picker.SelectedIndex==-1,"Runway must be manually selected.");
                picker.SelectedIndex=0;
                Check(Get<ApproachReading>("runwayReading").HeightError==null,"Uncalibrated height guessed.");
                typeof(MainWindow).GetMethod("CalibrateRunway",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Check(Get<Dictionary<string,double>>("runwayElevations")[runway.Key]==300,"Stopped-runway altitude calibration failed.");
                sample=sample with{Time=DateTimeOffset.UtcNow,Player=sample.Player! with{X=.49,Y=.6},StateValues=new Dictionary<string,string>{{"H, m","505"},{"TAS, km/h","250"}}};Update(sample);
                var reading=Get<ApproachReading>("runwayReading");Check(reading.Distance==2000 && Math.Abs(reading.Lateral+100)<.001 && reading.HeightError>90,"Three readings wrong after calibration.");
                var overlayType=typeof(MainWindow).Assembly.GetType("HoverHub.App.ApproachWindow")!;
                var overlay=(Window)Activator.CreateInstance(overlayType,true)!;overlay.Left=-20000;overlay.Top=-20000;Field("approachWindow").SetValue(window,overlay);
                Get<CheckBox>("runwayShow").IsChecked=true;await Task.Delay(100);
                Check(overlay.IsVisible && !overlay.ShowActivated && !overlay.Focusable && !overlay.IsHitTestVisible,"Approach overlay can steal game input.");
                var scene=overlay.GetType().GetField("routeScene",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(overlay)!;var viewport=(Viewport3D)scene.GetType().GetProperty("Viewport",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(scene)!;Check(viewport.Children.Count>=4 && (int)scene.GetType().GetProperty("GateCount",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(scene)!>0,"Landing navigation is not a real 3D model/corridor scene.");
                var steering=(System.Windows.Media.Media3D.QuaternionRotation3D)scene.GetType().GetField("steering",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(scene)!;var arrowVector=new System.Windows.Media.Media3D.RotateTransform3D(steering).Transform(new System.Windows.Media.Media3D.Vector3D(0,0,1));Check(arrowVector.X>0 && arrowVector.Z<0,"3D right-turn cue was mirrored by camera coordinates.");
                var originalBounds=new Rect(overlay.Left,overlay.Top,overlay.Width,overlay.Height);var fullscreen=overlay.GetType().GetMethod("SetFullscreen",BindingFlags.Instance|BindingFlags.NonPublic)!;
                fullscreen.Invoke(overlay,[true,new System.Windows.Interop.WindowInteropHelper(window).Handle]);Check(overlay.Width>originalBounds.Width && overlay.Height>originalBounds.Height,"Full-screen landing HUD did not expand to monitor.");fullscreen.Invoke(overlay,[false,new System.Windows.Interop.WindowInteropHelper(window).Handle]);Check(Math.Abs(overlay.Width-originalBounds.Width)<.1,"Full-screen landing HUD did not restore window bounds.");
                Check(Get<LandingGuidance>("landingGuidance").PathCues.Count>0,"Aircraft guidance frames missing.");
                var bitmap=new RenderTargetBitmap(480,340,96,96,PixelFormats.Pbgra32);bitmap.Render(overlay);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(images,"runway-aircraft-relative-high-left.png")))png.Save(file);
                var corner=new byte[4];bitmap.CopyPixels(new Int32Rect(0,0,1,1),corner,4,0);Check(corner[3]==0,"Landing HUD background is not transparent.");
                var framePixels=new byte[480*340*4];bitmap.CopyPixels(framePixels,480*4,0);Check(Enumerable.Range(0,480*340).Count(i=>framePixels[i*4]>framePixels[i*4+2]*1.5 && framePixels[i*4]>framePixels[i*4+1]*1.15)>100,"Large blue route frames missing.");
                Check(Enumerable.Range(0,480*340).Count(i=>framePixels[i*4+1]>framePixels[i*4]*1.5 && framePixels[i*4+1]>framePixels[i*4+2]*1.5)>20,"Green fly-direction arrow missing.");
                Preference("LandingGuideDistanceKm",2d);Update(sample with{Time=DateTimeOffset.UtcNow,Player=sample.Player! with{Y=.9}});Check(Get<LandingGuidance>("landingGuidance").PathCues.Count==0 && Get<LandingGuidance>("landingGuidance").Phase.Contains("返航方向"),"Landing frames active too far from airport.");Update(sample with{Time=DateTimeOffset.UtcNow,Player=sample.Player! with{Y=.58}});Check(Get<LandingGuidance>("landingGuidance").PathCues.Count>0,"Landing frames did not activate when close.");Preference("LandingGuideDistanceKm",10d);Update(sample with{Time=DateTimeOffset.UtcNow});
                foreach(string typeName in new[]{"MinimapSurface","RadarSurface","TacticalMap3DSurface"})
                {
                    var type=typeof(MainWindow).Assembly.GetType("HoverHub.App."+typeName)!;var surface=(FrameworkElement)Activator.CreateInstance(type,true)!;
                    surface.Width=surface.Height=300;surface.Measure(new Size(300,300));surface.Arrange(new Rect(0,0,300,300));
                    var pixels=new RenderTargetBitmap(300,300,96,96,PixelFormats.Pbgra32);pixels.Render(surface);var bytes=new byte[300*300*4];pixels.CopyPixels(bytes,1200,0);
                    int transparent=Enumerable.Range(0,90000).Count(i=>bytes[i*4+3]==0);Check(transparent>72000,typeName+" retained an opaque panel background.");
                }
                var path=Get<LandingPath>("landingPath");var before=Get<LandingGuidance>("landingGuidance");
                Update(sample with{Time=DateTimeOffset.UtcNow,Player=sample.Player! with{Dx=1,Dy=0}});
                Check(Get<LandingGuidance>("landingGuidance").Runway.Display.X<before.Runway.Display.X && Get<LandingPath>("landingPath")==path,"Turn did not move marker or shifted world path.");
                Update(sample with{Time=DateTimeOffset.UtcNow,Runways=[new(.7,.7,.8,.8)]});
                Check(Get<RunwaySegment>("selectedRunway")==runway && Get<LandingPath>("landingPath")==path,"Target airport switched when source list changed.");
                Update(sample with{Time=DateTimeOffset.UtcNow,Player=null});Check(Field("runwayReading").GetValue(window)==null,"Missing player retained old guidance.");
                Update(sample with{Time=DateTimeOffset.UtcNow.AddSeconds(-5)});Check(Field("runwayReading").GetValue(window)==null,"Stale sample retained guidance.");
                Update(sample with{Time=DateTimeOffset.UtcNow,MapKey="new-map"});Check(Get<Dictionary<string,double>>("runwayElevations").Count==0 && picker.SelectedIndex==-1,"Map switch retained runway calibration/selection.");
                Update(sample with{Time=DateTimeOffset.UtcNow});picker.SelectedIndex=0;Get<CheckBox>("runwayShow").IsChecked=false;Check(!overlay.IsVisible,"Disabled approach overlay stayed visible.");
                Update(sample with{Time=DateTimeOffset.UtcNow,MapKey="airport-only",Runways=[],Airfields=[new(.7,.7)]});picker.SelectedIndex=0;
                Check(Get<LandingGuidance>("landingGuidance").Reading==null,"Point-only airport guessed runway deviations.");
                Update(sample with{Time=DateTimeOffset.UtcNow,Player=sample.Player! with{Dx=null,Dy=null}});Check(Field("landingGuidance").GetValue(window)==null,"Missing heading retained directional guidance.");
                Get<CheckBox>("runwayAuto").IsChecked=true;Update(sample with{Time=DateTimeOffset.UtcNow,MapKey="auto-airport"});Check(Get<RunwaySegment>("selectedRunway")==runway,"Nearest airport was not automatically selected.");
                Update(sample with{Time=DateTimeOffset.UtcNow,MapKey="auto-airport",Runways=[runway,new(.49,.61,.49,.62)]});Check(Get<RunwaySegment>("selectedRunway")==runway,"Locked nearest airport switched while flying.");
                Console.WriteLine("PASS runway manual selection, stopped calibration, live readings, nonactivating/click-through overlay, invalid/stale clearing, map-change reset and disable cleanup.");return;
            }
            if(lyricScrollOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Preference("CapsuleWidgets",new List<CapsuleWidget>{new(){Id="lyric",Kind="lyrics"},new(){Id="cpu",Kind="cpu"}});
                Preference("CapsuleWidth",420d);Preference("CapsuleHeight",56d);Preference("CapsuleRows",1);Preference("ScrollOverflow",true);Preference("ShowLyrics",true);
                string lineText="这是一行非常长的歌词，用来验证移动后的字符仍能完整绘制，最后几个字也不能被提前裁掉——尾巴必须完整";
                Field("lyricSummary").SetValue(window,lineText);
                await Call("ui.mode",new{value="capsule"});await Task.Delay(450);
                var views=Get<Dictionary<string,(TextBlock Label,TextBlock Value,Grid Viewport,TranslateTransform Transform)>>("widgetViews");var line=views["lyric"];
                Check(line.Value.Text==lineText && line.Value.Parent is Canvas,"Lyrics were not hosted in an unconstrained line canvas.");
                Check(line.Value.ActualWidth>line.Viewport.ActualWidth,"Lyrics did not retain their full measured width.");
                var layoutClip=System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(line.Value);
                Check(layoutClip==null || layoutClip.Bounds.Width>=line.Value.ActualWidth-.8,"Moving text retained a narrow internal layout clip.");
                line.Transform.BeginAnimation(TranslateTransform.XProperty,null);line.Transform.X=-(line.Value.ActualWidth-line.Viewport.ActualWidth);
                var last=line.Value.TransformToAncestor(line.Viewport).TransformBounds(line.Value.Inlines.LastInline.ContentEnd.GetCharacterRect(System.Windows.Documents.LogicalDirection.Backward));
                Check(last.Left>=0 && last.Right<=line.Viewport.ActualWidth+.8 && last.Bottom<=line.Viewport.ActualHeight+.8,"Last lyric glyph is outside the fixed viewport.");
                Check(views["cpu"].Transform.X==0,"Lyric motion moved a neighbouring telemetry module.");
                await Snapshot("lyrics-tail-unclipped");
                await Call("hud.preview",new{type="message",title="暂停隐藏歌词动画",body="只保留可见层的动画",seconds="2"});await Task.Delay(340);
                Check(!line.Transform.HasAnimatedProperties,"Hidden lyric loop continued during a HUD notification.");
                Console.WriteLine("PASS full-width lyric canvas, no internal text clip, final glyph visible inside the stationary viewport, unchanged neighbour, hidden lyric animation stopped.");return;
            }
            if(contentSizingOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                Preference("AmbientPrivacy",false);Preference("AmbientEnabled",false);
                await Call("hud.preview",new{type="message",title="五字短消息",body="已完成",seconds="60"});await Task.Delay(380);
                var shortState=await Call("hud.presentation.status");double shortWidth=window.Width,shortHeight=window.Height;
                string longText=string.Concat(Enumerable.Repeat("这是一条超过一百字的通知，验证自然换行、完整详情、边缘裁剪与连续形变。",80));
                await Call("hud.preview",new{type="message",title="自然换行的长通知",body=longText,seconds="60"});await Task.Delay(380);
                Check(window.Width>=shortWidth && window.Height>=shortHeight,"Long notice did not grow from measured content.");
                foreach(var action in FindVisual<Button>(Get<Grid>("UnifiedHudHost")))
                {
                    var point=action.TransformToAncestor(window).Transform(new Point(0,0));
                    Check(point.X>=0 && point.X+action.ActualWidth<=window.Width+.8,"Notification action escaped the measured shell width.");
                }
                await Snapshot("measured-long-preview");
                await Call("hud.detail",new{value="on"});await Task.Delay(430);
                var host=Get<Grid>("UnifiedHudHost");
                var scroll=FindVisual<ScrollViewer>(host).Single();
                Check(scroll.ExtentHeight>scroll.ViewportHeight && window.Height<=640.8,"Long detail lacked bounded scrolling.");
                Check(FindVisual<TextBlock>(host).Any(x=>x.Text==longText),"Current notice body missing from full detail.");
                var state=await Call("hud.presentation.status");long measures=state.GetProperty("layoutMeasures").GetInt64(),generation=state.GetProperty("generation").GetInt64();
                for(int i=0;i<80;i++)typeof(MainWindow).GetMethod("RefreshUnifiedHud",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[true,false]);
                state=await Call("hud.presentation.status");
                Check(state.GetProperty("layoutMeasures").GetInt64()==measures && state.GetProperty("generation").GetInt64()==generation,"Unchanged high-rate refresh remeasured/restarted morph.");
                string id=state.GetProperty("current").GetProperty("id").GetString()!;
                var art=new DrawingImage(new GeometryDrawing(Brushes.SteelBlue,null,new RectangleGeometry(new Rect(0,0,180,100))));art.Freeze();
                typeof(MainWindow).GetMethod("SetHudArtwork",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[id,art]);await Task.Delay(400);
                Check(FindVisual<Image>(host).Any(x=>ReferenceEquals(x.Source,art)),"Image notification was not measured/rendered.");
                await Snapshot("measured-image-detail");
                await Call("hud.detail",new{value="off"});await Call("ui.opacity",new{value="75"});
                long alpha=(await Call("hud.presentation.status")).GetProperty("opacityApplications").GetInt64();
                await Call("hud.preview",new{type="message",title="透明度保持",body="正文不跟随形变淡出",seconds="60"});await Task.Delay(100);
                Check(Math.Abs(window.Opacity-1)<.001,"Background opacity faded the whole window.");await Task.Delay(330);
                Check((await Call("hud.presentation.status")).GetProperty("opacityApplications").GetInt64()==alpha,"Morph repeatedly assigned global opacity.");
                await Call("ui.opacity.reset");await Call("hud.detail",new{value="on"});await Task.Delay(400);
                await Snapshot("measured-short-detail");
                foreach(double scale in new[]{1d,1.25,1.5,2,3})
                {
                    var content=new TextBlock{Text=longText,FontSize=12,TextWrapping=TextWrapping.Wrap};
                    var resolved=HudSizeResolver.Resolve(content,new(HudSizePolicy.AdaptiveContent,new Size(310,210),280,260,640,48,640,scale));
                    Check(resolved.Size.Width<=310 && resolved.Size.Height<=210 && resolved.ScrollRequired,"Small work area overflowed.");
                    Check(Math.Abs(resolved.Size.Width*scale-Math.Round(resolved.Size.Width*scale))<.01 || resolved.Size.Width==310,"DPI pixel rounding failed.");
                    foreach(var rest in new[]{new Rect(-1600,20,200,40),new Rect(-1600,950,200,40),new Rect(-220,950,200,40)})
                    {
                        var work=new Rect(-1600,0,1600,1000);var anchored=HudSizeResolver.Anchor(rest,resolved.Size,work);
                        Check(work.Contains(anchored),"Secondary/negative monitor anchor escaped work area.");
                        if(rest.Y==20)Check(anchored.Top==20,"Top dock moved while growing.");
                    }
                }
                var invalid=HudSizeResolver.Resolve(new TextBlock{Text=""},new(HudSizePolicy.StableTemplate,new Size(300,200),double.NaN,double.NaN,double.PositiveInfinity));
                Check(double.IsFinite(invalid.Size.Width) && invalid.Size.Height>0,"Empty/invalid sizing produced nonfinite geometry.");
                foreach(bool spring in new[]{false,true})
                {
                    var start=HudMotionCurve.Sample(10,200,127,.24,0,spring);var end=HudMotionCurve.Sample(10,200,127,.24,1,spring);
                    Check(start.Value==10 && Math.Abs(start.Velocity-127)<.001 && Math.Abs(end.Value-200)<.001 && Math.Abs(end.Velocity)<.001,"Motion endpoint/velocity continuity failed.");
                    var mid=HudMotionCurve.Sample(10,200,127,.24,.4,spring);
                    var reverse=HudMotionCurve.Sample(mid.Value,5,mid.Velocity,.23,0,spring);
                    Check(Math.Abs(reverse.Value-mid.Value)<.001 && Math.Abs(reverse.Velocity-mid.Velocity)<.001,"Reverse animation lost current velocity.");
                }
                await Call("information.clear");await Call("hud.performance",new{value="on"});
                await Call("hud.preview",new{type="message",title="",body="",seconds="60"});
                Check(!(await Call("hud.presentation.status")).GetProperty("transitioning").GetBoolean() && window.Height>=48,"Reduced-motion/empty content failed.");
                await Call("hud.preview",new{type="message",title=string.Concat(Enumerable.Repeat("极端长度🙂",600)),body="第一行\n第二行\n第三行",seconds="60"});
                Check(window.Width<=640.8 && window.Height<=180.8,"Extreme title escaped preview limits.");
                await Call("hud.performance",new{value="off"});
                Console.WriteLine("PASS measured short/long/multiline/image details, bounded scrolling, cached 80 refreshes, alpha preference, five simulated DPI/work-area policies, negative monitor coordinates, empty/invalid data and continuous motion velocity.");return;
            }
            if(motionStabilityOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                var hwnd=new System.Windows.Interop.WindowInteropHelper(window).Handle;var dpi=VisualTreeHelper.GetDpi(window);
                ClipNative.SetWindowPos(hwnd,0,(int)(window.Left*dpi.DpiScaleX),(int)(window.Top*dpi.DpiScaleY),(int)(400*dpi.DpiScaleX),(int)(100*dpi.DpiScaleY),0x214);
                await Task.Delay(80);Console.WriteLine($"Native probe Width={window.Width} Height={window.Height} Actual={window.ActualWidth}x{window.ActualHeight}");
                Preference("CapsuleWidth",520d);Preference("CapsuleHeight",56d);Preference("CapsuleRows",2);Preference("ExpandedWidth",492d);Preference("ExpandedHeight",600d);
                await Call("ui.mode",new{value="capsule"});await Task.Delay(400);
                var before=new Rect(window.Left,window.Top,window.Width,window.Height);
                for(int i=0;i<20;i++){await Call("ui.mode",new{value="expanded"});await Task.Delay(45);await Call("ui.mode",new{value="capsule"});await Task.Delay(45);}
                await Task.Delay(450);var after=new Rect(window.Left,window.Top,window.Width,window.Height);
                Console.WriteLine($"Collapse cycles before={before} after={after}");
                Check(Math.Abs(before.Left-after.Left)<1 && Math.Abs(before.Top-after.Top)<1,"Repeated interrupted open/collapse drifted from the idle anchor.");
                // A tall expanded panel may touch/overrun the work-area bottom. It must
                // not silently change a top-anchored capsule into a bottom-anchored one.
                window.Top=SystemParameters.WorkArea.Bottom-100;await Task.Delay(350);
                double edgeTop=window.Top,edgeLeft=window.Left;
                await Call("ui.mode",new{value="expanded"});await Task.Delay(380);
                await Call("ui.mode",new{value="capsule"});await Task.Delay(380);
                Check(Math.Abs(window.Top-edgeTop)<1 && Math.Abs(window.Left-edgeLeft)<1,"Expanded bounds incorrectly reclassified the capsule dock edge.");
                Field("hudUserDragging").SetValue(window,true);
                long duringDrag=(await Call("hud.presentation.status")).GetProperty("generation").GetInt64();
                typeof(MainWindow).GetMethod("RefreshUnifiedHud",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[true,true]);
                Check((await Call("hud.presentation.status")).GetProperty("generation").GetInt64()==duringDrag,"Background refresh fought a user drag.");
                Field("hudUserDragging").SetValue(window,false);
                Field("collapsePointerOrigin").SetValue(window,new Point(100,100));
                var canHover=typeof(MainWindow).GetMethod("CanAutoExpandAt",BindingFlags.Instance|BindingFlags.NonPublic)!;
                Check(!(bool)canHover.Invoke(window,[new Point(100,100)])! && !(bool)canHover.Invoke(window,[new Point(102,101)])!,"Stationary/rounding-only pointer re-expanded a manually collapsed HUD.");
                Check((bool)canHover.Invoke(window,[new Point(110,100)])!,"Actual pointer movement failed to rearm hover.");
                var stats=await Call("hud.presentation.status");
                Check(stats.GetProperty("nativeBoundsUpdates").GetInt64()<=stats.GetProperty("geometryFrames").GetInt64()+100,"Multiple native bounds commits per animation frame.");
                var idleGeneration=(await Call("hud.presentation.status")).GetProperty("generation").GetInt64();
                for(int i=0;i<12;i++){typeof(MainWindow).GetMethod("RefreshUnifiedHud",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[true,false]);await Task.Delay(40);}
                Check((await Call("hud.presentation.status")).GetProperty("generation").GetInt64()==idleGeneration,"Idle refresh restarted geometry animations.");
                await Snapshot("stable-idle-after-20-cycles");
                Console.WriteLine("PASS 20 interrupted cycles, stable dock at work-area edge, stationary-pointer collapse guard, real-move rearm, drag refresh suppression, atomic frame bounds and no idle animation restart.");return;
            }
            if(islandOnly || capsuleNoticeOnly)
            {
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                await Call("hud.height.preset",new{value="one"});await Call("ui.mode",new{value="capsule"});await Task.Delay(320);
                var idleBounds=new Rect(window.Left,window.Top,window.Width,window.Height);int count=Windows.Count;
                for(int i=0;i<10;i++){await Call("hud.preview",new{type="music",title="歌曲 "+i,body="歌手",seconds="1"});await Task.Delay(35);}
                await Task.Delay(300);var s=await Call("hud.presentation.status");
                Check(s.GetProperty("current").GetProperty("title").GetString()=="歌曲 9" && Windows.Count==count && s.GetProperty("notificationWindows").GetInt32()==0,"Music burst created a window or queued stale tracks.");
                Check(window.Height>idleBounds.Height && Math.Abs(window.Top-idleBounds.Top)<.1,"Summary did not morph the original top-anchored capsule.");
                Check(Get<Grid>("UnifiedHudHost").Parent!=null && Get<Grid>("UnifiedHudHost").IsVisible,"Summary host was detached or hidden.");
                await Snapshot("island-music");
                for(int i=0;i<5;i++){await Call("hud.preview",new{type="message",title="消息 "+i,body="正文内容",seconds="1"});await Task.Delay(30);}
                await Call("hud.detail",new{value="on"});await Task.Delay(90);double mid=window.Height;
                await Call("hud.detail",new{value="off"});Check(Math.Abs(window.Height-mid)<3,"Interrupted detail animation reset visual state.");
                await Task.Delay(320);await Call("hud.detail",new{value="on"});await Task.Delay(320);
                Check(window.Height>idleBounds.Height && window.Height<=640.8 && Math.Abs(window.Top-idleBounds.Top)<.1 && Windows.Count==count,"Details used a new window or moved the top anchor.");
                await Snapshot("island-detail");
                await Call("hud.preview",new{type="message",title="悬停保持",body="正文",seconds="3"});
                Field("capsulePointerInside").SetValue(window,true);Get<HudPresentation>("hudPresentation").Clear();
                typeof(MainWindow).GetMethod("RefreshUnifiedHud",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[false,false]);
                Check((await Call("hud.presentation.status")).GetProperty("current").ValueKind!=JsonValueKind.Null,"Hover did not retain the notice.");
                Field("capsulePointerInside").SetValue(window,false);Field("hudHoverHoldUntil").SetValue(window,DateTimeOffset.MinValue);
                typeof(MainWindow).GetMethod("RefreshUnifiedHud",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[true,false]);await Task.Delay(100);
                await Call("hud.preview",new{type="message",title="回缩中到达",body="新正文",seconds="1"});await Task.Delay(330);
                Check(Get<Grid>("UnifiedHudHost").Opacity>.9 && window.Height>idleBounds.Height,"Arrival during collapse left a hidden host or snapped to idle.");
                await Call("ambient.context",new{value="focus"});await Task.Delay(300);
                Check(window.Height<=84 && !(await Call("hud.presentation.status")).GetProperty("detail").GetBoolean(),"Game preview unexpectedly opened large details.");
                await Call("information.clear");await Task.Delay(400);
                Check(Math.Abs(window.Width-idleBounds.Width)<1 && Math.Abs(window.Height-idleBounds.Height)<1 && Math.Abs(window.Top-idleBounds.Top)<.1,"Automatic collapse did not restore the capsule.");
                await Call("hud.mini",new{value="on"});await Task.Delay(300);
                await Call("hud.preview",new{type="message",title="悬停时到达",body="正文",seconds="1"});await Task.Delay(300);
                await Call("information.clear");await Task.Delay(400);
                Check(Math.Abs(window.Width-idleBounds.Width)<1 && Math.Abs(window.Height-idleBounds.Height)<1,"Notification during mini HUD left an oversized idle capsule.");
                await Call("ui.module",new{value="warthunder"});Field("warThunderEnabled").SetValue(window,true);
                typeof(MainWindow).GetMethod("EnsureRadarWindow",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Check(!(await Call("radar.status")).GetProperty("ownOverlay").GetBoolean(),"Ghost did not default off.");
                await Call("ui.module",new{value="media"});
                typeof(MainWindow).GetMethod("RenderWarThunder",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Check(!Get<Window>("radarWindow").IsVisible,"Ghost reopened outside WT after being disabled.");
                Preference("WarThunderPlayerName","FixturePilot");Preference("DogtagsEnabled",false);
                var baseline=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(false,"","",null,null,null,null,null),null,[],"fixture",false,false,"running",0,0,[new("hudmsg","available",[])],[]);
                var feedback=typeof(MainWindow).GetMethod("ProcessHudKillFeedback",BindingFlags.NonPublic|BindingFlags.Instance)!;
                feedback.Invoke(window,[baseline]);var combat=baseline with{HudRecords=[new("damage",12,20,"FixturePilot (Tank) 击毁了 TargetPlayer (TargetTank)")]};
                feedback.Invoke(window,[combat]);var kill=Get<HudPresentation>("hudPresentation").Items.Single(x=>x.Category=="kill");
                feedback.Invoke(window,[combat]);Check(Get<HudPresentation>("hudPresentation").Items.Single(x=>x.Category=="kill").Sequence==kill.Sequence && kill.Body.Contains("TargetPlayer"),"Confirmed kill feedback was missing or duplicated with dogtags disabled.");
                Check(WarThunderPlayerIdentity.StatSharkUrl("12345")=="https://statshark.net/player/12345" && WarThunderPlayerIdentity.StatSharkUrl("../bad")=="https://statshark.net/","StatShark URL validation failed.");
                Check((await Call("system.status")).GetProperty("focus").GetProperty("overlayActivations").GetInt64()==0,"Notification morph activated the HUD.");
                await Call("information.clear");await Call("ui.mode",new{value="capsule"});await Task.Delay(380);
                var mediaType=typeof(MainWindow).Assembly.GetType("HoverHub.App.MediaState")!;
                Array MediaFixture(string title,string playback)
                {
                    var array=Array.CreateInstance(mediaType,1);
                    array.SetValue(Activator.CreateInstance(mediaType,["fixture-session","cloudmusic.exe",title,"测试歌手",playback,true,true,true,true,true,"测试专辑",120d]),0);return array;
                }
                void ObserveFixture(Array states)
                {
                    Field("mediaStates").SetValue(window,states);Field("musicPrimed").SetValue(window,true);
                    typeof(MainWindow).GetMethod("ObserveMusicInformation",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[states]);
                    typeof(MainWindow).GetMethod("UpdateMediaChoices",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null);
                    typeof(MainWindow).GetMethod("RefreshUnifiedHud",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,[true,false]);
                }
                ObserveFixture(MediaFixture("元数据歌曲一","Playing"));await Task.Delay(300);
                IEnumerable<T> MediaDescendants<T>(DependencyObject root) where T:DependencyObject
                {for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var child=VisualTreeHelper.GetChild(root,i);if(child is T t)yield return t;foreach(var nested in MediaDescendants<T>(child))yield return nested;}}
                var musicHost=Get<Grid>("UnifiedHudHost");
                Check(MediaDescendants<TextBlock>(musicHost).Any(x=>x.Text=="元数据歌曲一") && !MediaDescendants<TextBlock>(musicHost).Any(x=>x.Text.Contains("cloudmusic.exe")),"Music metadata/source presentation leaked raw IDs.");
                await Call("hud.detail",new{value="on"});await Task.Delay(360);
                Check(MediaDescendants<Button>(musicHost).Any(x=>x.ToolTip?.ToString()=="暂停" && x.Content is System.Windows.Shapes.Path) && !MediaDescendants<TextBlock>(musicHost).Any(x=>x.Text.Contains("击毁")),"Music detail lacked explicit controls or mixed in game notification history.");
                Check(MediaDescendants<ProgressBar>(musicHost).All(x=>x.Visibility==Visibility.Collapsed),"Missing timeline rendered a fabricated progress bar.");
                var fittedCard=musicHost.Children.OfType<MusicCardView>().Single();
                fittedCard.Measure(new Size(fittedCard.Width,double.PositiveInfinity));
                Console.WriteLine($"Music fit window={window.Height} card={fittedCard.DesiredSize} decision={Get<HudSizeDecision>("measuredHudSize")}");
                Check(Math.Abs(window.Height-Math.Ceiling(fittedCard.DesiredSize.Height)-2)<2,"Music detail retained empty fixed-height space.");
                await Snapshot("island-music-detail");
                long beforePause=Get<long>("unifiedContentGeneration");
                ObserveFixture(MediaFixture("元数据歌曲一","Paused"));await Task.Delay(200);
                Check(MediaDescendants<Button>(musicHost).Any(x=>x.ToolTip?.ToString()=="播放" && x.Content is System.Windows.Shapes.Path) && Get<long>("unifiedContentGeneration")==beforePause,"Pause failed to update the icon in place, or rebuilt the card.");
                ObserveFixture(MediaFixture("元数据歌曲二","Playing"));await Task.Delay(300);
                Check((await Call("hud.presentation.status")).GetProperty("current").GetProperty("title").GetString()=="元数据歌曲二" && Get<bool>("hudDetail"),"Track change retained obsolete metadata or collapsed an expanded music card.");
                double stableMusicWidth=window.Width;
                ObserveFixture(MediaFixture(string.Concat(Enumerable.Repeat("超长歌曲名称",50)),"Playing"));await Task.Delay(380);
                Check(Math.Abs(window.Width-stableMusicWidth)<1,"Long music title changed stable template width.");
                var original=MediaFixture("原媒体","Playing");var two=Array.CreateInstance(mediaType,2);two.SetValue(original.GetValue(0),0);
                two.SetValue(new HoverHub.App.MediaState("fixture-second","spotify.exe","另一个播放器","另一歌手","Playing",false,true,true,true,true,"",120),1);
                ObserveFixture(two);await Task.Delay(380);
                var pickerCard=musicHost.Children.OfType<MusicCardView>().Single();
                Check(((ComboBox)pickerCard.FindName("SessionPicker")).IsVisible && pickerCard.SelectSessionCommand?.CanExecute("fixture-second")==true,"Expanded music did not expose session switching.");
                pickerCard.SelectSessionCommand!.Execute("fixture-second");await Task.Delay(430);
                var chosen=musicHost.Children.OfType<MusicCardView>().Single();
                Check(((MediaSessionViewModel)chosen.DataContext).SessionId=="fixture-second" && chosen.SelectedSessionId=="fixture-second","Picker did not switch the displayed session.");
                double firstTarget=(await Call("hud.presentation.status")).GetProperty("target").GetProperty("bounds").GetProperty("height").GetDouble();
                await Task.Delay(600);
                Check(Math.Abs((await Call("hud.presentation.status")).GetProperty("target").GetProperty("bounds").GetProperty("height").GetDouble()-firstTarget)<1,"First media layout shrank after deferred metadata/bindings.");
                var mainEntry=MediaDescendants<Button>(musicHost).Single(x=>x.ToolTip?.ToString()=="主界面");
                Check(mainEntry.IsVisible && mainEntry.IsEnabled,"Playing music hid/disabled the main HUD entry.");
                mainEntry.Command.Execute(null);await Task.Delay(380);
                Check((await Call("system.status")).GetProperty("appearance").GetProperty("mode").GetString()=="expanded" && Get<System.Windows.Controls.Primitives.UniformGrid>("ModuleTabs").IsVisible,"Music entry opened only a music detail instead of the main tabs.");
                ObserveFixture(Array.CreateInstance(mediaType,0));await Task.Delay(400);
                Check((await Call("hud.presentation.status")).GetProperty("current").ValueKind==JsonValueKind.Null,"Exited player left a stale music card.");
                Console.WriteLine("PASS music metadata/explicit controls/pause/track change/session exit/progress guards, single HWND, 10 tracks/5 messages, top anchor, native expand/interrupt/reverse, hover hold, return to idle, game preview, Ghost off outside WT, exact/dedup kill feedback, StatShark links, noactivation.");return;
            }
            if(ambientKitOnly)
            {
                using var kitStream=typeof(MainWindow).Assembly.GetManifestResourceStream("HoverHub.App.Assets.Ambient.tokens.json")!;
                using var kit=JsonDocument.Parse(kitStream);
                foreach(var (resource,key) in new[]{("Surface","surface"),("SurfaceSecondary","surfaceRaised"),("TextPrimary","textPrimary"),("TextSecondary","textSecondary"),("Muted","textMuted"),("Outline","border"),("Accent","accent")})
                    Check(((SolidColorBrush)window.FindResource(resource)).Color==(Color)ColorConverter.ConvertFromString(kit.RootElement.GetProperty("colors").GetProperty(key).GetString()!),"Design token mismatch: "+resource);
                Check(Get<Image>("CapsuleDragGlyph").Source is DrawingImage image && image.IsFrozen,"SVG asset did not become a cached native vector.");
                await Call("hud.preview",new{type="message",title="设计包事件",body="单次柔光，保持轮廓连续",seconds="1"});await Task.Delay(100);
                var stroke=Get<System.Windows.Shapes.Path>("PulseTrack");
                Check(Get<bool>("notificationPulseActive") && stroke.StrokeDashArray==null && stroke.Opacity<=.45 && Get<System.Windows.Shapes.Path>("PulsePath").Visibility==Visibility.Collapsed,"Accent feedback became a moving/segmented border.");
                await Task.Delay(550);
                Check(!Get<bool>("notificationPulseActive") && !Get<System.Windows.Threading.DispatcherTimer>("notificationPulseTimer").IsEnabled,"480ms flash kept repainting.");
                await Call("hud.detail",new{value="on"});await Task.Delay(1300);
                Check(Get<bool>("hudDetail") && Get<bool>("hudPinned"),"Explicit detail lost its user-held lifetime.");
                await Call("hud.preview",new{type="message",title="待处理消息",body="等待读完当前详情",seconds="2"});
                Check((await Call("hud.presentation.status")).GetProperty("current").GetProperty("title").GetString()=="设计包事件","New event replaced user-opened details.");
                await Call("hud.detail",new{value="off"});await Task.Delay(340);
                Check((await Call("hud.presentation.status")).GetProperty("current").GetProperty("title").GetString()=="待处理消息","Deferred latest event was lost.");
                await Snapshot("ambient-notice");await Call("information.clear");await Task.Delay(400);
                await Snapshot("ambient-idle");
                Console.WriteLine("PASS kit tokens, embedded cached SVG, nonmoving 480ms flash/timer stop, explicit detail hold/deferred latest event, original HWND/theme templates. Snapshots: "+images);return;
            }
            if(tileGalleryOnly)
            {
                IEnumerable<T> Descendants<T>(DependencyObject root) where T:DependencyObject
                {for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var child=VisualTreeHelper.GetChild(root,i);if(child is T t)yield return t;foreach(var nested in Descendants<T>(child))yield return nested;}}
                Get<System.Windows.Threading.DispatcherTimer>("timer").Stop();
                await Call("ui.module",new{value="warthunder"});Field("warThunderEnabled").SetValue(window,true);
                var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"fixture","tank",900,12,3,4,10),null,[],"map",true,true,"running",0,0,[new("indicators","available",[])],[],new Dictionary<string,string>{{"rpm","900"}},null,new Dictionary<string,string>{{"custom, %","42"}});
                Field("warThunderSnapshot").SetValue(window,sample);
                typeof(MainWindow).GetMethod("UpdateWarThunderPanel",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null);
                await Call("hud.widgets.open");await Task.Delay(300);
                Check(Get<StackPanel>("MainTileEditorHost").Visibility==Visibility.Visible && Get<StackPanel>("WarThunderPanel").Visibility==Visibility.Collapsed,"Editor did not merge into the main HUD content.");
                var editor=Get<FrameworkElement>("mainTileEditor");
                Check(Get<Button>("SettingsTab").Visibility==Visibility.Visible,"Preferences navigation is hidden.");
                var choices=(System.Collections.IEnumerable)typeof(MainWindow).GetMethod("WtChoices",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null)!;
                Check(choices.Cast<object>().Any(x=>x.GetType().GetProperty("Key")!.GetValue(x)?.ToString()=="indicator:repair_time"),"Repair time missing without active repair.");
                void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Click(Descendants<Button>(editor).First(x=>x.Content?.ToString()=="＋ 添加组件"));await Task.Delay(200);
                Check(Descendants<Button>(editor).Any(x=>x.Content?.ToString()=="发动机转速\n仪表原始字段" && x.ToolTip?.ToString()?.Contains("indicator/rpm")==true),"Gallery lacked translated raw field/original-key help.");
                Click(Descendants<Button>(editor).First(x=>x.Content?.ToString()=="custom, %\nstate · 接口标注单位"));await Task.Delay(150);
                var state=await Call("radar.widgets.status");var added=state.GetProperty("ground").EnumerateArray().Last();string addedId=added.GetProperty("id").GetString()!;
                Check(added.GetProperty("key").GetString()=="state:custom, %" && !Get<TextBlock>("WarThunderCapsuleText").Text.Contains("42") && Get<Dictionary<string,TextBlock>>("wtMetricViews")[addedId].Text=="42","Raw field was lost from details or leaked into capsule.");
                string first=state.GetProperty("ground")[0].GetProperty("id").GetString()!;
                editor.GetType().GetMethod("DropTile",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(editor,[addedId,first,false]);
                Check((await Call("radar.widgets.status")).GetProperty("ground")[0].GetProperty("id").GetString()==addedId,"Drag reorder did not persist order.");
                var tiles=(WrapPanel)editor.GetType().GetField("tiles",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(editor)!;
                ((Border)tiles.Children[0]).RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.Input.Mouse.MouseUpEvent});
                var capsuleCheck=Descendants<CheckBox>(editor).First(x=>x.Content?.ToString()=="显示在详情");
                capsuleCheck.IsChecked=false;capsuleCheck.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Check(!Get<Dictionary<string,TextBlock>>("wtMetricViews").ContainsKey(addedId) && !Get<TextBlock>("WarThunderCapsuleText").Text.Contains("42"),"Inline detail toggle failed or raw value leaked.");
                capsuleCheck.IsChecked=true;capsuleCheck.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Descendants<Slider>(editor).First().Value=1.4;
                Check((await Call("radar.widgets.status")).GetProperty("ground")[0].GetProperty("fontScale").GetDouble()==1.4,"Inline font change was not applied.");
                Check(File.ReadAllText(Path.Combine(data,"layout.json")).Contains(addedId),"Gallery edits were not persisted.");
                Check((await Call("radar.widgets.status")).GetProperty("air").GetArrayLength()==4,"Ground edits changed air configuration.");
                var refresh=typeof(MainWindow).GetMethod("UpdateWarThunderPanel",BindingFlags.NonPublic|BindingFlags.Instance)!;
                var safeFields=(System.Collections.IEnumerable)typeof(MainWindow).GetMethod("WtCapsuleFields",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null)!;
                Check(safeFields.Cast<object>().Count()<=3 && safeFields.Cast<object>().All(x=>!x.GetType().GetProperty("Key")!.GetValue(x)!.ToString()!.Contains(':')),"Capsule did not cap/filter telemetry fields.");
                Field("warThunderSnapshot").SetValue(window,sample with{Vehicle=sample.Vehicle with{Rpm=-1}});refresh.Invoke(window,null);
                Check(!Get<TextBlock>("WarThunderCapsuleText").Text.Contains("-1"),"Unavailable engine reading leaked as a negative debug value.");
                Field("warThunderSnapshot").SetValue(window,sample with{StateValid=false});refresh.Invoke(window,null);
                Check(!Get<TextBlock>("WarThunderCapsuleText").Text.Contains("42"),"Invalid state retained a stale selected value.");
                Field("warThunderSnapshot").SetValue(window,sample with{StateValid=false,StateValues=new Dictionary<string,string>()});refresh.Invoke(window,null);
                var retained=(GalleryChoice[])typeof(MainWindow).GetMethod("WtChoices",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null)!;
                Check(retained.Any(x=>x.Key=="state:custom, %"),"Conditional/unknown field disappeared when absent from the next response.");
                Check((string)typeof(MainWindow).GetMethod("WtFieldValue",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,["state:custom, %"])! =="暂无数据","Absent conditional field did not show a no-data placeholder.");
                Check(File.ReadAllText(Path.Combine(data,"layout.json")).Contains("state:custom, %"),"Observed field names were not saved across restart.");
                Field("warThunderSnapshot").SetValue(window,sample);refresh.Invoke(window,null);
                Check((string)typeof(MainWindow).GetMethod("WtFieldValue",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,["state:custom, %"])! =="42","Returning conditional data did not recover without re-adding.");
                var picker=Get<StackPanel>("WarThunderPanel").Children.OfType<Expander>().Last();
                Check(picker.Header.ToString()!.Contains("默认关闭") && !picker.IsExpanded && !(await Call("radar.visual.status")).GetProperty("enabled").GetBoolean(),"Screenshot mode was not collapsed/default-off at the bottom.");
                await Snapshot("main-hud-component-gallery");
                await Call("ui.module",new{value="media"});await Call("hud.widgets.open");
                editor=Get<FrameworkElement>("mainTileEditor");Click(Descendants<Button>(editor).First(x=>x.Content?.ToString()=="＋ 添加组件"));await Task.Delay(100);
                int before=(await Call("hud.widgets.status")).GetProperty("items").GetArrayLength();
                Click(Descendants<Button>(editor).First(x=>x.Content?.ToString()=="整机 CPU\nHUD 组件"));
                Check((await Call("hud.widgets.status")).GetProperty("items").GetArrayLength()==before+1,"Shared gallery did not add a normal widget.");
                await Snapshot("main-hud-normal-gallery");
                Console.WriteLine("PASS main HUD gallery/click-add/raw telemetry/capsule/reorder/persistence/independent aircraft profile/invalid values/default-off screenshot/normal widgets.");return;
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
                await Call("ui.pulse.style",new{duration="600",laps="1",timing="duration"});await Task.Delay(700);
                await Call("information.publish",new { category="system",source="测试",title="长通知",body=new string('测',35),level="basic",seconds="1" });
                var read=Get<CapsuleNoticeClock>("capsuleReadClock"); Check(read.ReadingSeconds>1,"Long text did not reserve a full scroll pass.");
                await Task.Delay(1100);
                Check(Get<Border>("CapsuleNoticeOverlay").Visibility==Visibility.Visible,"Notification expired during reading.");
                Check(Get<TextBlock>("CapsuleNoticeTitle").RenderTransform is TranslateTransform scroll && scroll.X<0,"Long notification did not scroll.");
                typeof(MainWindow).GetMethod("UpdateCapsuleProgress",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Check(Get<double?>("capsuleProgressValue")==1,"Countdown advanced while text was scrolling.");
                Check(!Get<bool>("notificationPulseActive") && !Get<System.Windows.Threading.DispatcherTimer>("notificationPulseTimer").IsEnabled,"One-shot event feedback kept animating during reading.");
                Check(((SolidColorBrush)Get<Border>("CapsuleProgressFill").Background).Color==(Color)ColorConverter.ConvertFromString("#F4A261"),"Custom bar color missing.");
                await Snapshot("notification-reading-bar");
                await Task.Delay(Math.Max(0,(int)(read.ReadingUntil-DateTimeOffset.UtcNow).TotalMilliseconds)+250);
                typeof(MainWindow).GetMethod("UpdateCapsuleProgress",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                Check(Get<double?>("capsuleProgressValue") is >0 and <1,"Post-reading countdown did not decrease.");
                Check(!Get<bool>("notificationPulseActive"),"Expired event glow replayed as a progress indicator.");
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
                Field("capsuleTimelineId").SetValue(window,"fixture|song|Paused"); Field("nextCapsuleTimelineRead").SetValue(window,DateTimeOffset.UtcNow.AddMinutes(1));
                Field("capsuleProgressTimeline").SetValue(window,new HoverHub.Core.MediaTimeline(25,100,false,1,DateTimeOffset.UtcNow));
                await Call("hud.progress.configure",new { source="music" }); Check(Get<double?>("capsuleProgressValue")==.25 && Get<Grid>("CapsuleProgressTrack").Visibility==Visibility.Collapsed && Get<Grid>("CompactMusicProgress").Visibility==Visibility.Visible,"Music timeline was missing or painted along the outer capsule edge.");
                await Call("hud.progress.configure",new { source="gpu" }); Check(Get<double?>("capsuleProgressValue")==null,"Unavailable GPU was reported as zero.");
                await Call("hud.progress.configure",new { enabled="off" }); Check(Get<Grid>("CapsuleProgressTrack").Visibility==Visibility.Collapsed,"Bar off switch failed.");
                Console.WriteLine("PASS read-then-dwell clock, reflow/latest identity, actual marquee movement beyond original expiry, full bar until read, countdown/restore, CPU/memory/music percentages, missing GPU, color/style/thickness and disable. Snapshots: "+images); return;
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
                // Confirmed kills intentionally expand the same HUD; isolate the speech caption
                // from that existing notification before checking compact caption geometry.
                await Call("information.clear");await Task.Delay(350);
                Check(Get<TextBlock>("WarThunderCapsuleText").Visibility==Visibility.Visible && Math.Abs(window.Width-originalBounds.Width)<1 && Math.Abs(window.Height-originalBounds.Height)<1,$"Caption was hidden or changed capsule geometry: {Get<TextBlock>("WarThunderCapsuleText").Visibility}, {originalBounds.Width}x{originalBounds.Height} -> {window.Width}x{window.Height}.");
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
                await Call("ui.module",new { value="warthunder" });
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
                await Task.Delay(80);
                Check((bool)wheelType.GetProperty("Installed",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(wheel)!,"Native wheel hook failed to install.");
                ClipNative.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(ghost).Handle,out var rectangle);
                var handleWheel=wheelType.GetMethod("HandleWheel",BindingFlags.NonPublic|BindingFlags.Instance)!;
                bool Wheel(int delta,bool ctrl,int x,int y)=>(bool)handleWheel.Invoke(wheel,[delta,ctrl,x,y])!;
                var backgroundWheel=Task.Run(()=>Wheel(120,true,rectangle.Left+5,rectangle.Top+5));
                Check(backgroundWheel.Wait(300) && backgroundWheel.Result,"Mouse callback blocked on or accessed the busy WPF thread.");
                await Task.Delay(50);
                await Call("radar.configure",new { mapRadius="0.5" });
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
                var mapType=mapWindow.GetType();var mapFlags=BindingFlags.Instance|BindingFlags.NonPublic;
                mapType.GetProperty("Tactical3D",mapFlags)!.SetValue(mapWindow,true);
                var cameraInteraction=mapType.GetMethod("SetTacticalInteraction",mapFlags)!;
                cameraInteraction.Invoke(mapWindow,[true]);
                Check((Style(mapWindow)&0x20)==0 && (Style(mapWindow)&0x08000000)!=0,"3D interaction could activate the map or remained click-through.");
                var tactical=(FrameworkElement)mapType.GetField("tactical",mapFlags)!.GetValue(mapWindow)!;
                var settings=Get<object>("airRadarSettings");double zoom=(double)settings.GetType().GetProperty("ViewZoom")!.GetValue(settings)!;
                tactical.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,120){RoutedEvent=UIElement.MouseWheelEvent});
                Check((double)settings.GetType().GetProperty("ViewZoom")!.GetValue(settings)!>zoom,"3D wheel did not update the shared camera.");
                cameraInteraction.Invoke(mapWindow,[false]);double disabledZoom=(double)settings.GetType().GetProperty("ViewZoom")!.GetValue(settings)!;
                tactical.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,120){RoutedEvent=UIElement.MouseWheelEvent});
                Check((Style(mapWindow)&0x08000020)==0x08000020 && (double)settings.GetType().GetProperty("ViewZoom")!.GetValue(settings)! == disabledZoom,"3D off mode retained mouse interception.");
                mapType.GetProperty("Tactical3D",mapFlags)!.SetValue(mapWindow,false);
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
                Check(Get<System.Windows.Controls.Primitives.UniformGrid>("WarThunderCustomMetrics").Children.Count==4 && Get<System.Windows.Controls.Primitives.UniformGrid>("WarThunderGroundMetrics").Visibility == Visibility.Collapsed,"Aircraft retained tank-specific metrics.");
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
                Check((await Call("hud.presentation.status")).GetProperty("notificationWindows").GetInt32()==0,"Notification created a detached window.");
                Check(Get<Grid>("UnifiedHudHost").Parent is Grid,"Notification did not remain in the main shell.");
                await Call("hud.detail",new{value="on"});await Task.Delay(320);
                Check(window.Height>=300,"Details did not expand the same HUD.");
                await Call("ambient.read");await Task.Delay(400);
                Check(Get<Grid>("UnifiedHudHost").Visibility==Visibility.Collapsed,"Read left notification content visible.");
                Console.WriteLine("PASS real hover geometry and click, unified HUD details/read lifecycle.");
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
                        Check(ClipNative.GetWindowRgn(hwnd, region) == 0, "Integer native region competes with the WPF alpha clip");
                        var clip = Get<Grid>("Shell").Clip.Bounds;
                        var dpi = VisualTreeHelper.GetDpi(window);
                        var morph = Get<object>("hudMorph");
                        var target = morph.GetType().GetProperty("Target", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(morph)!;
                        var currentTarget = (Rect)target.GetType().GetProperty("Bounds")!.GetValue(target)!;
                        Check(Math.Abs(window.ActualWidth - currentTarget.Width) <= 2 && Math.Abs(window.ActualHeight - currentTarget.Height) <= 2,
                            $"{phase}: layout remained {window.ActualWidth}x{window.ActualHeight}, target {currentTarget.Width}x{currentTarget.Height}");
                        Check(Math.Abs((native.Right - native.Left) - currentTarget.Width * dpi.DpiScaleX) <= 3 && Math.Abs((native.Bottom - native.Top) - currentTarget.Height * dpi.DpiScaleY) <= 3,
                            $"{phase}: native size differs from target at DPI {dpi.DpiScaleX}");
                        Check(Math.Abs(clip.Width - window.ActualWidth) < 2 && Math.Abs(clip.Height - window.ActualHeight) < 2, $"{phase}: stale WPF clip {clip}, actual {window.ActualWidth}x{window.ActualHeight}");
                        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth),(int)Math.Ceiling(window.ActualHeight),96,96,PixelFormats.Pbgra32);
                        bitmap.Render(Get<Grid>("Shell"));var corner=new byte[4];bitmap.CopyPixels(new Int32Rect(0,0,1,1),corner,4,0);
                        Check(corner[3]==0,$"{phase}: opaque/white rectangle at rounded transparent corner");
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
                    await Call("ambient.retreat"); await Task.Delay(380); CheckClipping("retreat-" + i);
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
                Console.WriteLine("PASS single WPF alpha clip/no integer native region, transparent corner pixels, HWND/layout size agreement after edge expansion, redirection and retreat, periodic refresh stopped");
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
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int width,int height,uint flags);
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
