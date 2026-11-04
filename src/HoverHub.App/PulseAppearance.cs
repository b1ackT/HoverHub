using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private bool pulseControlsReady, updatingPulseControls;
    private readonly DispatcherTimer pulseSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private PulseStyle CurrentPulseStyle => preferences.NotificationPulse ?? PulseStyle.Default;
    private readonly List<ScreenPulseWindow> screenPulses = [];
    private sealed record PulseChoice(string Id, string Label);
    private double PulseCycleMs => preferences.UsePulseLapTiming ? preferences.PulseSecondsPerLap * 1000 : CurrentPulseStyle.DurationMs / CurrentPulseStyle.Laps;

    private void InitializePulse()
    {
        notificationPulseTimer.Tick+=(_,_)=>RenderNotificationPulse();
        if (preferences.NotificationPulse?.IsValid != true) preferences.NotificationPulse = PulseStyle.Default;
        if (preferences.PulsePattern is not ("orbit" or "top-down" or "bottom-up")) preferences.PulsePattern = "orbit";
        if (!double.IsFinite(preferences.PulseSecondsPerLap) || preferences.PulseSecondsPerLap is < .5 or > 8) preferences.PulseSecondsPerLap = 1.2;
        pulseSaveTimer.Tick += async (_, _) =>
        {
            pulseSaveTimer.Stop();
            await ExecuteAsync("ui.pulse.style", PulseArguments(ReadPulseControls()));
        };
        pulseControlsReady = true; RefreshPulseControls();
    }

    private void RegisterPulseCommands()
    {
        router.Register("ui.pulse.style", "自定义流光颜色、亮度、线宽、时长、长度、圈数与开关", (r, ct) => OnUi(r, () =>
        {
            var previous = CurrentPulseStyle;
            double Read(string key, double fallback) => !r.Arguments.TryGetProperty(key, out _) ? fallback : TryNumber(r, key, out double value) ? value : double.NaN;
            string color = r.Arguments.TryGetProperty("color", out _) ? r.String("color") ?? "" : previous.Color;
            string? enabled = r.Arguments.TryGetProperty("enabled", out _) ? r.String("enabled") ?? "" : null;
            double laps = Read("laps", previous.Laps);
            if (enabled is not (null or "on" or "off") || !double.IsFinite(laps) || laps < 1 || laps > 20 || laps != Math.Truncate(laps)) return InvalidPulseStyle(r);
            string pattern = r.String("pattern") ?? preferences.PulsePattern;
            string timing = r.String("timing") ?? (r.Arguments.TryGetProperty("duration", out _) ? "duration" : preferences.UsePulseLapTiming ? "laps" : "duration");
            string screen = r.String("screen") ?? (preferences.ScreenEdgePulse ? "on" : "off");
            double seconds = Read("lapSeconds", preferences.PulseSecondsPerLap);
            if (pattern is not ("orbit" or "top-down" or "bottom-up") || timing is not ("laps" or "duration") || screen is not ("on" or "off") || !double.IsFinite(seconds) || seconds is < .5 or > 8) return InvalidPulseStyle(r);
            var style = new PulseStyle(color.ToUpperInvariant(), Read("brightness", previous.Brightness), Read("width", previous.Width),
                Read("duration", previous.DurationMs), Read("trail", previous.TrailPercent), (int)laps, enabled == null ? previous.Enabled : enabled == "on");
            if (!style.IsValid) return InvalidPulseStyle(r);
            preferences.PulsePattern = pattern; preferences.UsePulseLapTiming = timing == "laps"; preferences.ScreenEdgePulse = screen == "on"; preferences.PulseSecondsPerLap = seconds;
            ApplyPulseStyle(style); return CommandResult.Ok(r, "流光样式已保存；按完整圈数／趟数结束。", style);
        }, ct));
        router.Register("ui.pulse.reset", "恢复默认流光样式", (r, ct) => OnUi(r, () =>
        { preferences.UsePulseLapTiming = true; preferences.PulseSecondsPerLap = 1.2; preferences.PulsePattern = "orbit"; preferences.ScreenEdgePulse = false; ApplyPulseStyle(PulseStyle.Default); return CommandResult.Ok(r, "已恢复默认流光样式。", CurrentPulseStyle); }, ct));
        router.Register("ui.pulse", "测试当前流光，不发送系统通知", (r, ct) => OnUi(r, () =>
        {
            FlushPulseDraft();
            if (!MotionEnabled) return CommandResult.Fail(r, "motion_disabled", "请先开启动效；系统关闭动画时也无法预览。");
            if (!IsVisible) return CommandResult.Fail(r, "overlay_hidden", "请先显示面板，再测试流光。");
            unreadActivity = true; UpdateSummary(); PulseEdge(true);
            return CommandResult.Ok(r, "正在测试流光；这只是预览，没有发送系统通知。");
        }, ct));
    }

    private static CommandResult InvalidPulseStyle(CommandRequest r) => CommandResult.Fail(r, "invalid_arguments",
        "color 为 #RRGGBB；brightness 10–100；width 1–8；duration 500–8000 ms；trail 5–60；laps 整数 1–20；timing laps/duration；lapSeconds 0.5–8；pattern orbit/top-down/bottom-up；screen、enabled 为 on/off。");

    private void ApplyPulseStyle(PulseStyle style)
    {
        pulseSaveTimer.Stop(); StopPulse(); preferences.NotificationPulse = style; preferences.Save();
        RefreshPulseControls(); UpdateWindowShape();
    }
    private PulseStyle ReadPulseControls() => new($"#{(int)PulseRed.Value:X2}{(int)PulseGreen.Value:X2}{(int)PulseBlue.Value:X2}",
        PulseBrightness.Value, PulseWidth.Value, preferences.UsePulseLapTiming ? CurrentPulseStyle.DurationMs : PulseDuration.Value, PulseTrail.Value, (int)PulseLaps.Value, CurrentPulseStyle.Enabled);
    private object PulseArguments(PulseStyle style) => new
    {
        color = style.Color, brightness = style.Brightness.ToString(CultureInfo.InvariantCulture), width = style.Width.ToString(CultureInfo.InvariantCulture),
        duration = style.DurationMs.ToString(CultureInfo.InvariantCulture), trail = style.TrailPercent.ToString(CultureInfo.InvariantCulture), laps = style.Laps.ToString(CultureInfo.InvariantCulture), timing = preferences.UsePulseLapTiming ? "laps" : "duration", lapSeconds = preferences.PulseSecondsPerLap.ToString(CultureInfo.InvariantCulture)
    };
    private void RefreshPulseControls()
    {
        updatingPulseControls = true;
        try
        {
            var style = CurrentPulseStyle;
            var color = (Color)ColorConverter.ConvertFromString(style.Color);
            PulseRed.Value = color.R; PulseGreen.Value = color.G; PulseBlue.Value = color.B;
            PulseBrightness.Value = style.Brightness; PulseWidth.Value = style.Width; PulseDuration.Value = preferences.UsePulseLapTiming ? preferences.PulseSecondsPerLap * 1000 : style.DurationMs;
            PulseTrail.Value = style.TrailPercent; PulseLaps.Value = style.Laps;
            if (PulsePatternSelector.ItemsSource == null) PulsePatternSelector.ItemsSource = new[] { new PulseChoice("orbit", "沿边绕圈"), new PulseChoice("top-down", "两侧 · 顶端向下"), new PulseChoice("bottom-up", "两侧 · 底端向上") };
            PulsePatternSelector.SelectedValue = preferences.PulsePattern;
            PulseLapButton.Content = preferences.UsePulseLapTiming ? "完整圈数优先：开启" : "总时长模式（仍走完圈数）";
            ScreenPulseButton.Content = preferences.ScreenEdgePulse ? "联动屏幕边缘：开启" : "联动屏幕边缘：关闭";
            UpdatePulseControlLabels(); UpdatePulseButtons();
        }
        finally { updatingPulseControls = false; }
    }
    private void UpdatePulseControlLabels()
    {
        var style = ReadPulseControls();
        PulseColorLabel.Text = style.Color; PulseColorSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(style.Color));
        PulseBrightnessLabel.Text = $"亮度  {style.Brightness:F0}%";
        PulseWidthLabel.Text = $"线宽  {style.Width:F0} DIP";
        PulseDurationLabel.Text = $"{(preferences.UsePulseLapTiming ? "每圈 / 每趟" : "总时长")}  {PulseDuration.Value / 1000:F1} 秒";
        PulseTrailLabel.Text = $"流光长度  {style.TrailPercent:F0}%";
        PulseLapsLabel.Text = $"完整圈数 / 趟数  {style.Laps} · 合计 {(preferences.UsePulseLapTiming ? preferences.PulseSecondsPerLap * style.Laps : style.DurationMs / 1000):F1} 秒";
    }
    private void UpdatePulseButtons()
    {
        if (!pulseControlsReady) return;
        PulseToggleButton.Content = CurrentPulseStyle.Enabled ? "开启" : "关闭";
        PulseTestButton.IsEnabled = MotionEnabled;
        PulseHelpText.Text = MotionEnabled ? "测试播放一次，自动提示关闭时也可预览。" : "先开启动效才能测试；也会遵循系统动画设置。";
    }
    private void PulseControlChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!pulseControlsReady || updatingPulseControls || closing) return;
        if (sender == PulseDuration && preferences.UsePulseLapTiming) preferences.PulseSecondsPerLap = PulseDuration.Value / 1000;
        UpdatePulseControlLabels(); pulseSaveTimer.Stop(); pulseSaveTimer.Start();
    }
    private void FlushPulseDraft()
    {
        if (pulseSaveTimer.IsEnabled) ApplyPulseStyle(ReadPulseControls());
    }
    private void PulseColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string color }) return;
        FlushPulseDraft(); _ = ExecuteAsync("ui.pulse.style", new { color });
    }
    private async void PulseToggleClick(object sender, RoutedEventArgs e)
    {
        FlushPulseDraft(); await ExecuteAsync("ui.pulse.style", new { enabled = CurrentPulseStyle.Enabled ? "off" : "on" });
    }
    private void PulseSectionChanged(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(() => ResizeAppearance(false));

    private void UpdatePulseGeometry(double radius)
    {
        double inset = (CurrentPulseStyle.Width + 4) / 2 + 1;
        var geometry = PulseRendering.Geometry(ActualWidth, ActualHeight, radius, inset, preferences.PulsePattern);
        PulseTrack.Data = geometry; PulseHalo.Data = geometry; PulsePath.Data = geometry;
    }
    private void PulseEdge(bool preview = false)
    {
        if (!MotionEnabled || !IsVisible || !preview && (!CurrentPulseStyle.Enabled || editingLayout)) return;
        long now = Environment.TickCount64;
        if (!preview && (PulsePath.Visibility == Visibility.Visible || screenPulses.Count > 0 || now - lastPulse < 300)) return;
        StopPulse(); pulsePreviewing=preview; lastPulse = now;
        var style = CurrentPulseStyle;
        UpdateWindowShape();
        PulseLayer.Visibility = Visibility.Visible; PulsePath.Visibility = Visibility.Visible;
        if (preferences.ScreenEdgePulse)
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var window = new ScreenPulseWindow(screen.Bounds, style, preferences.PulsePattern, PulseCycleMs, preferences.CornerPercent, preferences.WindowOpacityPercent);
                nint tracked = 0;
                window.SourceInitialized += (_, _) => { tracked = new System.Windows.Interop.WindowInteropHelper(window).Handle; foreground?.Track(tracked); };
                screenPulses.Add(window); window.Closed += (_, _) => { screenPulses.Remove(window); foreground?.Untrack(tracked); }; window.Show();
            }
        PulseRendering.Start(PulseTrack, PulseHalo, PulsePath, ActualWidth, ActualHeight, CurrentCornerRadius, style, preferences.PulsePattern, PulseCycleMs, CompleteMainPulse);
    }
    private void StopPulse()
    {
        notificationPulseTimer.Stop(); notificationPulseActive=false; notificationPulseNotice=null; notificationPulseRemaining=0;
        CompleteMainPulse();
        foreach (var window in screenPulses.ToArray()) window.Close();
    }
    private void CompleteMainPulse()
    {
        pulsePreviewing=false;
        PulseHalo.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        PulsePath.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        PulsePath.Visibility = Visibility.Collapsed; PulseLayer.Visibility = Visibility.Collapsed;
    }
    private async void PulseLapClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.pulse.style", new { timing = preferences.UsePulseLapTiming ? "duration" : "laps" });
    private async void ScreenPulseClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.pulse.style", new { screen = preferences.ScreenEdgePulse ? "off" : "on" });
    private async void PulsePatternChanged(object sender, SelectionChangedEventArgs e)
    { if (!updatingPulseControls && pulseControlsReady && PulsePatternSelector.SelectedItem is PulseChoice choice) await ExecuteAsync("ui.pulse.style", new { pattern = choice.Id }); }
}
