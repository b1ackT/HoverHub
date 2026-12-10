using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly GhostRadar radar = new();
    private RadarWindow? radarWindow;
    private OverlayWheelHook? radarWheel;
    private void ZoomGhost(int delta)
    {
        preferences.RadarMapRadius = Math.Clamp(preferences.RadarMapRadius * Math.Pow(1.2, -delta / 120d), .02, 1);
        ApplyRadarVisuals(); UpdateRadarControls(); QueueInformationSave();
    }
    private readonly DispatcherTimer radarTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private DateTimeOffset radarReplayStart, radarFrameTime, radarSoundTime;
    private bool radarPlaying;
    private int radarStep = -1;
    private readonly MediaPlayer radarAudio = new();
    private string radarDiagnostics = "尚未探查 8111；实时敌方标记和击杀来源未验证，当前仅模拟。";
    private bool syncingRadar;
    private bool radarPositionEditing;
    private RadarOptions RadarOptions => new(preferences.RadarGhostSeconds, preferences.RadarNearEnter, preferences.RadarNearExit);
    private void InitializeRadar()
    {
        preferences.RadarOwnOverlay=false;
        if (!double.IsFinite(preferences.RadarMapRadius) || preferences.RadarMapRadius is < .02 or > 1) preferences.RadarMapRadius = .5;
        if (!double.IsFinite(preferences.RadarSize) || preferences.RadarSize is < 160 or > 800) preferences.RadarSize = 220;
        if (!double.IsFinite(preferences.RadarOpacity) || preferences.RadarOpacity is < 20 or > 100) preferences.RadarOpacity = 80;
        if (!double.IsFinite(preferences.RadarGhostSeconds) || preferences.RadarGhostSeconds is < 0 or > 60) preferences.RadarGhostSeconds = 8;
        if (!double.IsFinite(preferences.RadarNearEnter) || preferences.RadarNearEnter is < .05 or > 1) preferences.RadarNearEnter = .35;
        if (!double.IsFinite(preferences.RadarNearExit) || preferences.RadarNearExit <= preferences.RadarNearEnter || preferences.RadarNearExit > 1.5) preferences.RadarNearExit = Math.Min(1.5, preferences.RadarNearEnter + .1);
        if (!double.IsFinite(preferences.RadarVolume) || preferences.RadarVolume is < 0 or > 100) preferences.RadarVolume = 25;
        if (!double.IsFinite(preferences.RadarLeft)) preferences.RadarLeft = -1;
        if (!double.IsFinite(preferences.RadarTop)) preferences.RadarTop = -1;
        if (preferences.RadarLeft >= 0 && preferences.RadarTop >= 0) preferences.RadarPositionCustom = true;
        InitializeDogtags();
        InitializeMinimap();
        InitializeWarThunder();
        radarTimer.Tick += (_, _) => TickRadar();
        UpdateRadarControls();
    }
    private void StartRadarReplay()
    {
        StopWarThunder();
        radarAudio.Stop(); radar.Clear(); radarReplayStart = DateTimeOffset.UtcNow; radarStep = -1; radarPlaying = true;
        EnsureRadarWindow();
        radarWindow!.Title = "HoverHub · 战雷雷达（模拟）";
        ApplyRadarVisuals(); TickRadar(); radarTimer.Start();
    }
    private void ApplyRadarVisuals()
    {
        if (radarWindow == null) return;
        radarWindow.Width = preferences.RadarSize*(visualGhostSettings.Enabled ? 2 : 1); radarWindow.Height=preferences.RadarSize;
        radarWindow.Surface.ShowVisual=visualGhostSettings.Enabled;
        radarWindow.Opacity = 1;
        radarWindow.Surface.BackgroundAlpha=preferences.WindowOpacityPercent/100*preferences.RadarOpacity/100;
        radarWindow.Surface.MapRadius = preferences.RadarMapRadius;
        radarWindow.Surface.Corners = preferences.CornerPercent;
        var work = preferences.RadarPositionCustom
            ? new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
            : SystemParameters.WorkArea;
        if(overlayEditing!="ghost"&&!preferences.OverlayPositions.ContainsKey("ghost")){
        radarWindow.Left = Math.Clamp(preferences.RadarPositionCustom ? preferences.RadarLeft : work.Left + 20, work.Left, Math.Max(work.Left, work.Right - radarWindow.Width));
        radarWindow.Top = Math.Clamp(preferences.RadarPositionCustom ? preferences.RadarTop : work.Bottom - preferences.RadarSize - 20, work.Top, Math.Max(work.Top, work.Bottom - preferences.RadarSize));}
        ApplyOverlayPosition(radarWindow,"ghost");
        radarWindow.Surface.InvalidateVisual();
    }
    private void TickRadar()
    {
        if (!radarPlaying || closing) return;
        if (radarPositionEditing) return;
        if (!IsVisible || editingLayout || preferences.Module!="warthunder") { radarWindow?.Hide(); return; }
        var now = DateTimeOffset.UtcNow; int step = (int)(now - radarReplayStart).TotalSeconds;
        if (step >= 24) { radarTimer.Stop(); radarPlaying = false; radarWindow?.Hide(); return; }
        if (step != radarStep)
        {
            radarStep = step; bool connected = step is not (14 or 15);
            var targets = new List<RadarObservation>();
            if (step < 4 || step is >= 9 and < 13 || step >= 16) targets.Add(new("demo-alpha", .45, -.35, true));
            if (step is >= 2 and < 11) targets.Add(new("demo-bravo", step < 5 ? -.6 : -.2, .15, true));
            RadarKill[] kills = step is >= 6 and <= 7 ? [new("demo-kill-1", "模拟载具 Alpha", true)] : step == 12 ? [new("demo-kill-2", "模拟载具 Bravo", true)] : [];
            var frame = new RadarFrame(now, "demo-map-sortie", connected, targets.ToArray(), kills, step == 0);
            var events = radar.Apply(frame, RadarOptions); if (connected) radarFrameTime = now;
            foreach (var item in events.Where(x => x.Kind == "kill"))
            {
                PublishInformation("radar-demo", "radar:simulation", "模拟 KILL +1", $"{item.Target} · STREAK ×{radar.Streak}", new("basic", 3));
                string sound = radar.Streak >= 2 ? preferences.RadarStreakSound : preferences.RadarKillSound;
                if (!preferences.InformationQuiet && sound.Length > 0 && File.Exists(sound) && now - radarSoundTime > TimeSpan.FromSeconds(1))
                { radarSoundTime = now; radarAudio.Stop(); radarAudio.Open(new Uri(sound)); radarAudio.Volume = preferences.RadarVolume / 100; radarAudio.Play(); }
            }
        }
        if (radarWindow != null)
        {
            if (!radarWindow.IsVisible) radarWindow.Show();
            radarWindow.Surface.Model = radar; radarWindow.Surface.Options = RadarOptions; radarWindow.Surface.Now = radar.Connected ? now : radarFrameTime;
            radarWindow.Surface.Animate = preferences.Animations; radarWindow.Surface.InvalidateVisual();
        }
    }
    private void StopRadarReplay() { StopWarThunder(); radarPlaying = false; radarTimer.Stop(); radarWindow?.Hide(); radarAudio.Stop(); }
    private void CleanupRadar() { StopRadarReplay();CleanupWarThunderChat();CleanupVisualGhost(); CleanupMinimap(); radarWheel?.Dispose(); radarWindow?.Close(); radarAudio.Close(); warThunder.Dispose(); }
    private void RegisterRadarCommands()
    {
        RegisterWarThunderCommands();
        RegisterVisualGhostCommands();
        RegisterMinimapCommands();
        RegisterDogtagCommands();
        router.Register("radar.status", "读取模拟雷达、相对坐标与诊断", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "雷达状态", new
        { mode = warThunderEnabled ? (warThunderTestDrive ? "live_test_drive" : "live_own_telemetry") : radarPlaying ? "simulation" : "stopped", live = warThunderEnabled, snapshot = warThunderSnapshot, playing = radarPlaying, step = radarStep, connected = warThunderEnabled ? warThunderSnapshot?.Connected == true : radar.Connected, visible = radarWindow?.IsVisible ?? false, position = new { left = radarWindow is {} rw && double.IsFinite(rw.Left)?(double?)rw.Left:null, top = radarWindow is {} rh && double.IsFinite(rh.Top)?(double?)rh.Top:null, custom = preferences.RadarPositionCustom, editing = radarPositionEditing },
            mapMarkers = WarThunderMapMarkers.Read(warThunderEnabled ? warThunderSnapshot : null), contacts = radar.Contacts, kills = radar.Kills, streak = radar.Streak, streakConfirmed = radar.StreakConfirmed, options = RadarOptions,
            liveKillCapability = warThunderTestDrive && preferences.WarThunderPlayerName.Length > 0 ? "calibrated_chinese_exact_player" : "unverified_disabled",
            liveEnemyCapability = warThunderTestDrive ? "current_test_drive_red_calibrated" : "unverified_disabled", testDrive = warThunderTestDrive, testDriveNearAlerts = warThunderNearAlerts, mapRadius = preferences.RadarMapRadius, size = preferences.RadarSize, ownOverlay = preferences.RadarOwnOverlay, profileNote = warThunderProfileNote, refresh = new { targetPositionHz = preferences.LowPerformanceHud ? 4 : 10, actualPositionHz = WarThunderPositionHz, lastReadMs = warThunderLastReadMs, animationTargetFps = HudMotion ? 60 : 0, metadataTargetHz = 2, renderedFrames = radarWindow?.Surface.DrawCount ?? 0 }, diagnostics = radarDiagnostics }), ct));
        router.Register("radar.demo", "开始 24 秒模拟回放（不连接游戏）", (r, ct) => OnUi(r, () => { StartRadarReplay(); return CommandResult.Ok(r, "模拟回放已开始：新接触、Ghost、重现、近距、击杀、断线恢复。"); }, ct));
        router.Register("radar.stop", "停止实时读取或模拟雷达", (r, ct) => OnUi(r, () => { StopRadarReplay(); return CommandResult.Ok(r, "雷达已收起。"); }, ct));
        router.Register("radar.reset", "手动重置模拟连杀", (r, ct) => OnUi(r, () => { radar.ResetStreak(); return CommandResult.Ok(r, "连杀已手动重置。"); }, ct));
        router.Register("radar.configure", "设置模拟 HUD 尺寸、透明度、Ghost、相对警戒阈值及自选音效", (r, ct) => OnUi(r, () =>
        {
            if (r.String("ownOverlay") is string ownValue && ownValue is not ("on" or "off")) return CommandResult.Fail(r,"invalid_arguments","ownOverlay 为 on/off。");
            var ranges = new Dictionary<string, (double Low, double High)> { ["mapRadius"] = (.02, 1), ["size"] = (160, 800), ["opacity"] = (20, 100), ["ghost"] = (0, 60), ["near"] = (.05, 1), ["exit"] = (.06, 1.5), ["volume"] = (0, 100), ["left"] = (-20000, 20000), ["top"] = (-20000, 20000) };
            var values = new Dictionary<string, double>();
            foreach (var (key, range) in ranges)
                if (r.String(key) != null) { if (!TryNumber(r, key, out double value) || value < range.Low || value > range.High) return CommandResult.Fail(r, "invalid_arguments", key + " 超出范围。"); values[key] = value; }
            double enter = values.GetValueOrDefault("near", preferences.RadarNearEnter), exit = values.GetValueOrDefault("exit", preferences.RadarNearExit);
            if (exit <= enter) return CommandResult.Fail(r, "invalid_arguments", "退出阈值必须大于进入阈值（相对半径，无米数）。");
            foreach (string key in new[] { "killSound", "streakSound" })
                if (r.String(key) is { Length: > 0 } sound && (!Path.IsPathFullyQualified(sound) || !File.Exists(sound) || !new[] { ".wav", ".mp3", ".wma" }.Contains(Path.GetExtension(sound), StringComparer.OrdinalIgnoreCase))) return CommandResult.Fail(r, "invalid_arguments", "音效须为已有本地 WAV/MP3/WMA 完整路径；空字符串静音。");
            if (r.String("ownOverlay") is string ownOverlay) preferences.RadarOwnOverlay = ownOverlay == "on";
            preferences.RadarMapRadius = values.GetValueOrDefault("mapRadius", preferences.RadarMapRadius);
            preferences.RadarSize = values.GetValueOrDefault("size", preferences.RadarSize); preferences.RadarOpacity = values.GetValueOrDefault("opacity", preferences.RadarOpacity);
            preferences.RadarGhostSeconds = values.GetValueOrDefault("ghost", preferences.RadarGhostSeconds); preferences.RadarNearEnter = enter; preferences.RadarNearExit = exit;
            if (values.ContainsKey("left") || values.ContainsKey("top")) preferences.RadarPositionCustom = true;
            preferences.RadarVolume = values.GetValueOrDefault("volume", preferences.RadarVolume); preferences.RadarLeft = values.GetValueOrDefault("left", preferences.RadarLeft); preferences.RadarTop = values.GetValueOrDefault("top", preferences.RadarTop);
            if (r.String("killSound") is string killSound) preferences.RadarKillSound = killSound;
            if (r.String("streakSound") is string streakSound) preferences.RadarStreakSound = streakSound;
            preferences.Save(); ApplyRadarVisuals(); UpdateRadarControls(); if (warThunderEnabled) RenderWarThunder(); return CommandResult.Ok(r, "雷达设置已保存。");
        }, ct));
        router.Register("radar.diagnose", "仅探查本机 8111 JSON 字段，不启用实时雷达", async (r, ct) =>
        {
            using var probe = new WarThunderClient(); var snapshot = await probe.PollAsync(ct);
            return await OnUi(r, () =>
            {
                radarDiagnostics = DescribeWarThunder(snapshot); RadarDiagnosticText.Text = radarDiagnostics;
                return CommandResult.Ok(r, "8111 字段与实时能力探查完成。", snapshot);
            }, ct);
        });
    }
    private void UpdateRadarControls()
    {
        if (RadarSizeSlider == null) return; syncingRadar = true;
        RadarRangeSlider.Value = preferences.RadarMapRadius; RadarOwnOverlayCheck.IsChecked = preferences.RadarOwnOverlay;
        RadarSizeSlider.Value = preferences.RadarSize; RadarOpacitySlider.Value = preferences.RadarOpacity; RadarGhostSlider.Value = preferences.RadarGhostSeconds;
        RadarOptionsLabel.Text = $"尺寸 {preferences.RadarSize:F0} · 网格不透明度 {preferences.RadarOpacity:F0}% · Ghost {preferences.RadarGhostSeconds:F0}s · 范围 {preferences.RadarMapRadius:P0}";
        RadarLeftInput.Text = (radarWindow?.Left ?? preferences.RadarLeft).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        RadarTopInput.Text = (radarWindow?.Top ?? preferences.RadarTop).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        RadarPositionEditButton.Content = radarPositionEditing ? "完成定位" : "拖动定位";
        syncingRadar = false;
    }
    private void RadarSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (syncingRadar || !informationReady || !IsLoaded) return;
        preferences.RadarMapRadius = RadarRangeSlider.Value;
        preferences.RadarSize = RadarSizeSlider.Value; preferences.RadarOpacity = RadarOpacitySlider.Value; preferences.RadarGhostSeconds = RadarGhostSlider.Value;
        UpdateRadarControls(); ApplyRadarVisuals(); QueueInformationSave();
    }
    private void RadarOwnOverlayChanged(object sender, RoutedEventArgs e)
    {
        if (syncingRadar || !informationReady || !IsLoaded) return;
        preferences.RadarOwnOverlay = RadarOwnOverlayCheck.IsChecked == true;
        preferences.Save(); if (warThunderEnabled) RenderWarThunder();
    }
    private async void RadarSoundClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        var picker = new Microsoft.Win32.OpenFileDialog { Title = "选择本机音效（模拟／已核对试驾）", Filter = "音频|*.wav;*.mp3;*.wma", CheckFileExists = true };
        if (picker.ShowDialog() == true) await ExecuteAsync("radar.configure", new Dictionary<string, string> { [key] = picker.FileName });
    }
}
