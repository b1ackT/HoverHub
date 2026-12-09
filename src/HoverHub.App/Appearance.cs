using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private MediaState[] mediaStates = [];
    private bool unreadActivity, resizingAppearance;
    private double appearanceWidth = double.NaN, appearanceHeight = double.NaN;
    private string metricSummary = "性能采样中";
    private long lastPulse;
    private readonly DispatcherTimer resizeEnd = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private bool MotionEnabled => preferences.Animations && SystemParameters.ClientAreaAnimation;

    private void InitializeAppearance()
    {
        if(preferences.AmbientDesignRevision<1)
        {
            if(preferences.CapsuleProgressColor=="#89B4FA")preferences.CapsuleProgressColor="#97A8EE";
            if(preferences.CapsuleProgressFillColor=="#71D7BE")preferences.CapsuleProgressFillColor="#8FD2B5";
            preferences.AmbientDesignRevision=1;
        }
        if(preferences.AmbientDesignRevision<2)
        {
            if(preferences.CapsuleProgressColor=="#97A8EE")preferences.CapsuleProgressColor="#BECDE1";
            if(preferences.CapsuleProgressFillColor=="#8FD2B5")preferences.CapsuleProgressFillColor="#BCCFBE";
            if(preferences.AmbientColor=="#71D7BE")preferences.AmbientColor="#BCCFBE";
            if(preferences.NotificationPulse?.Color=="#97A8EE")preferences.NotificationPulse=preferences.NotificationPulse with{Color="#BECDE1"};
            preferences.AmbientDesignRevision=2;
        }
        preferences.DisplayMode="capsule";preferences.EntryMode="capsule";preferences.Compact=true;
        if(preferences.Module=="settings")preferences.Module="media";
        if (preferences.Module is not ("media" or "video" or "activity" or "warthunder" or "settings")) preferences.Module = "media";
        if (preferences.EntryMode is not ("micro" or "capsule")) preferences.EntryMode = "capsule";
        if (preferences.DisplayMode is not ("micro" or "capsule" or "expanded")) preferences.DisplayMode = "capsule";
        SetModule(preferences.Module, false);
        SetView(preferences.DisplayMode, false);
        UpdatePreferenceLabels();
    }

    private void RegisterAppearanceCommands()
    {
        router.Register("overlay.expand", "展开当前模块", (r, ct) => OnUi(r, () =>
        { if (editingLayout) return EditInProgress(r); SetView("expanded"); return CommandResult.Ok(r, "面板已展开。"); }, ct));
        router.Register("ui.mode", "设置 micro、capsule 或 expanded 形态", (r, ct) => OnUi(r, () =>
        {
            var value = r.String("value");
            if (value is not ("micro" or "capsule" or "expanded")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 micro、capsule 或 expanded。");
            if (editingLayout) return EditInProgress(r);
            SetView(value); return CommandResult.Ok(r, "入口形态已更新。");
        }, ct));
        router.Register("ui.module", "切换 media、video、activity、warthunder 或 settings 模块", (r, ct) => OnUi(r, () =>
        {
            var value = r.String("value");
            if (value is not ("media" or "video" or "activity" or "warthunder" or "settings")) return CommandResult.Fail(r, "invalid_arguments", "未知模块。");
            if (editingLayout) return EditInProgress(r);
            SetModule(value); SetView("expanded"); return CommandResult.Ok(r, "已切换模块。");
        }, ct));
        foreach (string command in new[] { "ui.motion", "ui.metrics" })
            router.Register(command, "设置 on 或 off", (r, ct) => OnUi(r, () =>
            {
                var value = r.String("value");
                if (value is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 on 或 off。");
                if (r.Command == "ui.motion") { preferences.Animations = value == "on"; if (!preferences.Animations) StopMotion(); }
                else { preferences.ShowMetrics = value == "on"; preferences.CapsuleContent = preferences.ShowMetrics ? "hud" : "lyrics"; InitializeMediaSelection(); }
                preferences.Save(); UpdatePreferenceLabels(); UpdateSummary();
                return CommandResult.Ok(r, "偏好已保存。");
            }, ct));
        router.Register("ui.snapshot", "导出工具自身界面用于视觉检查", async (r, ct) =>
        {
            // The native window size and render animation settle on a later dispatcher frame.
            await Task.Delay(260, ct);
            return await OnUi(r, () =>
        {
            string? path = r.String("path");
            if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                return CommandResult.Fail(r, "invalid_path", "请提供 PNG 完整路径。");
            UpdateLayout();
            double scale = r.String("scale") == "1" ? 1 : 2;
            var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(ActualWidth * scale)), Math.Max(1, (int)Math.Ceiling(ActualHeight * scale)), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(Shell);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            png.Save(file);
            return CommandResult.Ok(r, "界面预览已保存。", new { path });
        }, ct);
        });
    }

    private void SetView(string mode, bool animate = true)
    {
        if(mode!="expanded")SetKeyboardEditing(false);
        if(widgetResizeEditing && mode!="capsule") SetWidgetResizeEditing(false);
        if (editingLayout) return;
        if(IsLoaded && mode!="expanded" && preferences.DisplayMode=="expanded")SuppressHoverAfterCollapse();
        CaptureBaseTransition(animate);
        miniHudActive = false; capsuleHoverTimer.Stop(); capsuleLeaveTimer.Stop(); MiniHudContent.Visibility = Visibility.Collapsed;
        hudDetail = hudPinned = false;
        preferences.DisplayMode = mode;
        if (mode != "expanded") preferences.EntryMode = mode;
        preferences.Compact = mode != "expanded";
        CompactHeader.Visibility = preferences.Compact ? Visibility.Visible : Visibility.Collapsed;
        ExpandedContent.Visibility = preferences.Compact ? Visibility.Collapsed : Visibility.Visible;
        CompactHeader.Height = mode == "micro" ? 30 : 38;
        CompactHeader.ColumnDefinitions[2].Width = new GridLength(mode == "micro" ? 0 : 30);
        QuickAction.Visibility = mode == "micro" ? Visibility.Collapsed : Visibility.Visible;
        CapsuleSummary.Visibility = mode == "micro" ? Visibility.Collapsed : Visibility.Visible;
        if (mode == "expanded" && preferences.Module == "activity") { unreadActivity = false; AcknowledgeNotifications(); }
        UpdateSummary(); ResizeAppearance(animate); UpdateWindowShape(); PlayBaseTransition(animate);
        if (IsLoaded) preferences.Save();
    }

    private void SetModule(string module, bool animate = true)
    {
        if (editingLayout) return;
        CaptureBaseTransition(animate);
        preferences.Module = module;
        MainTileEditorHost.Visibility=Visibility.Collapsed;
        if (module != "warthunder") { SuspendRunwayApproach();SuspendMinimap();radarWindow?.Hide();StopAirRadar();StopRwr(); }
        else UpdateMinimap();
        foreach (var (name, panel, tab) in new (string, FrameworkElement, Button)[]
        {
            ("media", MediaPanel, MediaTab), ("video", VideoPanel, VideoTab),
            ("activity", ActivityPanel, ActivityTab), ("warthunder", WarThunderPanel, WarThunderTab), ("settings", SettingsPanel, SettingsTab)
        })
        {
            panel.Visibility = module == name ? Visibility.Visible : Visibility.Collapsed;
            tab.Background = module == name ? (Brush)FindResource("SurfaceSecondary") : Brushes.Transparent;
            tab.Foreground = (Brush)FindResource(module == name ? "Accent" : "TextSecondary");
        }
        if (module == "activity" && !preferences.Compact) unreadActivity = false;
        if (module == "activity" && !preferences.Compact) AcknowledgeNotifications();
        UpdateWarThunderPanel();
        ContentScroll.ScrollToTop();
        if(module=="settings" && mainTileEditorReady){OpenMainTileEditor();SelectEditorSection(true);}
        ResizeAppearance(animate); UpdateSummary(); PlayBaseTransition(animate);
        if (IsLoaded) preferences.Save();
    }

    private void ResizeAppearance(bool animate)
    {
        if (closing || editingLayout) return;
        if(preferences.Compact)
        {
            // Hidden control-center trees do not participate in capsule sizing.
            var compact=PreferredLayout(preferences.DisplayMode=="micro"?32:40);
            CompactHeader.Height=widgetResizeEditing?Math.Max(30,widgetResizeBaseSize.Height-2):miniHudActive?Math.Max(30,capsuleMiniBaseSize.Height-2):compact.Height-2;
            RedirectRestLayout(compact.Width,compact.Height,animate);return;
        }
        double targetWidth = PreferredLayout(220).Width;
        ContentScroll.MaxHeight = Math.Max(32, MaxHeight - 158);
        // Measure the active body directly. ScrollViewer can retain its previous viewport
        // in DesiredSize after switching modules, so it must not size the native window.
        FrameworkElement activePanel = preferences.Module switch
        { "video" => VideoPanel, "activity" => ActivityPanel, "settings" => SettingsPanel, "warthunder" => WarThunderPanel, _ => MediaPanel };
        if(MainTileEditorHost.Visibility==Visibility.Visible)activePanel=MainTileEditorHost;
        var constraint = new Size(targetWidth - 32, double.PositiveInfinity);
        HudSizeResolver.PrepareBindings(activePanel);
        foreach (var element in new FrameworkElement[] { activePanel, ExpandedHeader, ModuleTabs, PanelFooter })
            element.Measure(constraint);
        double expandedHeight = 2 + ExpandedHeader.DesiredSize.Height + ModuleTabs.DesiredSize.Height +
            Math.Min(ContentScroll.MaxHeight, activePanel.DesiredSize.Height) + PanelFooter.DesiredSize.Height;
        automaticExpandedHeight = expandedHeight;
        var preferred = PreferredLayout(preferences.DisplayMode switch { "micro" => 32, "capsule" => 40, _ => expandedHeight });
        double targetHeight = preferred.Height;
        if(preferences.Module=="media" && MainTileEditorHost.Visibility!=Visibility.Visible)
            targetHeight=Math.Min(targetHeight,Math.Clamp(expandedHeight,160,MaxHeight));
        if (preferences.Compact) CompactHeader.Height = widgetResizeEditing ? Math.Max(30,widgetResizeBaseSize.Height-2) : miniHudActive ? Math.Max(30,capsuleMiniBaseSize.Height-2) : targetHeight - 2;
        else ContentScroll.MaxHeight = Math.Max(32, targetHeight - (expandedHeight - Math.Min(ContentScroll.MaxHeight, activePanel.DesiredSize.Height)));
        hudRestScrollHeight = ContentScroll.MaxHeight;
        RedirectRestLayout(targetWidth, targetHeight, animate);
    }

    private void AppearanceSizeChanged(object sender, SizeChangedEventArgs e) { UpdateWindowShape(); if (editingLayout && preferences.DisplayMode == "capsule") RenderCapsuleWidgets(Width, Height); }

    private void UpdateWindowShape() => hudMorph?.RefreshShape();
    private void ApplyHudShape(Size size,double radius)
    {
        // Border paints the curved edge; one reused WPF clip protects the children.
        // No integer Win32 region, no native/WPF silhouette switch at animation end.
        radius=Math.Clamp(radius,0,Math.Min(size.Width,size.Height)/2);
        if(Shell.Clip is not RectangleGeometry clip){clip=new RectangleGeometry();Shell.Clip=clip;}
        clip.Rect=new Rect(size);clip.RadiusX=clip.RadiusY=radius;
        ShellBorder.CornerRadius=new CornerRadius(radius);
        ShellBorder.BorderThickness=new Thickness(1/VisualTreeHelper.GetDpi(this).DpiScaleX);
        UpdatePulseGeometry(radius);
    }

    private void StopMotion()
    {
        hudMorph?.Finish(); CompleteHudContentMotion();
        StopPulse();
        StopSummaryScroll(); StopWidgetMotion();
        BeginAnimation(WidthProperty, null); BeginAnimation(HeightProperty, null);
        ModuleContent.BeginAnimation(OpacityProperty, null);
        ContentTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        resizeEnd.Stop(); resizingAppearance = false;
    }

    private void UpdateSummary()
    {
        var current = SummaryMedia();
        CapsuleDragGlyph.Source=AmbientDesign.IconSource(preferences.Module=="warthunder"?"radar":"music-note");
        string mediaText = UseLocalVideoSummary ? (videoState == "failed" ? "视频加载失败" : System.IO.Path.GetFileName(videoPath)!)
            : CapsuleShowsLyrics && lyricSummary.Length > 0 ? lyricSummary
            : current != null ? (string.IsNullOrWhiteSpace(current.Title) ? "媒体已连接" : current.Title)
            : unreadActivity ? "有新动态" : "随时待命";
        capsuleFullSummary = preferences.CapsuleContent == "hud" ? metricSummary : preferences.CapsuleContent == "combined" ? mediaText + " · " + metricSummary : mediaText;
        string fitted = FittedHud(mediaText);
        SummaryText.Text = preferences.CapsuleContent == "hud" ? fitted : preferences.CapsuleContent == "combined" && fitted.Length > 0 ? mediaText + " · " + fitted : mediaText;
        SummaryText.ToolTip = (current?.Music.Source ?? "HoverHub") + "\n" + current?.Title + "\n" + capsuleFullSummary;
        UpdateLyricsActivity();
        UnreadDot.Visibility = unreadActivity ? Visibility.Visible : Visibility.Collapsed;
        // Capsule keeps the dot at the end of its summary; micro uses the whole middle slot.
        UnreadDot.HorizontalAlignment = preferences.DisplayMode == "micro" ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        UnreadDot.Margin = preferences.DisplayMode == "micro" ? new Thickness(0) : new Thickness(0, 0, 3, 0);
        var musicModel=preferences.Module!="warthunder" && !UseLocalVideoSummary && current!=null?GetMusicViewModel(current):null;
        BindCompactMusic(musicModel);
        if(musicModel==null)
        {
            QuickAction.ToolTip="当前媒体播放／暂停";QuickAction.IsEnabled=UseLocalVideoSummary && videoReady;
            QuickGlyph.Data=Geometry.Parse(UseLocalVideoSummary && !paused?"M 3,2 L 6,2 L 6,12 L 3,12 Z M 9,2 L 12,2 L 12,12 L 9,12 Z":"M 4,2 L 12,7 L 4,12 Z");
        }
        if (preferences.AutoCapsuleWidth && preferences.DisplayMode == "capsule" && !editingLayout) ResizeAppearance(true);
        RenderCapsuleWidgets(); RefreshSummaryPresentation();
        RefreshCapsuleNotice();
    }
    private static string PlaybackLabel(string status) => status switch
    { "Playing" => "播放中", "Paused" => "已暂停", "Stopped" => "已停止", "Closed" => "已关闭", _ => "已连接" };
    private void UpdatePreferenceLabels()
    {
        MotionButton.Content = preferences.Animations ? "动效与边缘提示    开启" : "动效与边缘提示    关闭";
        MetricsButton.Content = preferences.ShowMetrics ? "HUD 数据摘要          开启" : "HUD 数据摘要          关闭";
        LyricsButton.Content = preferences.ShowLyrics ? "网易云歌词            开启" : "网易云歌词            关闭";
        NativeLyricsButton.Content = preferences.NeteaseNativeSync ? "网易云本地进度      开启" : "网易云本地进度      关闭";
        UpdatePulseButtons();
    }

    private void ExpandSummary(object sender, MouseButtonEventArgs e) { if(!widgetResizeEditing) { if (miniHudActive) SetView("expanded"); else SetMiniHud(true); } e.Handled = true; }
    private async void ModuleClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string module }) await ExecuteAsync("ui.module", new { value = module }); }
    private async void ShapeClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string mode }) await ExecuteAsync("ui.mode", new { value = mode }); }
    private async void MotionClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.motion", new { value = preferences.Animations ? "off" : "on" });
    private async void MetricsClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.metrics", new { value = preferences.ShowMetrics ? "off" : "on" });
    private async void QuickActionClick(object sender, RoutedEventArgs e)
    {
        if(ReferenceEquals(sender,QuickAction) && QuickAction.Command!=null)return;
        if (preferences.Module == "warthunder" && ReferenceEquals(sender,QuickAction)) { await ExecuteAsync("radar.live", new { value = warThunderEnabled ? "off" : "on" }); return; }
        if (UseLocalVideoSummary && videoReady) await ExecuteAsync("video.toggle");
        else
        {
            var current = SummaryMedia();
            if (current != null) await ExecuteAsync(current.Playback == "Playing" ? "media.pause" : "media.play", new { session = current.Id });
        }
    }
}
