using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Markup;
using System.Xml.Linq;
using HoverHub.App;

namespace HoverHub.RenderLab;

// Separate executable. Never starts MainWindow, services, media controls, hooks or config writes.
internal static class Program
{
    [STAThread] static void Main(string[] args)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        XNamespace ns="http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var source=XDocument.Load(Path.Combine(AppContext.BaseDirectory,"AppResources.source.xaml"));
        app.Resources=(ResourceDictionary)XamlReader.Parse(new XElement(ns+"ResourceDictionary",new XAttribute(XNamespace.Xmlns+"x","http://schemas.microsoft.com/winfx/2006/xaml"),source.Root!.Element(ns+"Application.Resources")!.Elements()).ToString());
        app.Startup+=async (_,_)=>
        {
            try { await Run(args); app.Shutdown(); }
            catch(Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(1); }
        };
        app.Run();
    }
    static string Option(string[] args,string name,string fallback)
    {int i=Array.IndexOf(args,name);return i>=0 && i+1<args.Length?args[i+1]:fallback;}
    static async Task Run(string[] args)
    {
        string mode=Option(args,"--mode","A"),material=Option(args,"--backdrop","mica"),theme=Option(args,"--theme","dark");
        string output=Path.GetFullPath(Option(args,"--output",$"artifacts/render-lab/{mode}-{material}-{theme}"));Directory.CreateDirectory(output);
        FileLog.TestDirectoryOverride=Path.Combine(output,"diagnostics");
        bool interactive=args.Contains("--interactive");
        var window=new ProbeWindow(mode,material,theme,!args.Contains("--no-shadow"),args.Contains("--disable-backdrop"));
        new WindowInteropHelper(window).EnsureHandle();
        using var focus=new ForegroundTracker(window.Hwnd);
        nint foreground=ProbeNative.GetForegroundWindow();window.Show();await Task.Delay(400);
        if(interactive)
        {await window.ClosedTask;return;}
        using var process=Process.GetCurrentProcess();
        // Warm WPF text/layout/animation before the timed sample.
        for(int i=0;i<3;i++){window.Expand(i%2==0);await Task.Delay(350);}
        var intervals=new List<double>();double last=0;var clock=Stopwatch.StartNew();
        EventHandler sample=(_,_)=>{double t=clock.Elapsed.TotalMilliseconds;if(last>0)intervals.Add(t-last);last=t;};
        CompositionTarget.Rendering+=sample;
        TimeSpan cpu=process.TotalProcessorTime;clock.Restart();
        for(int i=0;i<16;i++){window.Expand(i%2==0);await Task.Delay(i%4==0?110:320);}
        await Task.Delay(360);double activeWall=clock.Elapsed.TotalMilliseconds;
        double activeCpu=(process.TotalProcessorTime-cpu).TotalMilliseconds;
        CompositionTarget.Rendering-=sample;
        window.Expand(false);await Task.Delay(400);
        var threadStart=ThreadTimes(process);
        var idleStart=process.TotalProcessorTime;long idleBounds=window.Controller.NativeBoundsUpdates;
        int idleMs=int.TryParse(Option(args,"--idle-ms","2000"),out int requestedIdle)?Math.Clamp(requestedIdle,1000,10000):2000;
        long idleGeneration=window.Controller.Generation;await Task.Delay(idleMs);
        double idleCpu=(process.TotalProcessorTime-idleStart).TotalMilliseconds;
        var idleThreads=ThreadTimes(process).Select(x=>new{Id=x.Key,CpuMs=x.Value.Time-threadStart.GetValueOrDefault(x.Key).Time,Name=x.Value.Name}).OrderByDescending(x=>x.CpuMs).Take(8).ToArray();
        long idleDelta=window.Controller.NativeBoundsUpdates-idleBounds;
        bool idleGenerationUnchanged=window.Controller.Generation==idleGeneration;
        window.Capture(Path.Combine(output,"compact.png"));
        window.Expand(true);await Task.Delay(400);window.Capture(Path.Combine(output,"expanded.png"));
        window.SetPassThrough(true);
        long passStyle=ProbeNative.GetWindowLongPtrW(window.Hwnd,-20).ToInt64();
        bool hitTestTransparent=ProbeNative.SendMessageW(window.Hwnd,0x84,0,0)==-1;
        window.SetPassThrough(false);
        var dpi=VisualTreeHelper.GetDpi(window);intervals.Sort();process.Refresh();
        var result=new
        {
            Mode=mode,Material=material,Theme=theme,SoftShadow=mode=="A" && !args.Contains("--no-shadow"),OS=Environment.OSVersion.VersionString,Pid=Environment.ProcessId,
            AllowsTransparency=window.AllowsTransparency,Layered=(ProbeNative.GetWindowLongPtrW(window.Hwnd,-20).ToInt64()&0x80000)!=0,
            DpiX=dpi.DpiScaleX,DpiY=dpi.DpiScaleY,RenderTier=RenderCapability.Tier>>16,
            Dwm=window.DwmResults,BackdropReadback=window.BackdropReadback,BackdropFallback=window.BackdropFallback,
            ActiveWallMs=activeWall,ActiveCpuMs=activeCpu,ActiveCpuOneCorePercent=100*activeCpu/activeWall,
            LogicalProcessors=Environment.ProcessorCount,ActiveCpuMachinePercent=100*activeCpu/activeWall/Environment.ProcessorCount,
            IdleWallMs=idleMs,IdleCpuMs=idleCpu,IdleNativeBoundsDelta=idleDelta,IdleThreads=idleThreads,
            IdleGenerationUnchanged=idleGenerationUnchanged,
            TargetBounds=window.Controller.Target?.Bounds.ToString(),ContentDesired=window.ContentDesired,
            FrameCallbackCount=intervals.Count,FrameIntervalP50Ms=Percentile(intervals,.5),FrameIntervalP95Ms=Percentile(intervals,.95),
            FrameIntervalsAre="WPF Rendering callback intervals; not presented GPU frames or game FPS",
            WorkingSetBytes=process.WorkingSet64,PrivateBytes=process.PrivateMemorySize64,
            NoActivate=(ProbeNative.GetWindowLongPtrW(window.Hwnd,-20).ToInt64()&0x08000000)!=0,
            PassThroughStyleVerified=(passStyle&0x20)!=0,
            PassThroughHitTestVerified=hitTestTransparent,PassThroughNote="Own HWND hit-test/style checks only; cross-process/game mouse routing requires interactive validation.",
            Focus=focus.Snapshot(),
            ForegroundUnchanged=foreground==ProbeNative.GetForegroundWindow(),OverlayBecameForeground=window.Hwnd==ProbeNative.GetForegroundWindow(),
            Gpu="Not sampled by this executable; DWM GPU cost is shared and needs external tracing",
            Capture="Desktop-composited crop via CopyFromScreen; may include occlusion. RenderTargetBitmap is not used for DWM evidence."
        };
        string json=JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(Path.Combine(output,"results.json"),json);Console.WriteLine(json);window.Close();
    }
    static double? Percentile(List<double> sorted,double p)=>sorted.Count==0?null:sorted[(int)Math.Min(sorted.Count-1,Math.Floor((sorted.Count-1)*p))];
    static Dictionary<int,(double Time,string Name)> ThreadTimes(Process process)
    {
        process.Refresh();var result=new Dictionary<int,(double,string)>();
        foreach(ProcessThread thread in process.Threads)
        {
            try
            {
                string name="";nint handle=ProbeNative.OpenThread(0x0800,false,(uint)thread.Id);
                if(handle!=0){try{if(ProbeNative.GetThreadDescription(handle,out nint description)==0){name=Marshal.PtrToStringUni(description)??"";ProbeNative.LocalFree(description);}}finally{ProbeNative.CloseHandle(handle);}}
                result[thread.Id]=(thread.TotalProcessorTime.TotalMilliseconds,name);
            }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        return result;
    }
}

internal sealed class ProbeWindow:Window
{
    internal static readonly DependencyProperty RadiusProperty=DependencyProperty.Register("Radius",typeof(double),typeof(ProbeWindow),new PropertyMetadata(22d,(d,e)=>((ProbeWindow)d).Shape((double)e.NewValue)));
    readonly Border surface;
    readonly Grid root=new();
    readonly TextBlock body;
    readonly bool layered;
    bool dark;
    readonly bool followSystem;
    readonly bool disableBackdrop;
    string material;
    readonly TaskCompletionSource closed=new();
    readonly SolidColorBrush background,stroke;
    internal Task ClosedTask=>closed.Task;
    internal HudMorphCoordinator Controller{get;}
    internal nint Hwnd=>new WindowInteropHelper(this).Handle;
    internal Dictionary<string,int> DwmResults{get;}=[];
    internal int? BackdropReadback{get;private set;}
    internal string? BackdropFallback{get;private set;}
    internal ProbeWindow(string mode,string material,string theme,bool shadow,bool disableBackdrop)
    {
        layered=mode=="A";this.material=material;followSystem=theme=="system";
        this.disableBackdrop=disableBackdrop;
        dark=followSystem?SystemDark():theme!="light";
        Title=$"HoverHub RenderLab {mode} / {material} / {theme}";
        Width=420;Height=82;Left=120;Top=140;Topmost=true;ShowActivated=false;ShowInTaskbar=false;Focusable=false;
        AllowsTransparency=layered;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        Background=Brushes.Transparent;UseLayoutRounding=true;SnapsToDevicePixels=true;
        FontFamily=new FontFamily("Segoe UI Variable, Microsoft YaHei UI");FontSize=12;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this,TextRenderingMode.Auto);
        Foreground=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?"#EFF0F2":"#202226"));
        background=new SolidColorBrush(layered?(Color)ColorConverter.ConvertFromString(dark?"#2C2E32":"#EFF0F2"):Colors.Transparent);
        stroke=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?"#45484F":"#D7DADF"));
        surface=new Border{Margin=new Thickness(8),Background=background,BorderBrush=stroke,BorderThickness=new Thickness(.6),CornerRadius=new CornerRadius(22)};
        if(layered && shadow)surface.Effect=new DropShadowEffect{Color=Colors.Black,BlurRadius=7,ShadowDepth=1,Opacity=.18,RenderingBias=RenderingBias.Performance};
        // Shadow has a gutter and is outside the clipped content. No shadow in production until measured.
        var content=new StackPanel{Margin=new Thickness(14,10,14,10)};
        var row=new DockPanel();
        var close=new Button{Content="×",Width=28,Height=28,Padding=new Thickness(0),ToolTip="关闭独立原型"};close.Click+=(_,_)=>Close();DockPanel.SetDock(close,Dock.Right);row.Children.Add(close);
        var home=new Button{Content=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 3,6 L 8,11 L 13,6"),Stroke=Foreground,StrokeThickness=1.4,Width=16,Height=16},Width=28,Height=28,Padding=new Thickness(0),Focusable=false,ToolTip="仅原型：展开／收回"};home.Click+=(_,_)=>Expand(!expanded);DockPanel.SetDock(home,Dock.Right);row.Children.Add(home);
        var themeButton=new Button{Content="◐",Width=28,Height=28,Padding=new Thickness(0),ToolTip="仅原型：切换本窗口明暗，不改系统设置"};themeButton.Click+=(_,_)=>{dark=!dark;ApplyTheme();};DockPanel.SetDock(themeButton,Dock.Right);row.Children.Add(themeButton);
        if(!layered){var materialButton=new Button{Content="◇",Width=28,Height=28,Padding=new Thickness(0),ToolTip="仅原型：Mica / Acrylic"};materialButton.Click+=(_,_)=>{this.material=this.material=="mica"?"acrylic":"mica";ApplyTheme();};DockPanel.SetDock(materialButton,Dock.Right);row.Children.Add(materialButton);}
        row.Children.Add(new TextBlock{Text="HoverHub · 内容驱动胶囊",FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        body=new TextBlock{Text="音乐、通知与游戏状态共享布局。",FontSize=12,Margin=new Thickness(0,6,0,0),TextWrapping=TextWrapping.Wrap};
        content.Children.Add(row);content.Children.Add(body);surface.Child=content;
        root.Children.Add(surface);Content=root;
        if(!layered)
            WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(0),GlassFrameThickness=new Thickness(-1),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
        Controller=new HudMorphCoordinator(this,background,stroke,RadiusProperty);
        SourceInitialized+=(_,_)=>
        {
            ProbeNative.SetWindowLongPtrW(Hwnd,-20,(nint)(ProbeNative.GetWindowLongPtrW(Hwnd,-20).ToInt64()|0x08000080));
            HwndSource.FromHwnd(Hwnd).AddHook(Hook);
            if(!layered)
            {
                HwndSource.FromHwnd(Hwnd).CompositionTarget.BackgroundColor=Colors.Transparent;
                int corner=2;
                var margins=new ProbeNative.Margins(-1);
                DwmResults["ExtendFrame"]=ProbeNative.DwmExtendFrameIntoClientArea(Hwnd,ref margins);
                DwmResults["Corner"]=ProbeNative.DwmSetWindowAttribute(Hwnd,33,ref corner,4);
            }
            ApplyTheme();
        };
        SizeChanged+=(_,_)=>Shape((double)GetValue(RadiusProperty));
        Closed+=(_,_)=>closed.TrySetResult();
    }
    bool expanded;
    internal string ContentDesired{get;private set;}="";
    internal void Expand(bool value)
    {
        expanded=value;
        body.Text=value?"超过一百字的通知用于验证自然换行、可用空间和动画中的裁剪。音乐、普通通知与游戏数据必须保持各自的数据模型；长内容不能撑出屏幕，也不应让文字跟随容器拉伸。新的目标在过渡途中到达时，需要从当前状态继续变化，并且始终保持前台应用的焦点。":"音乐、通知与游戏状态共享布局。";
        body.InvalidateMeasure();((FrameworkElement)surface.Child).InvalidateMeasure();surface.InvalidateMeasure();
        surface.Measure(new Size(420,double.PositiveInfinity));ContentDesired=surface.DesiredSize.ToString();
        Controller.Redirect(new(new Rect(Left,Top,420,Math.Ceiling(surface.DesiredSize.Height)),value?18:22,background.Color,stroke.Color,1),true,260,expanding:value);
    }
    void Shape(double radius)
    {
        surface.CornerRadius=new CornerRadius(radius);
        // A clips content only. B leaves the HWND silhouette to DWM; it is intentionally not a pill.
        if(layered && surface.Child is UIElement child)
            child.Clip=new RectangleGeometry(new Rect(0,0,Math.Max(0,surface.ActualWidth-1),Math.Max(0,surface.ActualHeight-1)),Math.Max(0,radius-1),Math.Max(0,radius-1));
    }
    nint Hook(nint h,int message,nint w,nint l,ref bool handled)
    {
        if(message is 0x31A or 0x1A)Dispatcher.BeginInvoke(()=>{if(followSystem)dark=SystemDark();ApplyTheme();});
        if(message==0x21){handled=true;return 3;}if(message==0x84 && passThrough){handled=true;return -1;}return 0;
    }
    static bool SystemDark()
    {
        using var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light==0;
    }
    void ApplyTheme()
    {
        ((SolidColorBrush)Foreground).Color=(Color)ColorConverter.ConvertFromString(dark?"#EFF0F2":"#202226");
        stroke.Color=(Color)ColorConverter.ConvertFromString(dark?"#45484F":"#D7DADF");
        if(layered){background.Color=(Color)ColorConverter.ConvertFromString(dark?"#2C2E32":"#EFF0F2");return;}
        int darkValue=dark?1:0,backdrop=disableBackdrop?1:material=="acrylic"?3:2;
        DwmResults["DarkMode"]=ProbeNative.DwmSetWindowAttribute(Hwnd,20,ref darkValue,4);
        int compositionResult=ProbeNative.DwmIsCompositionEnabled(out bool composition);
        DwmResults["Composition"]=compositionResult;
        DwmResults["Backdrop"]=ProbeNative.DwmSetWindowAttribute(Hwnd,38,ref backdrop,4);
        BackdropFallback=disableBackdrop?"Explicit disabled-backdrop test":compositionResult!=0 || !composition?"DWM unavailable":DwmResults["Backdrop"]<0?"Backdrop unsupported":"";
        background.Color=BackdropFallback.Length>0?(Color)ColorConverter.ConvertFromString(dark?"#2C2E32":"#EFF0F2"):Colors.Transparent;
        if(ProbeNative.DwmGetWindowAttribute(Hwnd,38,out int value,4)==0)BackdropReadback=value;
    }
    bool passThrough;
    internal void SetPassThrough(bool value)
    {passThrough=value;long style=ProbeNative.GetWindowLongPtrW(Hwnd,-20).ToInt64();ProbeNative.SetWindowLongPtrW(Hwnd,-20,(nint)(value?style|0x20:style&~0x20L));}
    internal void Capture(string path)
    {
        var dpi=VisualTreeHelper.GetDpi(this);int x=(int)Math.Round(Left*dpi.DpiScaleX),y=(int)Math.Round(Top*dpi.DpiScaleY),w=(int)Math.Round(ActualWidth*dpi.DpiScaleX),h=(int)Math.Round(ActualHeight*dpi.DpiScaleY);
        using var bitmap=new System.Drawing.Bitmap(w,h);using(var graphics=System.Drawing.Graphics.FromImage(bitmap))graphics.CopyFromScreen(x,y,0,0,new System.Drawing.Size(w,h));
        bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
    }
}
internal static class ProbeNative
{
    [StructLayout(LayoutKind.Sequential)] internal struct Margins(int all){internal int Left=all,Right=all,Top=all,Bottom=all;}
    [DllImport("dwmapi.dll")] internal static extern int DwmExtendFrameIntoClientArea(nint h,ref Margins margins);
    [DllImport("dwmapi.dll")] internal static extern int DwmIsCompositionEnabled([MarshalAs(UnmanagedType.Bool)] out bool enabled);
    [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(nint h,int attribute,ref int value,int size);
    [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(nint h,int attribute,out int value,int size);
    [DllImport("user32.dll")] internal static extern nint GetWindowLongPtrW(nint h,int index);
    [DllImport("user32.dll")] internal static extern nint SetWindowLongPtrW(nint h,int index,nint value);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern nint SendMessageW(nint h,int message,nint w,nint l);
    [DllImport("kernel32.dll")] internal static extern nint OpenThread(uint access,bool inherit,uint id);
    [DllImport("kernel32.dll")] internal static extern int GetThreadDescription(nint thread,out nint description);
    [DllImport("kernel32.dll")] internal static extern nint LocalFree(nint value);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(nint value);
}
