using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow : Window
{
    private readonly CommandRouter router;
    private readonly MediaService media = new();
    private readonly Preferences preferences = Preferences.Load();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly Process process = Process.GetCurrentProcess();
    private ForegroundTracker? foreground;
    private nint handle;
    private bool refreshing, refreshAgain, paused, videoReady, closing;
    private string? videoPath;
    private string videoState = "closed";
    private string? videoError;
    private int refreshTicks;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Queue<ActivityEntry> recent = new();

    public MainWindow(CommandRouter router)
    {
        this.router = router;
        InitializeComponent();
        MaxHeight = Math.Max(220, SystemParameters.WorkArea.Height - 40);
        VideoPlaceholder.Text = "还没有视频";
        RestorePosition();
        InitializeAppearance();
        InitializePulse();
        InitializeLyrics();
        InitializeNotifications();
        InitializeHud();
        InitializeWindowVisuals();
        InitializeMediaSelection();
        InitializeFileDiagnostics();
        InitializeAdaptiveLayout();
        InitializeCapsuleWidgets();
        InitializeUnifiedHud();
        InitializeInformation();
        InitializeAmbient();
        InitializeRadar();
        InitializeCopilot();
        InitializeTeamStreaks(); InitializePlayerStats(); InitializeVisualGhost();
        InitializeMailCodes();
        InitializeCapsuleProgress();
        RegisterCommands();
        router.Completed += ActivityCompleted;
        SourceInitialized += InitializeNative;
        SizeChanged += AppearanceSizeChanged;
        IsVisibleChanged += (_, _) => { if (!IsVisible) StopPulse(); UpdateLyricsTimeline(); UpdateLyricsActivity(); RefreshSummaryPresentation(); };
        Loaded += async (_, _) =>
        {
            RestorePosition();
            ApplyCorners();
            ResizeAppearance(false);
            if (FileLog.TestDirectoryOverride != null) return;
            try { await media.InitializeAsync(); await RefreshMediaAsync(); }
            catch (Exception ex) { MediaHint.Text = "系统媒体接口不可用：" + ex.Message; FileLog.Write("media.init", ex.Message); }
            if (!closing) { timer.Start(); if (preferences.ListenToNotifications) await notifications!.StartAsync(false); }
        };
        media.Changed += MediaChanged;
        timer.Tick += async (_, _) => { SampleStatus(); if (++refreshTicks % 5 == 0) await RefreshMediaAsync(); };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SavePosition(); };
        LocationChanged += (_, _) => { if (IsLoaded) { saveTimer.Stop(); saveTimer.Start(); } };
        Closing += (_, e) => { if (!closing) { e.Cancel = true; FinishLayoutEdit(false); HideWebWindow(); Hide(); } };
        Closed += (_, _) => Cleanup();
    }

    private void InitializeNative(object? sender, EventArgs e)
    {
        handle = new WindowInteropHelper(this).Handle;
        Native.SetWindowLongPtrW(handle, -20, (nint)(Native.GetWindowLongPtrW(handle, -20).ToInt64() | Native.NoActivate | Native.ToolWindow));
        HwndSource.FromHwnd(handle).AddHook(WindowMessage);
        foreground = new ForegroundTracker(handle);
        UpdateWindowShape();
        if (FileLog.TestDirectoryOverride != null) return;
        InitializeTray();
        bool toggle = Native.RegisterHotKey(handle, 1, 0x4003, 0x48);
        bool compact = Native.RegisterHotKey(handle, 2, 0x4003, 0x4A);
        if (!Native.RegisterHotKey(handle, 3, 0x4003, 0x4B)) FileLog.Write("ambient", "Ctrl+Alt+K unavailable.");
        if (!toggle || !compact) StatusText.Text = "部分快捷键已被占用；可使用 CLI 控制显隐。";
    }

    private nint WindowMessage(nint hwnd, int message, nint wp, nint lp, ref bool handled)
    {
        if (message == 0x21) { handled = true; return 3; } // MA_NOACTIVATE: retain the mouse message.
        if (message == 0x312)
        {
            handled = true;
            _ = ExecuteAsync(wp == 1 ? "overlay.toggle" : wp == 3 ? "ambient.open" : "overlay.compact");
        }
        if (message == 0x7E) Dispatcher.BeginInvoke(RestorePosition); // display topology changed
        return 0;
    }

    private void RegisterCommands()
    {
        router.Register("system.capabilities", "列出当前已实现命令", (r, _) => Task.FromResult(CommandResult.Ok(r, "当前能力", router.Capabilities)));
        router.Register("system.activity", "读取最近 100 条操作结果", (r, _) => Task.FromResult(CommandResult.Ok(r, "操作记录", router.ReadActivity())));
        router.Register("system.status", "读取焦点、性能与显示状态", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "当前状态", new
        {
            version = typeof(MainWindow).Assembly.GetName().Version?.ToString(), visible = IsVisible, compact = preferences.Compact,
            appearance = new { mode = preferences.DisplayMode, module = preferences.Module, animations = preferences.Animations,
                showMetrics = preferences.ShowMetrics, showLyrics = preferences.ShowLyrics, width = ActualWidth, height = ActualHeight,
                transitioning = resizingAppearance, pulseActive = PulsePath.Visibility == Visibility.Visible, pulseStyle = CurrentPulseStyle,
                editing = editingLayout, left = Left, top = Top,
                opacityPercent = preferences.WindowOpacityPercent, borderless = true, webContentOnly = preferences.WebContentOnly,
                cornerPercent = preferences.CornerPercent, pulsePattern = preferences.PulsePattern, pulseLapTiming = preferences.UsePulseLapTiming,
                pulseLapSeconds = preferences.PulseSecondsPerLap, pulseTotalMs = PulseCycleMs * CurrentPulseStyle.Laps, screenEdgePulse = preferences.ScreenEdgePulse, screenPulseWindows = screenPulses.Count },
            focus = foreground?.Snapshot(), memoryBytes = process.WorkingSet64,
            video = new { path = videoPath, ready = videoReady, state = videoState, error = videoError, paused, volume = Video.Volume },
            logDirectory = FileLog.DirectoryPath
        }), ct));
        RegisterAppearanceCommands();
        RegisterWindowVisualCommands();
        RegisterMediaSelectionCommands();
        RegisterFileDiagnosticCommands();
        RegisterProcessCommands();
        RegisterAdaptiveCommands();
        RegisterInformationCommands();
        RegisterUnifiedHudCommands();
        RegisterAmbientCommands();
        RegisterRadarCommands();
        RegisterCopilotCommands();
        RegisterTeamStreakCommands(); RegisterPlayerStatsCommands();
        RegisterPulseCommands();
        RegisterLayoutCommands();
        RegisterLyricsCommands();
        RegisterNotificationCommands();
        RegisterHudCommands();
        RegisterCapsuleWidgetCommands();
        RegisterWebCommands();
        foreach (var command in new[] { "overlay.show", "overlay.hide", "overlay.toggle", "overlay.compact" })
            router.Register(command, "控制悬浮面板，不请求前台激活", (r, ct) => OnUi(r, () =>
            {
                if (r.Command == "overlay.compact") { if (editingLayout) return EditInProgress(r); SetCompact(!preferences.Compact); }
                else if (r.Command == "overlay.hide" || r.Command == "overlay.toggle" && IsVisible) { FinishLayoutEdit(false); HideWebWindow(); Hide(); }
                else ShowWithoutActivation();
                return CommandResult.Ok(r, "面板状态已更新。", new { visible = IsVisible, compact = preferences.Compact });
            }, ct));
        router.Register("app.exit", "退出工具", (r, ct) => OnUi(r, () =>
        {
            // Let the transport return its acknowledgement before shutting down its listener.
            var exit = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            exit.Tick += async (_, _) => { exit.Stop(); closing = true; SavePosition(); Cleanup(); await ((App)Application.Current).ExitAsync(); };
            exit.Start(); return CommandResult.Ok(r, "正在退出。");
        }, ct));
        router.Register("media.status", "读取系统媒体会话", async (r, ct) => CommandResult.Ok(r, "媒体会话", await media.ReadAsync(ct)));
        router.Register("media.refresh", "刷新媒体卡片", async (r, ct) =>
        {
            await Dispatcher.InvokeAsync(RefreshMediaAsync, DispatcherPriority.Normal, ct).Task.Unwrap();
            return CommandResult.Ok(r, "媒体列表已刷新。");
        });
        foreach (var command in new[] { "media.play", "media.pause", "media.toggle", "media.next", "media.previous" })
            router.Register(command, "通过系统媒体接口控制播放", media.ExecuteAsync);
        foreach (var command in new[] { "video.open", "video.toggle", "video.stop", "video.seek", "video.volume" })
            router.Register(command, "控制工具内的本地视频", (r, ct) => OnUi(r, () => VideoCommand(r), ct));
    }

    private async Task<CommandResult> OnUi(CommandRequest request, Func<CommandResult> action, CancellationToken ct)
    {
        if (Dispatcher.CheckAccess()) { ct.ThrowIfCancellationRequested(); return action(); }
        return await Dispatcher.InvokeAsync(action, DispatcherPriority.Normal, ct);
    }

    private void ShowWithoutActivation()
    {
        Show();
        Native.SetWindowPos(handle, -1, 0, 0, 0, 0, 0x13); // NOMOVE | NOSIZE | NOACTIVATE
        if (pendingNotificationPulse) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!pendingNotificationPulse || !IsVisible) return;
            pendingNotificationPulse = false;
            if (CurrentPulseStyle.Enabled && !editingLayout && !preferences.AmbientEnabled && !preferences.InformationQuiet) { lastPulse = 0; PulseEdge(); }
        });
    }

    private void SetCompact(bool compact)
    {
        SetView(compact ? preferences.EntryMode : "expanded");
    }

    private async Task ExecuteAsync(string command, object? args = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await router.ExecuteAsync(CommandRequest.Create(command, args), timeout.Token);
    }
    private async void CommandClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string command }) await ExecuteAsync(command); }
    private async void SeekBack(object sender, RoutedEventArgs e) => await ExecuteAsync("video.seek", new { seconds = "-10" });
    private async void SeekForward(object sender, RoutedEventArgs e) => await ExecuteAsync("video.seek", new { seconds = "10" });
    private async void VolumeDown(object sender, RoutedEventArgs e) => await SetVolume(Video.Volume - .1);
    private async void VolumeUp(object sender, RoutedEventArgs e) => await SetVolume(Video.Volume + .1);
    private Task SetVolume(double volume) => ExecuteAsync("video.volume", new { value = Math.Clamp(volume * 100, 0, 100).ToString(CultureInfo.InvariantCulture) });

    private CommandResult VideoCommand(CommandRequest r)
    {
        switch (r.Command)
        {
            case "video.open":
                var path = r.String("path");
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || !File.Exists(path))
                    return CommandResult.Fail(r, "invalid_path", "请提供存在的本地视频完整路径。");
                Video.Stop(); Video.Close(); videoReady = false; paused = false; videoState = "loading"; videoError = null;
                videoPath = Path.GetFullPath(path); Video.Source = new Uri(videoPath);
                Video.Play(); VideoTitle.Text = "加载中 · " + Path.GetFileName(videoPath);
                VideoEmpty.Visibility = Visibility.Collapsed;
                SetModule("video"); SetView("expanded"); UpdateSummary();
                return CommandResult.Ok(r, "已提交视频加载请求；解码结果稍后显示。", new { path = videoPath, state = "loading" });
            case "video.toggle":
                if (!videoReady) return CommandResult.Fail(r, "not_ready", "视频尚未加载完成。");
                paused = !paused; videoState = paused ? "paused" : "playing"; if (paused) Video.Pause(); else Video.Play();
                UpdateSummary(); return CommandResult.Ok(r, paused ? "视频已暂停。" : "视频已播放。");
            case "video.stop":
                Video.Stop(); Video.Close(); videoPath = null; videoReady = false; paused = false; videoState = "closed"; videoError = null;
                VideoTitle.Text = "打开视频后会在这里显示"; VideoEmpty.Visibility = Visibility.Visible; UpdateSummary();
                return CommandResult.Ok(r, "视频已关闭。");
            case "video.seek":
                if (!videoReady || !Video.NaturalDuration.HasTimeSpan) return CommandResult.Fail(r, "not_seekable", "当前视频不能跳转。");
                if (!TryNumber(r, "seconds", out double seconds) || Math.Abs(seconds) > 86400)
                    return CommandResult.Fail(r, "invalid_arguments", "seconds 必须是 -86400 至 86400 的有限数字。");
                Video.Position = TimeSpan.FromSeconds(Math.Clamp(Video.Position.TotalSeconds + seconds, 0, Video.NaturalDuration.TimeSpan.TotalSeconds));
                return CommandResult.Ok(r, "已更新播放位置。", new { seconds = Video.Position.TotalSeconds });
            case "video.volume":
                if (!TryNumber(r, "value", out double volume) || volume is < 0 or > 100)
                    return CommandResult.Fail(r, "invalid_arguments", "value 必须是 0 至 100 的数字。");
                Video.Volume = volume / 100; VolumeText.Text = $"{volume:F0}%";
                PublishInformation("volume", "HoverHub 本地视频", $"音量 {volume:F0}%", "本地视频音量", new("important", 2));
                return CommandResult.Ok(r, "视频音量已更新。");
            default: return CommandResult.Fail(r, "unsupported", "不支持的视频命令。");
        }
    }
    private static bool TryNumber(CommandRequest r, string key, out double value) =>
        double.TryParse(r.String(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private void VideoOpened(object sender, RoutedEventArgs e)
    { videoReady = true; videoState = "playing"; VideoTitle.Text = Path.GetFileName(videoPath); StatusText.Text = "视频已就绪"; UpdateSummary(); }
    private void VideoFailed(object sender, ExceptionRoutedEventArgs e)
    {
        videoReady = false; videoState = "failed"; videoError = e.ErrorException.Message;
        VideoTitle.Text = "视频加载失败"; VideoEmpty.Visibility = Visibility.Visible; UpdateSummary();
        StatusText.Text = "系统解码器无法播放此文件：" + e.ErrorException.Message;
        FileLog.Write("video", e.ErrorException.Message);
    }
    private void VideoEnded(object sender, RoutedEventArgs e) { paused = true; videoState = "ended"; Video.Pause(); Video.Position = TimeSpan.Zero; StatusText.Text = "视频播放完毕。"; UpdateSummary(); }

    private void MediaChanged() => Dispatcher.BeginInvoke(async () => await RefreshMediaAsync());
    private async Task RefreshMediaAsync()
    {
        if (closing) return;
        if (refreshing) { refreshAgain = true; return; }
        refreshing = true; refreshAgain = false;
        try
        {
            var states = await media.ReadAsync(lifetime.Token);
            if (closing) return;
            if (refreshAgain) return; // A newer metadata event arrived while reading: coalesce to one trailing read.
            mediaStates = states;
            ObserveMusicInformation(states);
            UpdateMediaChoices();
            UpdateLyricsForMedia();
            MediaCards.Children.Clear();
            MediaHint.Text = states.Length == 0 ? "等待播放器连接" : $"已连接 {states.Length} 个播放器";
            MediaHint.Visibility = states.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            MediaEmpty.Visibility = states.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var state in states)
            {
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(state.Title) ? state.App : state.Title, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold });
                stack.Children.Add(new TextBlock { Text = $"{state.Artist} · {PlaybackLabel(state.Playback)}", FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 4, 0, 12) });
                var controls = new WrapPanel();
                Add("上一曲", "media.previous", state.CanPrevious); Add("播放", "media.play", state.CanPlay);
                Add("暂停", "media.pause", state.CanPause); Add("下一曲", "media.next", state.CanNext);
                stack.Children.Add(controls);
                MediaCards.Children.Add(new Border { BorderBrush = (Brush)FindResource("Outline"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 4, 0, 14), Margin = new Thickness(0, 0, 0, 12), Child = stack });
                void Add(string label, string command, bool enabled)
                {
                    var button = new Button { Content = label, IsEnabled = enabled, Padding = new Thickness(10, 6, 10, 6) };
                    button.Click += async (_, _) => await ExecuteAsync(command, new { session = state.Id });
                    controls.Children.Add(button);
                }
            }
            UpdateSummary(); ResizeAppearance(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { MediaHint.Text = "读取媒体失败：" + ex.Message; }
        finally { refreshing = false; if (refreshAgain && !closing) _ = Dispatcher.BeginInvoke(async () => await RefreshMediaAsync()); }
    }

    private void ActivityCompleted(ActivityEntry entry)
    {
        if (closing) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (closing) return;
            recent.Enqueue(entry); while (recent.Count > 6) recent.Dequeue();
            ActivityEmpty.Visibility = Visibility.Collapsed;
            ActivityList.Children.Clear();
            foreach (var item in recent.Reverse())
            {
                var row = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
                row.Children.Add(new TextBlock { Text = $"{item.Time:HH:mm:ss}  ·  {(item.Code == "ok" ? "已处理" : "需要留意")}", FontSize = 11, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 0, 0, 4), Typography = { NumeralAlignment = FontNumeralAlignment.Tabular } });
                row.Children.Add(new TextBlock { Text = item.Message, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                ActivityList.Children.Add(row);
            }
            StatusText.Text = entry.Message;
            StatusDot.Fill = entry.Code == "ok" ? (Brush)FindResource("Accent") : new SolidColorBrush(Color.FromRgb(233, 177, 94));
            if (!entry.Command.StartsWith("overlay.", StringComparison.Ordinal) && !entry.Command.StartsWith("ui.", StringComparison.Ordinal) && !entry.Command.StartsWith("notifications.", StringComparison.Ordinal) && !entry.Command.StartsWith("information.", StringComparison.Ordinal) && !entry.Command.StartsWith("process.", StringComparison.Ordinal) && !entry.Command.StartsWith("ambient.", StringComparison.Ordinal) && !entry.Command.StartsWith("teamstreaks.", StringComparison.Ordinal) && !entry.Command.StartsWith("playerstats.", StringComparison.Ordinal) && !entry.Command.StartsWith("guides.", StringComparison.Ordinal) && !entry.Command.StartsWith("copilot.", StringComparison.Ordinal) && !entry.Command.StartsWith("minimap.", StringComparison.Ordinal) && !entry.Command.StartsWith("dogtags.", StringComparison.Ordinal) && !entry.Command.StartsWith("radar.", StringComparison.Ordinal) && !entry.Command.StartsWith("hud.", StringComparison.Ordinal) && !entry.Command.StartsWith("media.", StringComparison.Ordinal) && entry.Command != "video.volume" && entry.Command != "app.exit")
            {
                PublishInformation("operation", "operation:" + entry.Command, entry.Code == "ok" ? "操作完成" : "需要留意", entry.Message);
            }
            UpdateSummary(); ResizeAppearance(false);
        });
    }

    private void SampleStatus()
    {
        UpdateLyricsTimeline();
        var system = systemPerformance.Sample();
        SampleProcess();
        process.Refresh();
        PerformanceText.Text = $"整机 CPU  {(system.CpuPercent is double systemCpu ? systemCpu.ToString("F1") + "%" : "采样中")}   系统内存  {system.MemoryPercent:F0}%\n物理内存  {system.UsedBytes / 1073741824d:F1} / {system.TotalBytes / 1073741824d:F1} GB";
        var focus = foreground?.Snapshot();
        FocusText.Text = focus?.IntentionalForeground == true ? "桌面输入窗口正在前台" : focus?.OverlayForeground == true ? "警告：工具获得前台" : $"前台激活记录  {focus?.OverlayActivations ?? 0} 次";
        FocusText.Foreground = focus is { OverlayForeground: true, IntentionalForeground: false } ? Brushes.OrangeRed : (Brush)FindResource("Muted");
        SampleHud();
        if (CapsuleUsesHud) UpdateSummary();
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    { if (e.ChangedButton == MouseButton.Left) { try { DragMove(); } catch (InvalidOperationException) { } e.Handled = true; } }
    private void RestorePosition()
    {
        double left = double.IsFinite(preferences.Left) ? preferences.Left : 36;
        double top = double.IsFinite(preferences.Top) ? preferences.Top : 80;
        Left = Math.Clamp(left, SystemParameters.VirtualScreenLeft, Math.Max(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width));
        double visibleHeight = IsLoaded ? Math.Max(80, ActualHeight) : 80;
        Top = Math.Clamp(top, SystemParameters.VirtualScreenTop, Math.Max(SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - visibleHeight));
    }
    private void SavePosition() { if (editingLayout || widgetResizeEditing || miniHudActive || UnifiedOwnsShell || resizingAppearance) return; preferences.Left = Left; preferences.Top = Top; preferences.Save(); }
    private void Cleanup()
    {
        if (lifetime.IsCancellationRequested) return;
        artworkRequest?.Cancel(); hudMorph?.Finish(); ambientTimer.Stop(); CleanupCapsuleProgress(); CleanupMailCodes(); CleanupTeamStreaks(); CleanupPlayerStats(); CleanupCopilot(); CleanupRadar(); CleanupInformation(); CleanupWindowVisuals(); FlushPulseDraft(); timer.Stop(); saveTimer.Stop(); pulseSaveTimer.Stop(); lifetime.Cancel(); webWindow?.Close(); CleanupFileDiagnostics(); clashRequest?.Cancel(); flClash.Dispose(); StopMotion(); CleanupLyrics(); CleanupNotificationsAndTray();
        router.Completed -= ActivityCompleted; media.Changed -= MediaChanged;
        media.Dispose(); Video.Close(); foreground?.Dispose();
        Native.UnregisterHotKey(handle, 1); Native.UnregisterHotKey(handle, 2); Native.UnregisterHotKey(handle, 3); process.Dispose();
    }
}
