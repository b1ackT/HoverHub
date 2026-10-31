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
    private bool unreadActivity, resizingAppearance, anchorRight, anchorBottom;
    private double anchorX, anchorY;
    private double appearanceWidth = double.NaN, appearanceHeight = double.NaN;
    private string metricSummary = "性能采样中";
    private long lastPulse;
    private readonly DispatcherTimer resizeEnd = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private bool MotionEnabled => preferences.Animations && SystemParameters.ClientAreaAnimation;

    private void InitializeAppearance()
    {
        if (preferences.Module is not ("media" or "video" or "activity" or "settings")) preferences.Module = "media";
        if (preferences.EntryMode is not ("micro" or "capsule")) preferences.EntryMode = "capsule";
        if (preferences.DisplayMode is not ("micro" or "capsule" or "expanded")) preferences.DisplayMode = "capsule";
        resizeEnd.Tick += (_, _) =>
        {
            resizeEnd.Stop();
            BeginAnimation(WidthProperty, null); BeginAnimation(HeightProperty, null);
            Width = appearanceWidth; Height = appearanceHeight;
            UpdateLayout(); UpdateWindowShape(); resizingAppearance = false; SavePosition();
        };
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
        router.Register("ui.module", "切换 media、video、activity 或 settings 模块", (r, ct) => OnUi(r, () =>
        {
            var value = r.String("value");
            if (value is not ("media" or "video" or "activity" or "settings")) return CommandResult.Fail(r, "invalid_arguments", "未知模块。");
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
        if (editingLayout) return;
        preferences.DisplayMode = mode;
        if (mode != "expanded") preferences.EntryMode = mode;
        preferences.Compact = mode != "expanded";
        CompactHeader.Visibility = preferences.Compact ? Visibility.Visible : Visibility.Collapsed;
        ExpandedContent.Visibility = preferences.Compact ? Visibility.Collapsed : Visibility.Visible;
        CompactHeader.Height = mode == "micro" ? 30 : 38;
        CompactHeader.ColumnDefinitions[2].Width = new GridLength(mode == "micro" ? 0 : 30);
        QuickAction.Visibility = mode == "micro" ? Visibility.Collapsed : Visibility.Visible;
        CapsuleSummary.Visibility = mode == "micro" ? Visibility.Collapsed : Visibility.Visible;
        ShellBorder.CornerRadius = new CornerRadius(mode == "expanded" ? 14 : mode == "micro" ? 16 : 20);
        if (mode == "expanded" && preferences.Module == "activity") { unreadActivity = false; AcknowledgeNotifications(); }
        UpdateSummary(); ResizeAppearance(animate); UpdateWindowShape();
        if (IsLoaded) preferences.Save();
    }

    private void SetModule(string module, bool animate = true)
    {
        if (editingLayout) return;
        preferences.Module = module;
        foreach (var (name, panel, tab) in new (string, FrameworkElement, Button)[]
        {
            ("media", MediaPanel, MediaTab), ("video", VideoPanel, VideoTab),
            ("activity", ActivityPanel, ActivityTab), ("settings", SettingsPanel, SettingsTab)
        })
        {
            panel.Visibility = module == name ? Visibility.Visible : Visibility.Collapsed;
            tab.Background = module == name ? (Brush)FindResource("SurfaceSecondary") : Brushes.Transparent;
            tab.Foreground = (Brush)FindResource(module == name ? "Accent" : "TextSecondary");
        }
        if (module == "activity" && !preferences.Compact) unreadActivity = false;
        if (module == "activity" && !preferences.Compact) AcknowledgeNotifications();
        ContentScroll.ScrollToTop();
        if (animate && IsLoaded && MotionEnabled)
        {
            ModuleContent.BeginAnimation(OpacityProperty, new DoubleAnimation(.4, 1, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.Stop });
            ContentTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.Stop });
        }
        ResizeAppearance(animate); UpdateSummary();
        if (IsLoaded) preferences.Save();
    }

    private void ResizeAppearance(bool animate)
    {
        if (closing || editingLayout) return;
        double targetWidth = PreferredLayout(220).Width;
        ContentScroll.MaxHeight = Math.Max(32, MaxHeight - 158);
        // Measure the active body directly. ScrollViewer can retain its previous viewport
        // in DesiredSize after switching modules, so it must not size the native window.
        FrameworkElement activePanel = preferences.Module switch
        { "video" => VideoPanel, "activity" => ActivityPanel, "settings" => SettingsPanel, _ => MediaPanel };
        var constraint = new Size(targetWidth - 32, double.PositiveInfinity);
        foreach (var element in new FrameworkElement[] { activePanel, ExpandedHeader, ModuleTabs, PanelFooter })
        { element.InvalidateMeasure(); element.Measure(constraint); }
        double expandedHeight = 2 + ExpandedHeader.DesiredSize.Height + ModuleTabs.DesiredSize.Height +
            Math.Min(ContentScroll.MaxHeight, activePanel.DesiredSize.Height) + PanelFooter.DesiredSize.Height;
        automaticExpandedHeight = expandedHeight;
        var preferred = PreferredLayout(preferences.DisplayMode switch { "micro" => 32, "capsule" => 40, _ => expandedHeight });
        double targetHeight = preferred.Height;
        if (preferences.Compact) CompactHeader.Height = targetHeight - 2;
        else ContentScroll.MaxHeight = Math.Max(32, targetHeight - (expandedHeight - Math.Min(ContentScroll.MaxHeight, activePanel.DesiredSize.Height)));
        // Native WM_SIZE feedback can update Window's base values during animation.
        // Keep independent destinations and explicitly commit them when the clocks end.
        if (Math.Abs(appearanceWidth - targetWidth) < .5 && Math.Abs(appearanceHeight - targetHeight) < .5) return;
        appearanceWidth = targetWidth; appearanceHeight = targetHeight;
        double oldWidth = ActualWidth > 0 ? ActualWidth : Width;
        double oldHeight = ActualHeight > 0 ? ActualHeight : Height;
        BeginAnimation(WidthProperty, null); BeginAnimation(HeightProperty, null);
        // The nearer outer edges stay fixed while the panel grows into the desktop.
        var bounds = SystemParameters.WorkArea;
        anchorRight = Left + oldWidth / 2 > bounds.Left + bounds.Width / 2;
        anchorBottom = Top + oldHeight / 2 > bounds.Top + bounds.Height / 2;
        anchorX = anchorRight ? Left + oldWidth : Left;
        anchorY = anchorBottom ? Top + oldHeight : Top;
        resizingAppearance = IsLoaded;
        Width = targetWidth; Height = targetHeight;
        if (animate && IsLoaded && IsVisible && MotionEnabled)
        {
            var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(WidthProperty, new DoubleAnimation(oldWidth, targetWidth, TimeSpan.FromMilliseconds(180)) { EasingFunction = easing, FillBehavior = FillBehavior.Stop });
            BeginAnimation(HeightProperty, new DoubleAnimation(oldHeight, targetHeight, TimeSpan.FromMilliseconds(180)) { EasingFunction = easing, FillBehavior = FillBehavior.Stop });
        }
        resizeEnd.Stop();
        if (IsLoaded) resizeEnd.Start();
        UpdateWindowShape();
    }

    private void AppearanceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (resizingAppearance)
        {
            var bounds = SystemParameters.WorkArea;
            Left = Math.Clamp(anchorRight ? anchorX - e.NewSize.Width : anchorX, bounds.Left, Math.Max(bounds.Left, bounds.Right - e.NewSize.Width));
            Top = Math.Clamp(anchorBottom ? anchorY - e.NewSize.Height : anchorY, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - e.NewSize.Height));
        }
        UpdateWindowShape();
    }

    private void UpdateWindowShape()
    {
        if (handle == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        double radius = CurrentCornerRadius; ShellBorder.CornerRadius = new CornerRadius(radius);
        nint region = Native.CreateRoundRectRgn(0, 0, (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX) + 1,
            (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY) + 1, (int)(radius * 2 * dpi.DpiScaleX), (int)(radius * 2 * dpi.DpiScaleY));
        if (region != 0 && Native.SetWindowRgn(handle, region, true) == 0) Native.DeleteObject(region);
        UpdatePulseGeometry(radius);
    }

    private void StopMotion()
    {
        StopPulse();
        StopSummaryScroll();
        BeginAnimation(WidthProperty, null); BeginAnimation(HeightProperty, null);
        if (!editingLayout && double.IsFinite(appearanceWidth)) { Width = appearanceWidth; Height = appearanceHeight; }
        ModuleContent.BeginAnimation(OpacityProperty, null);
        ContentTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        resizeEnd.Stop(); resizingAppearance = false;
    }

    private void UpdateSummary()
    {
        var current = SummaryMedia();
        string mediaText = UseLocalVideoSummary ? (videoState == "failed" ? "视频加载失败" : System.IO.Path.GetFileName(videoPath)!)
            : CapsuleShowsLyrics && lyricSummary.Length > 0 ? lyricSummary
            : current != null ? (string.IsNullOrWhiteSpace(current.Title) ? "媒体已连接" : current.Title)
            : unreadActivity ? "有新动态" : "随时待命";
        capsuleFullSummary = preferences.CapsuleContent == "hud" ? metricSummary : preferences.CapsuleContent == "combined" ? mediaText + " · " + metricSummary : mediaText;
        string fitted = FittedHud(mediaText);
        SummaryText.Text = preferences.CapsuleContent == "hud" ? fitted : preferences.CapsuleContent == "combined" && fitted.Length > 0 ? mediaText + " · " + fitted : mediaText;
        SummaryText.ToolTip = (current?.App ?? "HoverHub") + "\n" + current?.Title + "\n" + capsuleFullSummary;
        UpdateLyricsActivity();
        UnreadDot.Visibility = unreadActivity ? Visibility.Visible : Visibility.Collapsed;
        // Capsule keeps the dot at the end of its summary; micro uses the whole middle slot.
        UnreadDot.HorizontalAlignment = preferences.DisplayMode == "micro" ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        UnreadDot.Margin = preferences.DisplayMode == "micro" ? new Thickness(0) : new Thickness(0, 0, 3, 0);
        QuickAction.IsEnabled = UseLocalVideoSummary ? videoReady : current is { CanPlay: true } || current is { CanPause: true };
        bool playing = UseLocalVideoSummary ? !paused : current?.Playback == "Playing";
        QuickGlyph.Data = Geometry.Parse(playing ? "M 3,2 L 6,2 L 6,12 L 3,12 Z M 9,2 L 12,2 L 12,12 L 9,12 Z" : "M 4,2 L 12,7 L 4,12 Z");
        if (preferences.AutoCapsuleWidth && preferences.DisplayMode == "capsule" && !editingLayout) ResizeAppearance(false);
        RefreshSummaryPresentation();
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

    private async void ExpandSummary(object sender, MouseButtonEventArgs e) { await ExecuteAsync("overlay.expand"); e.Handled = true; }
    private async void ModuleClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string module }) await ExecuteAsync("ui.module", new { value = module }); }
    private async void ShapeClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string mode }) await ExecuteAsync("ui.mode", new { value = mode }); }
    private async void MotionClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.motion", new { value = preferences.Animations ? "off" : "on" });
    private async void MetricsClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.metrics", new { value = preferences.ShowMetrics ? "off" : "on" });
    private async void QuickActionClick(object sender, RoutedEventArgs e)
    {
        if (UseLocalVideoSummary && videoReady) await ExecuteAsync("video.toggle");
        else
        {
            var current = SummaryMedia();
            if (current != null) await ExecuteAsync(current.Playback == "Playing" ? "media.pause" : "media.play", new { session = current.Id });
        }
    }
}
