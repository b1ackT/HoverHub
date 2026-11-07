using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class VisualGhostSettings
{
    public bool Enabled { get; set; }
    public bool Calibrated { get; set; }
    public NormalizedArea Region { get; set; }=new(.78,.62,.21,.37);
    public VisualMapOptions Options { get; set; }=new();
    public List<NormalizedArea> Excluded { get; set; }=[];
    public string MaskMapKey { get; set; }="";
}
internal sealed record VisualGhostPresentation(BitmapSource? Image,VisualMapContact[] Contacts,bool Live,string State,DateTimeOffset Time,double GhostSeconds);

public partial class MainWindow
{
    private VisualGhostSettings visualGhostSettings=new();
    private readonly VisualMapTracker visualMapTracker=new();
    private readonly DispatcherTimer visualCaptureTimer=new() { Interval=TimeSpan.FromMilliseconds(250) };
    private TextBlock? visualCaptureStatus;
    private Button? visualCaptureEnable;
    private GameMapRegionPicker? visualMapPicker;
    private Window? visualMaskEditor;
    private bool visualCaptureBusy,visualPaused=true;
    private long visualCaptureEpoch;
    private string visualMapKey="";
    private BitmapSource? visualPreviewImage;
    private byte[]? visualScene;
    private DateTimeOffset visualFrameTime;
    private string VisualSettingsPath=>Path.Combine(FileLog.DirectoryPath,"visual-ghost.json");
    private void InitializeVisualGhost()
    {
        try { if(File.Exists(VisualSettingsPath) && new FileInfo(VisualSettingsPath).Length<32768) visualGhostSettings=JsonSerializer.Deserialize<VisualGhostSettings>(File.ReadAllText(VisualSettingsPath))??new(); }
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException) { }
        // Screenshot recognition is an explicit per-session opt-in, even if a previous session enabled it.
        visualGhostSettings.Enabled=false;
        if(visualGhostSettings.Region?.Valid!=true) { visualGhostSettings.Region=new(.78,.62,.21,.37);visualGhostSettings.Calibrated=false;visualGhostSettings.Enabled=false; }
        var opts=visualGhostSettings.Options;
        if(opts==null || opts.MinimumRed is <50 or >255 || !double.IsFinite(opts.RedRatio) || opts.RedRatio is <1.1 or >4 || opts.MinimumPixels is <1 or >100 || opts.MaximumDiameter is <3 or >100) visualGhostSettings.Options=new();
        visualGhostSettings.Excluded=(visualGhostSettings.Excluded??[]).Take(32).ToList();
        var panel=new StackPanel { Margin=new Thickness(0,8,0,0) };
        panel.Children.Add(new TextBlock { Text="附加方案：仅在游戏前台读取你框选的右下角小地图，不上传或保存截图。与8111并列显示；像素红色只作为疑似标记，静态红色图标需手动排除。",TextWrapping=TextWrapping.Wrap,FontSize=11 });
        var buttons=new WrapPanel();panel.Children.Add(buttons);
        Button Add(string label,Action action)
        { var b=new Button { Content=label,Margin=new Thickness(0,6,4,4) };b.Click+=(_,_)=>action();buttons.Children.Add(b);return b; }
        visualCaptureEnable=Add("启用截图方案",()=>
        {
            if(visualGhostSettings.Enabled) { visualGhostSettings.Enabled=false;StopVisualCapture();SaveVisualSettings();UpdateVisualControls();ApplyRadarVisuals();if(warThunderEnabled) RenderWarThunder();else if(!radarPlaying)radarWindow?.Hide(); }
            else if(!visualGhostSettings.Calibrated) PickVisualMapRegion();
            else EnableVisualCapture();
        });
        Add("框选右下角小地图",PickVisualMapRegion);
        Add("预览／排除静态标记",OpenVisualMaskEditor);
        panel.Children.Add(new TextBlock { Text="标记最大直径（采集图像像素）",FontSize=10,Margin=new Thickness(0,5,0,0) });
        var diameter=new Slider { Minimum=6,Maximum=40,Value=visualGhostSettings.Options.MaximumDiameter,IsSnapToTickEnabled=true,TickFrequency=1 };
        diameter.ValueChanged+=(_,_)=> { visualGhostSettings.Options=visualGhostSettings.Options with { MaximumDiameter=(int)diameter.Value };SaveVisualSettings(); };panel.Children.Add(diameter);
        panel.Children.Add(new TextBlock { Text="红色亮度阈值（识别不足可降低）",FontSize=10 });
        var threshold=new Slider { Minimum=80,Maximum=240,Value=visualGhostSettings.Options.MinimumRed,IsSnapToTickEnabled=true,TickFrequency=5 };
        threshold.ValueChanged+=(_,_)=> { visualGhostSettings.Options=visualGhostSettings.Options with { MinimumRed=(int)threshold.Value };SaveVisualSettings(); };panel.Children.Add(threshold);
        visualCaptureStatus=new TextBlock { TextWrapping=TextWrapping.Wrap,FontSize=10 };panel.Children.Add(visualCaptureStatus);
        WarThunderPanel.Children.Add(new Expander { Header="实验功能 · 截图小地图识别（默认关闭）",IsExpanded=false,Content=panel,Margin=new Thickness(0,16,0,14) });
        visualCaptureTimer.Tick+=async (_,_)=>await TickVisualCapture();
        IsVisibleChanged+=(_,_)=> { if(!IsVisible) { PauseVisualCapture("助手已隐藏，截图已暂停");radarWindow?.Hide(); } };
        if(visualGhostSettings.Enabled && visualGhostSettings.Calibrated && FileLog.TestDirectoryOverride==null) visualCaptureTimer.Start();
        UpdateVisualControls();
    }
    private void SaveVisualSettings()
    {
        try { Directory.CreateDirectory(FileLog.DirectoryPath);File.WriteAllText(VisualSettingsPath,JsonSerializer.Serialize(visualGhostSettings)); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { if(visualCaptureStatus!=null) visualCaptureStatus.Text="截图设置保存失败。"; }
    }
    private void UpdateVisualControls()
    {
        if(visualCaptureEnable!=null) visualCaptureEnable.Content=visualGhostSettings.Enabled ? "停用截图方案" : "启用截图方案";
        if(visualCaptureStatus!=null) visualCaptureStatus.Text=visualGhostSettings.Enabled ? "4Hz 本地采集 · 只读框选像素；右侧为视觉坐标，不与8111坐标强行合并。" : "默认关闭；先框选小地图。不会打开麦克风、模型或读取游戏内存。";
    }
    private void EnableVisualCapture()
    {
        visualGhostSettings.Enabled=true;visualPaused=true;visualMapTracker.Clear();SaveVisualSettings();EnsureRadarWindow();ApplyRadarVisuals();UpdateVisualControls();
        if(IsVisible && radarWindow!=null && !radarWindow.IsVisible)radarWindow.Show();
        if(FileLog.TestDirectoryOverride==null) visualCaptureTimer.Start();
    }
    private void StopVisualCapture()
    { visualCaptureEpoch++;visualCaptureTimer.Stop();visualMapTracker.Clear();visualPreviewImage=null;visualScene=null;visualPaused=true;if(radarWindow!=null) { radarWindow.Surface.Visual=null;radarWindow.Surface.ShowVisual=false;radarWindow.Surface.InvalidateVisual(); } }
    private void PauseVisualCapture(string reason)
    {
        visualPaused=true;
        if(visualCaptureStatus!=null) visualCaptureStatus.Text=reason;
        if(radarWindow!=null && visualGhostSettings.Enabled)
        { radarWindow.Surface.Visual=new(visualPreviewImage,visualMapTracker.Contacts.ToArray(),false,reason,visualFrameTime,preferences.RadarGhostSeconds);radarWindow.Surface.InvalidateVisual(); }
    }
    private void PickVisualMapRegion()
    {
        if(visualMapPicker!=null) return;
        if(!GameMapCapture.TryGame(out _,out var game)) { if(visualCaptureStatus!=null) visualCaptureStatus.Text="请先启动并显示War Thunder游戏窗口。";return; }
        visualCaptureEpoch++;
        var picker=new GameMapRegionPicker(game,area=>
        {
            visualGhostSettings.Region=area;visualGhostSettings.Calibrated=true;visualGhostSettings.Excluded.Clear();visualGhostSettings.MaskMapKey=warThunderSnapshot?.MapKey??"";
            visualScene=null;visualMapTracker.Clear();EnableVisualCapture();
        });
        visualMapPicker=picker;picker.Closed+=(_,_)=>visualMapPicker=null;picker.Show();
    }
    private bool VisualRegionCovered(Native.Rect roi)
    {
        foreach(Window window in Application.Current.Windows)
        {
            if(!window.IsVisible || ReferenceEquals(window,visualMapPicker)) continue;
            nint hwnd=new WindowInteropHelper(window).Handle;
            if(hwnd==0 || !Native.GetWindowRect(hwnd,out var r)) continue;
            if(r.Left<roi.Right && r.Right>roi.Left && r.Top<roi.Bottom && r.Bottom>roi.Top) return true;
        }
        return false;
    }
    private async Task TickVisualCapture()
    {
        if(visualCaptureBusy || closing || !visualGhostSettings.Enabled || !visualGhostSettings.Calibrated || FileLog.TestDirectoryOverride!=null) return;
        if(!IsVisible || preferences.Module!="warthunder" || visualMapPicker!=null) { PauseVisualCapture("截图已暂停");return; }
        if(!GameMapCapture.TryGame(out var game,out var bounds) || !GameMapCapture.Foreground(game)) { PauseVisualCapture("游戏不在前台／不可见，截图已暂停");return; }
        EnsureRadarWindow();if(!radarWindow!.IsVisible)radarWindow.Show();
        var roi=GameMapCapture.Region(bounds,visualGhostSettings.Region);
        if(VisualRegionCovered(roi)) { PauseVisualCapture("请把覆盖采集框的助手窗口移开，避免识别自己的叠层");return; }
        visualCaptureBusy=true;long epoch=visualCaptureEpoch;
        string key=warThunderEnabled ? warThunderSnapshot?.MapKey??"" : "";
        try
        {
            var frame=await Task.Run(()=>
            {
                // Foreground is rechecked on the capture worker, immediately before the ROI read.
                if(!GameMapCapture.Foreground(game)) return null;
                return GameMapCapture.Capture(roi);
            });
            if(frame==null || epoch!=visualCaptureEpoch || closing || !visualGhostSettings.Enabled || !IsVisible || !GameMapCapture.Foreground(game)) return;
            var options=visualGhostSettings.Options;var masks=visualGhostSettings.Excluded.ToArray();
            var detections=await Task.Run(()=>VisualMapDetector.Detect(frame.Pixels,frame.Width,frame.Height,frame.Width*4,options,masks));
            if(epoch!=visualCaptureEpoch || closing || !visualGhostSettings.Enabled) return;
            byte[] scene=Thumbnail(frame.Pixels,frame.Width,frame.Height);
            bool changed=visualScene!=null && visualScene.Zip(scene,(a,b)=>Math.Abs(a-b)).Average()>32;
            if(key.Length>0 && visualGhostSettings.MaskMapKey.Length>0 && key!=visualGhostSettings.MaskMapKey)
            { visualGhostSettings.Excluded.Clear();visualGhostSettings.MaskMapKey=key;SaveVisualSettings();changed=true; }
            if(key.Length>0) visualMapKey=key;
            if(visualPaused || changed) visualMapTracker.Clear();
            if(changed && visualGhostSettings.Excluded.Count>0) { visualGhostSettings.Excluded.Clear();SaveVisualSettings(); }
            visualScene=scene;visualPaused=false;visualFrameTime=DateTimeOffset.UtcNow;visualPreviewImage=frame.Image;
            if(scene.Max()<12) { PauseVisualCapture("采集到黑屏，无法识别；请尝试窗口化／无边框模式");return; }
            if(detections.Length>=64) { PauseVisualCapture("红色候选过多，请缩小采集框或排除静态图标");return; }
            visualMapTracker.Observe(detections,visualFrameTime,preferences.RadarGhostSeconds);
            EnsureRadarWindow();radarWindow!.Surface.ShowVisual=true;radarWindow.Surface.Visual=new(frame.Image,visualMapTracker.Contacts.ToArray(),true,$"红色候选 {detections.Length} · 非敌方身份确认",visualFrameTime,preferences.RadarGhostSeconds);
            if(!radarWindow.IsVisible) radarWindow.Show();radarWindow.Surface.InvalidateVisual();
            if(visualCaptureStatus!=null) visualCaptureStatus.Text=$"本地截图4Hz · {frame.Width}×{frame.Height} · 红色候选 {detections.Length} · 排除区域 {masks.Length}";
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException)
        { PauseVisualCapture("当前画面无法采集；未推算任何敌方位置。"); }
        finally { visualCaptureBusy=false; }
    }
    private static byte[] Thumbnail(byte[] pixels,int width,int height)
    {
        byte[] output=new byte[256];
        for(int y=0;y<16;y++) for(int x=0;x<16;x++) { int i=((y*height/16)*width+x*width/16)*4;output[y*16+x]=(byte)((pixels[i]+pixels[i+1]+pixels[i+2])/3); }
        return output;
    }
    private void OpenVisualMaskEditor()
    {
        if(visualMaskEditor!=null) return;
        if(visualPreviewImage==null) { if(visualCaptureStatus!=null) visualCaptureStatus.Text="请先完成框选并让游戏在前台采集一帧。";return; }
        var window=new Window { Title="截图方案 · 排除静态红色图标",Width=440,Height=520,ShowActivated=true,WindowStartupLocation=WindowStartupLocation.CenterScreen };
        var panel=new StackPanel { Margin=new Thickness(12) };window.Content=panel;
        panel.Children.Add(new TextBlock { Text="点击底图添加排除区；右键移除最近的排除区。可排除据点、基地或文字，避免当作单位。排除区只适用于当前地图／缩放，请在画面变化后重新核对。",TextWrapping=TextWrapping.Wrap });
        var canvas=new Canvas { Width=400,Height=400,Background=Brushes.Black,Margin=new Thickness(0,8,0,4) };panel.Children.Add(canvas);
        var image=new Image { Source=visualPreviewImage,Width=400,Height=400,Stretch=Stretch.Fill };canvas.Children.Add(image);
        void Draw()
        {
            while(canvas.Children.Count>1)canvas.Children.RemoveAt(1);
            foreach(var area in visualGhostSettings.Excluded)
            {
                var rectangle=new System.Windows.Shapes.Rectangle { Width=area.Width*400,Height=area.Height*400,Stroke=Brushes.Yellow,StrokeThickness=2,IsHitTestVisible=false };
                Canvas.SetLeft(rectangle,area.X*400);Canvas.SetTop(rectangle,area.Y*400);canvas.Children.Add(rectangle);
            }
        }
        canvas.MouseLeftButtonDown+=(_,e)=> { var p=e.GetPosition(canvas);if(visualGhostSettings.Excluded.Count>=32)return;visualGhostSettings.Excluded.Add(new(Math.Clamp(p.X/400-.025,0,.95),Math.Clamp(p.Y/400-.025,0,.95),.05,.05));visualGhostSettings.MaskMapKey=visualMapKey;visualMapTracker.Clear();SaveVisualSettings();Draw(); };
        canvas.MouseRightButtonDown+=(_,e)=> { var p=e.GetPosition(canvas);var closest=visualGhostSettings.Excluded.MinBy(a=>Math.Pow(a.X+a.Width/2-p.X/400,2)+Math.Pow(a.Y+a.Height/2-p.Y/400,2));if(closest!=null)visualGhostSettings.Excluded.Remove(closest);SaveVisualSettings();Draw(); };
        Draw();visualMaskEditor=window;nint tracked=0;
        window.SourceInitialized+=(_,_)=> { tracked=new WindowInteropHelper(window).Handle;foreground?.Track(tracked);foreground?.AllowActivation(tracked,true); };
        window.Closed+=(_,_)=> { foreground?.Untrack(tracked);visualMaskEditor=null; };window.Show();
    }
    private void CleanupVisualGhost() { StopVisualCapture();visualMapPicker?.Close();visualMaskEditor?.Close(); }
    private void RegisterVisualGhostCommands()
    {
        router.Register("radar.visual.stop","停止截图与框选，释放鼠标",(r,ct)=>OnUi(r,()=>
        {
            visualMapPicker?.Close();visualMaskEditor?.Close();visualGhostSettings.Enabled=false;
            StopVisualCapture();SaveVisualSettings();UpdateVisualControls();ApplyRadarVisuals();
            if(warThunderEnabled)RenderWarThunder();else if(!radarPlaying)radarWindow?.Hide();
            return CommandResult.Ok(r,"截图与框选已停止。");
        },ct));
        router.Register("radar.visual.status","本地截图方案状态（不含截图）",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"截图方案状态",new { enabled=visualGhostSettings.Enabled,calibrated=visualGhostSettings.Calibrated,region=visualGhostSettings.Region,paused=visualPaused,candidates=visualMapTracker.Contacts.Count(x=>x.Lost==null),ghosts=visualMapTracker.Contacts.Count(x=>x.Lost!=null),excluded=visualGhostSettings.Excluded.Count }),ct));
    }
}
