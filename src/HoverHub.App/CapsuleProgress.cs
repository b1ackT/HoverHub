using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private sealed record ProgressChoice(string Id,string Label);
    private static readonly ProgressChoice[] ProgressSources=[new("auto","自动：通知倒计时优先，否则音乐"),new("music","音乐播放进度"),new("notice","通知剩余时间"),new("cpu","整机 CPU 占用"),new("memory","系统内存占用"),new("gpu","GPU 占用（最忙引擎）"),new("appCpu","所选应用 CPU"),new("appMemory","所选应用内存／系统总内存")];
    private readonly DispatcherTimer capsuleProgressTimer=new() { Interval=TimeSpan.FromMilliseconds(250) };
    private readonly GpuPerformance capsuleGpu=new();
    private double? capsuleGpuPercent,capsuleProgressValue;
    private bool capsuleGpuBusy;
    private DateTimeOffset nextCapsuleGpuSample,nextCapsuleTimelineRead;
    private HoverHub.Core.MediaTimeline? capsuleProgressTimeline;
    private string capsuleTimelineId="",capsuleProgressLabel="";
    private TextBlock? capsuleProgressStatus;
    private void InitializeCapsuleProgress()
    {
        if(!ProgressSources.Any(x=>x.Id==preferences.CapsuleProgressSource)) preferences.CapsuleProgressSource="auto";
        if(preferences.CapsuleProgressStyle is not ("line" or "fill" or "both")) preferences.CapsuleProgressStyle="line";
        if(!new PulseStyle(Color:preferences.CapsuleProgressColor).IsValid) preferences.CapsuleProgressColor="#89B4FA";
        if(!new PulseStyle(Color:preferences.CapsuleProgressFillColor).IsValid) preferences.CapsuleProgressFillColor="#71D7BE";
        if(preferences.CapsuleProgressStyle=="both" && preferences.CapsuleProgressColor.Equals(preferences.CapsuleProgressFillColor,StringComparison.OrdinalIgnoreCase))
            preferences.CapsuleProgressFillColor=preferences.CapsuleProgressColor.Equals("#71D7BE",StringComparison.OrdinalIgnoreCase) ? "#89B4FA" : "#71D7BE";
        if(!double.IsFinite(preferences.CapsuleProgressFillOpacity)) preferences.CapsuleProgressFillOpacity=.28;
        preferences.CapsuleProgressFillOpacity=Math.Clamp(preferences.CapsuleProgressFillOpacity,.1,.45);
        if(!double.IsFinite(preferences.CapsuleProgressThickness)) preferences.CapsuleProgressThickness=3;
        preferences.CapsuleProgressThickness=Math.Clamp(preferences.CapsuleProgressThickness,2,8);
        if(!double.IsFinite(preferences.CapsuleNoticeScrollSpeed)) preferences.CapsuleNoticeScrollSpeed=38;
        preferences.CapsuleNoticeScrollSpeed=Math.Clamp(preferences.CapsuleNoticeScrollSpeed,20,100);
        var body=new StackPanel { Margin=new Thickness(0,8,0,8) };
        var enabled=new CheckBox { Content="显示胶囊进度条",IsChecked=preferences.CapsuleProgressEnabled }; body.Children.Add(enabled);
        var source=new ComboBox { ItemsSource=ProgressSources,DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=preferences.CapsuleProgressSource,Margin=new Thickness(0,6,0,6) }; body.Children.Add(source);
        var style=new ComboBox { ItemsSource=new[] { new ProgressChoice("line","底部横线"),new ProgressChoice("fill","整个胶囊背景覆盖"),new ProgressChoice("both","横线＋背景覆盖（独立颜色）") },DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=preferences.CapsuleProgressStyle }; body.Children.Add(style);
        body.Children.Add(new TextBlock { Text="横线颜色（#RRGGBB）",Margin=new Thickness(0,8,0,4) });
        var color=new TextBox { Text=preferences.CapsuleProgressColor }; body.Children.Add(color);
        body.Children.Add(new TextBlock { Text="背景覆盖颜色（#RRGGBB）",Margin=new Thickness(0,8,0,4) });
        var fillColor=new TextBox { Text=preferences.CapsuleProgressFillColor }; body.Children.Add(fillColor);
        var apply=new Button { Content="应用颜色",Margin=new Thickness(0,5,0,6) }; body.Children.Add(apply);
        body.Children.Add(new TextBlock { Text="进度条粗细（2–8）" });
        var thickness=new Slider { Minimum=2,Maximum=8,Value=preferences.CapsuleProgressThickness,TickFrequency=1,IsSnapToTickEnabled=true }; body.Children.Add(thickness);
        body.Children.Add(new TextBlock { Text="通知滚动速度（每秒20–100像素）" });
        var speed=new Slider { Minimum=20,Maximum=100,Value=preferences.CapsuleNoticeScrollSpeed,TickFrequency=2,IsSnapToTickEnabled=true }; body.Children.Add(speed);
        capsuleProgressStatus=new TextBlock { TextWrapping=TextWrapping.Wrap }; body.Children.Add(capsuleProgressStatus);
        body.Children.Add(new TextBlock { Text="通知长文字先完整滚动一遍，读完再倒计时；滚动期间满格。音乐从左向右增加，通知从满格逐渐减少。GPU按需采集；无可用数据时隐藏填充。减少动画时不移动文字，仍保留阅读时间及完整悬停文本。",FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0) });
        SettingsPanel.Children.Insert(0,new Expander { Header="胶囊进度条与通知滚动",Content=body,Margin=new Thickness(0,0,0,12) });
        void Save() { preferences.Save(); UpdateCapsuleProgress(); }
        enabled.Click+=(_,_)=> { preferences.CapsuleProgressEnabled=enabled.IsChecked==true; Save(); };
        source.SelectionChanged+=(_,_)=> { preferences.CapsuleProgressSource=(string)source.SelectedValue; Save(); };
        style.SelectionChanged+=(_,_)=>
        {
            preferences.CapsuleProgressStyle=(string)style.SelectedValue;
            if(preferences.CapsuleProgressStyle=="both" && preferences.CapsuleProgressColor.Equals(preferences.CapsuleProgressFillColor,StringComparison.OrdinalIgnoreCase))
            {
                preferences.CapsuleProgressFillColor=preferences.CapsuleProgressColor.Equals("#71D7BE",StringComparison.OrdinalIgnoreCase) ? "#89B4FA" : "#71D7BE";
                fillColor.Text=preferences.CapsuleProgressFillColor;
            }
            Save();
        };
        apply.Click+=(_,_)=>
        {
            string lineValue=color.Text.Trim(),fillValue=fillColor.Text.Trim();
            if(!new PulseStyle(Color:lineValue).IsValid || !new PulseStyle(Color:fillValue).IsValid) { capsuleProgressStatus.Text="颜色格式为 #RRGGBB。"; return; }
            if(preferences.CapsuleProgressStyle=="both" && lineValue.Equals(fillValue,StringComparison.OrdinalIgnoreCase)) { capsuleProgressStatus.Text="同时显示时，请为横线与背景选择不同颜色。"; return; }
            preferences.CapsuleProgressColor=lineValue; preferences.CapsuleProgressFillColor=fillValue; Save();
        };
        thickness.ValueChanged+=(_,_)=> { preferences.CapsuleProgressThickness=thickness.Value; Save(); };
        speed.ValueChanged+=(_,_)=> { preferences.CapsuleNoticeScrollSpeed=speed.Value; Save(); RefreshCapsuleNotice(); };
        capsuleProgressTimer.Tick+=(_,_)=>UpdateCapsuleProgress();
        router.Register("hud.progress.configure","配置胶囊进度条与通知滚动",(r,ct)=>OnUi(r,()=>
        {
            if(r.String("enabled") is string on && on is not ("on" or "off")) return CommandResult.Fail(r,"invalid_arguments","enabled 为 on/off。");
            if(r.String("source") is string mode && !ProgressSources.Any(x=>x.Id==mode)) return CommandResult.Fail(r,"invalid_arguments","source 为 auto/music/notice/cpu/memory/gpu/appCpu/appMemory。");
            if(r.String("style") is string kind && kind is not ("line" or "fill" or "both")) return CommandResult.Fail(r,"invalid_arguments","style 为 line/fill/both。");
            if(r.String("color") is string rgb && !new PulseStyle(Color:rgb).IsValid) return CommandResult.Fail(r,"invalid_arguments","color 为 #RRGGBB。");
            if(r.String("fillColor") is string fillRgb && !new PulseStyle(Color:fillRgb).IsValid) return CommandResult.Fail(r,"invalid_arguments","fillColor 为 #RRGGBB。");
            if((r.String("style") ?? preferences.CapsuleProgressStyle)=="both" && (r.String("color") ?? preferences.CapsuleProgressColor).Equals(r.String("fillColor") ?? preferences.CapsuleProgressFillColor,StringComparison.OrdinalIgnoreCase))
                return CommandResult.Fail(r,"invalid_arguments","横线与背景同时显示时应使用不同颜色。");
            if(r.String("thickness")!=null && (!TryNumber(r,"thickness",out double h) || h is <2 or >8)) return CommandResult.Fail(r,"invalid_arguments","thickness 为2–8。");
            if(r.String("speed")!=null && (!TryNumber(r,"speed",out double velocity) || velocity is <20 or >100)) return CommandResult.Fail(r,"invalid_arguments","speed 为20–100。");
            if(r.String("enabled") is string e) preferences.CapsuleProgressEnabled=e=="on";
            if(r.String("source") is string s) preferences.CapsuleProgressSource=s;
            if(r.String("style") is string k) preferences.CapsuleProgressStyle=k;
            if(r.String("color") is string c) preferences.CapsuleProgressColor=c;
            if(r.String("fillColor") is string fc) preferences.CapsuleProgressFillColor=fc;
            if(TryNumber(r,"thickness",out double thicknessValue)) preferences.CapsuleProgressThickness=thicknessValue;
            if(TryNumber(r,"speed",out double speedValue)) preferences.CapsuleNoticeScrollSpeed=speedValue;
            preferences.Save(); RefreshCapsuleNotice(); UpdateCapsuleProgress();
            return CommandResult.Ok(r,"胶囊进度设置已保存。");
        },ct));
        void Run() { if(IsVisible && preferences.DisplayMode=="capsule" && FileLog.TestDirectoryOverride==null) capsuleProgressTimer.Start(); else capsuleProgressTimer.Stop(); UpdateCapsuleProgress(); }
        IsVisibleChanged+=(_,_)=>Run(); SizeChanged+=(_,_)=>Run(); Run();
    }
    private void UpdateCapsuleProgress()
    {
        if(CapsuleProgressTrack==null) return;
        bool visible=IsVisible && preferences.DisplayMode=="capsule" && !editingLayout && !widgetResizeEditing && preferences.CapsuleProgressEnabled && !closing;
        CapsuleProgressTrack.Visibility=visible && preferences.CapsuleProgressStyle is "line" or "both" ? Visibility.Visible : Visibility.Collapsed;
        CapsuleProgressBackground.Visibility=visible && preferences.CapsuleProgressStyle is "fill" or "both" ? Visibility.Visible : Visibility.Collapsed;
        if(visible && FileLog.TestDirectoryOverride==null) { if(!capsuleProgressTimer.IsEnabled) capsuleProgressTimer.Start(); }
        else capsuleProgressTimer.Stop();
        if(!visible)
        {
            CompactMusicProgress.Visibility=Visibility.Collapsed;
            if(capsuleProgressStatus!=null) capsuleProgressStatus.Text=preferences.CapsuleProgressEnabled
                ? "已选择："+ProgressSources.First(x=>x.Id==preferences.CapsuleProgressSource).Label+" · 收起为胶囊后显示"
                : "胶囊进度条已关闭";
            return;
        }
        string source=preferences.CapsuleProgressSource;
        if(source=="auto") source=CapsuleNoticeVisible && capsuleNotice?.Category!="music" ? "notice" : "music";
        var now=DateTimeOffset.UtcNow;
        double? value=null; string label="";
        var system=systemPerformance.Current;
        switch(source)
        {
            case "notice":
                if(CapsuleNoticeVisible && capsuleReadClock.Identity.Length>0)
                {
                    value=capsuleReadClock.Remaining(now);
                    label=now<capsuleReadClock.ReadingUntil ? "通知正在滚动阅读，倒计时尚未开始" : $"通知剩余 {Math.Max(0,(capsuleReadClock.Until-now).TotalSeconds):F1} 秒";
                }
                else label="等待通知";
                break;
            case "music":
                if(UseLocalVideoSummary && videoReady && Video.NaturalDuration.HasTimeSpan && Video.NaturalDuration.TimeSpan.TotalSeconds>0)
                { value=Video.Position.TotalSeconds/Video.NaturalDuration.TimeSpan.TotalSeconds; label="本地媒体播放进度"; }
                else if(SummaryMedia() is { } song)
                {
                    if(song.Id+"|"+song.Title+"|"+song.Playback!=capsuleTimelineId || now>=nextCapsuleTimelineRead)
                    {
                        capsuleTimelineId=song.Id+"|"+song.Title+"|"+song.Playback; nextCapsuleTimelineRead=now.AddSeconds(1);
                        capsuleProgressTimeline=media.ReadTimeline(song.Id);
                        if(capsuleProgressTimeline==null && lyricsTrack!=null && lyricsSession==song.Id && preferences.NeteaseNativeSync)
                            capsuleProgressTimeline=neteaseNative.Read(lyricsTrack.Id,song.Playback=="Playing");
                    }
                    if(capsuleProgressTimeline is { Duration: >0 } timeline && MusicSessionState.ValidTimeline(timeline)) { value=timeline.At(now)/timeline.Duration; label=$"音乐 {timeline.At(now):F0} / {timeline.Duration:F0} 秒"; }
                    else label="当前媒体未提供有效进度";
                }
                else label="等待音乐播放";
                break;
            case "cpu": value=system.CpuPercent/100; label="整机 CPU"; break;
            case "memory": value=system.MemoryPercent/100; label="系统内存"; break;
            case "appCpu": value=processSampler.State=="sampling" ? processSampler.History.LastOrDefault()?.CpuPercent/100 : null; label="所选应用 CPU"; break;
            case "appMemory": value=processSampler.State=="sampling" && system.TotalBytes>0 ? processSampler.History.LastOrDefault()?.WorkingSet/(double)system.TotalBytes : null; label="所选应用内存／系统总内存"; break;
            case "gpu":
                value=capsuleGpuPercent/100; label="GPU 最忙引擎";
                if(now>=nextCapsuleGpuSample && !capsuleGpuBusy && FileLog.TestDirectoryOverride==null) _=SampleCapsuleGpu();
                break;
        }
        CompactMusicProgress.Visibility=source=="music" && value.HasValue && !unifiedActive?Visibility.Visible:Visibility.Collapsed;
        CompactMusicProgressFill.Width=Math.Max(0,CompactMusicProgress.ActualWidth)*(value??0);
        if(source=="music" || value==null){CapsuleProgressTrack.Visibility=Visibility.Collapsed;CapsuleProgressBackground.Visibility=Visibility.Collapsed;}
        capsuleProgressValue=value is double n && double.IsFinite(n) ? Math.Clamp(n,0,1) : null;
        capsuleProgressLabel=label;
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(preferences.CapsuleProgressColor));
        CapsuleProgressFill.Background=brush;CompactMusicProgressFill.Background=brush;
        CapsuleProgressTrack.Height=preferences.CapsuleProgressThickness;
        CapsuleProgressTrack.Background=new SolidColorBrush(Color.FromArgb(40,brush.Color.R,brush.Color.G,brush.Color.B));
        CapsuleProgressFill.Opacity=.95;
        CapsuleProgressFill.Width=Math.Max(0,ActualWidth-2)*(capsuleProgressValue ?? 0);
        var backgroundColor=(Color)ColorConverter.ConvertFromString(preferences.CapsuleProgressFillColor);
        CapsuleProgressBackgroundFill.Background=new SolidColorBrush(backgroundColor);
        CapsuleProgressBackgroundFill.Opacity=ReadableFillOpacity(backgroundColor)*preferences.WindowOpacityPercent/100;
        CapsuleProgressBackgroundFill.Width=Math.Max(0,ActualWidth-2)*(capsuleProgressValue ?? 0);
        if(capsuleProgressStatus!=null) capsuleProgressStatus.Text=label+(capsuleProgressValue is double p ? $" · {p:P0}" : " · 数据不可用");
    }
    private double ReadableFillOpacity(Color fill)
    {
        static double Luminance(Color c)
        {
            double Linear(byte v) { double n=v/255d; return n<=.04045 ? n/12.92 : Math.Pow((n+.055)/1.055,2.4); }
            return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);
        }
        var surface=((SolidColorBrush)FindResource("Surface")).Color;
        var text=((SolidColorBrush)FindResource("TextSecondary")).Color;
        double opacity=preferences.CapsuleProgressFillOpacity;
        while(opacity>.02)
        {
            byte Mix(byte foreground,byte background)=>(byte)Math.Round(foreground*opacity+background*(1-opacity));
            var mixed=Color.FromRgb(Mix(fill.R,surface.R),Mix(fill.G,surface.G),Mix(fill.B,surface.B));
            double a=Luminance(text),b=Luminance(mixed);
            if((Math.Max(a,b)+.05)/(Math.Min(a,b)+.05)>=4.5) break;
            opacity-=.01;
        }
        return Math.Max(0,opacity);
    }
    private async Task SampleCapsuleGpu()
    {
        capsuleGpuBusy=true; nextCapsuleGpuSample=DateTimeOffset.UtcNow.AddSeconds(1);
        try { capsuleGpuPercent=await Task.Run(capsuleGpu.Sample); }
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException) { capsuleGpuPercent=null; }
        finally { capsuleGpuBusy=false; }
    }
    private void CleanupCapsuleProgress() { capsuleProgressTimer.Stop(); capsuleGpu.Dispose(); }
}
