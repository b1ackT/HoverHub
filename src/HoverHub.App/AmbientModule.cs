using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly AmbientInteraction ambient = new();
    private readonly DispatcherTimer ambientTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private string ambientContext = "auto", ambientForegroundName = "";
    private DateTimeOffset availableUntil, nextForegroundCheck;
    private bool ambientFocused, ambientPointerFree;
    private readonly Queue<(DateTimeOffset Time, uint Stamp)> inputSamples = new();
    private uint lastInputStamp;
    private bool syncingAmbient;
    [StructLayout(LayoutKind.Sequential)] private struct InputStamp { public uint Size, Time; }
    [StructLayout(LayoutKind.Sequential)] private struct CursorPoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref InputStamp input);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out CursorPoint point);
    [DllImport("user32.dll")] private static extern bool GetClipCursor(out Native.Rect rect);
    private AmbientOptions AmbientOptions => new(preferences.AmbientEnabled, preferences.AmbientAfterglow, preferences.AmbientDefer, preferences.AmbientDwellMs, preferences.AmbientMaximumDelaySeconds);
    private InformationEntry[] AmbientPending => information.History.Where(x => x.Unread && x.Level != "ignore").ToArray();
    private void InitializeAmbient()
    {
        preferences.AmbientDwellMs = Math.Clamp(preferences.AmbientDwellMs, 200, 1000);
        preferences.AmbientMaximumDelaySeconds = Math.Clamp(preferences.AmbientMaximumDelaySeconds, 0, 3600);
        if (preferences.AmbientEdge is not ("left" or "right")) preferences.AmbientEdge = "right";
        if (!new PulseStyle(Color: preferences.AmbientColor).IsValid) preferences.AmbientColor = "#71D7BE";
        if (!double.IsFinite(preferences.AmbientBrightness)) preferences.AmbientBrightness = 20;
        preferences.AmbientBrightness = Math.Clamp(preferences.AmbientBrightness, 1, 50);
        preferences.AmbientGameProcesses ??= ["aces"];
        ambientTimer.Tick += (_, _) => TickAmbient();
        if (preferences.AmbientEnabled) ambientTimer.Start(); UpdateAmbientControls();
    }
    private void TickAmbient()
    {
        if (closing || !informationReady || !IsLoaded) return;
        var now = DateTimeOffset.UtcNow;
        if (!preferences.AmbientEnabled) { RefreshUnifiedHud(); return; }
        if (preferences.InformationQuiet) { RefreshUnifiedHud(); return; }
        if (now >= nextForegroundCheck)
        {
            nextForegroundCheck = now.AddSeconds(1); ambientForegroundName = "";
            try { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid); using var foregroundProcess = Process.GetProcessById((int)pid); ambientForegroundName = foregroundProcess.ProcessName; }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        ambientFocused = ambientContext == "focus" || ambientContext == "auto" && preferences.AmbientGameProcesses.Contains(ambientForegroundName, StringComparer.OrdinalIgnoreCase);
        bool trusted = availableUntil > now || !ambientFocused;
        GetCursorPos(out var cursor);
        var screen = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        int edge = preferences.AmbientEdge == "left" ? screen.Left : screen.Right;
        double distance = Math.Abs(cursor.X - edge), middle = screen.Top + screen.Height / 2d;
        bool inBand = Math.Abs(cursor.Y - middle) < 100 && cursor.X >= screen.Left && cursor.X < screen.Right && cursor.Y >= screen.Top && cursor.Y < screen.Bottom;
        bool clipped = !GetClipCursor(out var clip) || clip.Width < System.Windows.Forms.SystemInformation.VirtualScreen.Width || clip.Height < System.Windows.Forms.SystemInformation.VirtualScreen.Height;
        ambientPointerFree = preferences.AmbientFreePointer && !clipped;
        bool over = capsulePointerInside;
        var input = new InputStamp { Size = (uint)Marshal.SizeOf<InputStamp>() };
        if (GetLastInputInfo(ref input) && input.Time != lastInputStamp) { inputSamples.Enqueue((now, input.Time)); lastInputStamp = input.Time; }
        while (inputSamples.TryPeek(out var sample) && now - sample.Time > TimeSpan.FromMilliseconds(850)) inputSamples.Dequeue();
        bool busy = ambientFocused && inputSamples.Count >= 4 && !(inBand && distance < 100) && !over;
        var pending = AmbientPending; long revision = information.Revision;
        var stage = ambient.Tick(AmbientOptions, new(now, pending.Length, revision, IsVisible && !editingLayout, ambientFocused, trusted, busy, ambientPointerFree, inBand && distance <= 80, inBand && distance <= 22, over));
        RefreshUnifiedHud();
    }

    private void UpdateAmbientControls()
    {
        if (AmbientEnableButton == null) return;
        syncingAmbient = true;
        AmbientEnableButton.Content = preferences.AmbientEnabled ? "环境交互：开启" : "环境交互：关闭";
        AmbientPointerButton.Content = preferences.AmbientFreePointer ? "靠近触发：开启（锁鼠时自动停用）" : "靠近触发：关闭（使用快捷入口）";
        AmbientGlowButton.Content = preferences.AmbientAfterglow ? "未读余辉：开启" : "未读余辉：关闭";
        AmbientPrivacyButton.Content = preferences.AmbientPrivacy ? "摘要隐私：开启" : "摘要隐私：关闭";
        AmbientDeferButton.Content = preferences.AmbientDefer ? "专注延迟：开启" : "专注延迟：关闭";
        AmbientQuietButton.Content = preferences.InformationQuiet ? "全局免打扰：开启" : "全局免打扰：关闭";
        AmbientEdgeButton.Content = preferences.AmbientEdge == "right" ? "停靠：右侧" : "停靠：左侧";
        AmbientDwellSlider.Value = preferences.AmbientDwellMs; AmbientBrightnessSlider.Value = preferences.AmbientBrightness;
        AmbientDelaySlider.Value = preferences.AmbientMaximumDelaySeconds;
        AmbientOptionsLabel.Text = $"停留 {preferences.AmbientDwellMs}ms · 余辉 {preferences.AmbientBrightness:F0}% · {(preferences.AmbientMaximumDelaySeconds == 0 ? "等待可信空档" : "最长静默 " + preferences.AmbientMaximumDelaySeconds + " 秒（仅边缘提示）")}";
        syncingAmbient = false;
    }
    private void RegisterAmbientCommands()
    {
        router.Register("ambient.status", "环境呈现与独立未读状态", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "环境状态", new
        { enabled = preferences.AmbientEnabled, stage = ambient.Stage.ToString(), pinned = ambient.Pinned, deferred = ambient.Deferred,
            pending = AmbientPending.Sum(x => x.Count), groups = AmbientPending.GroupBy(x => x.Source).Select(x => new { source = x.Key, count = x.Sum(e => e.Count) }),
            context = ambientContext, focused = ambientFocused, availableUntil, pointerFree = ambientPointerFree,
            options = AmbientOptions, edge = preferences.AmbientEdge, privacy = preferences.AmbientPrivacy, quiet = preferences.InformationQuiet }), ct));
        router.Register("ambient.configure", "设置环境交互；所有项目可选", (r, ct) => OnUi(r, () =>
        {
            foreach (string key in new[] { "enabled", "pointer", "glow", "defer", "privacy", "quiet" })
                if (r.String(key) is string value && value is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", key + " 为 on/off。");
            if (r.String("edge") is string edge && edge is not ("left" or "right")) return CommandResult.Fail(r, "invalid_arguments", "edge 为 left/right。");
            if (r.String("dwell") != null && (!TryNumber(r, "dwell", out double dwell) || dwell != Math.Truncate(dwell) || dwell is < 200 or > 1000)) return CommandResult.Fail(r, "invalid_arguments", "dwell 为 200–1000 毫秒。");
            if (r.String("delay") != null && (!TryNumber(r, "delay", out double delay) || delay != Math.Truncate(delay) || delay is < 0 or > 3600)) return CommandResult.Fail(r, "invalid_arguments", "delay 为 0–3600 秒，0 表示一直等待可信空档。");
            if (r.String("brightness") != null && (!TryNumber(r, "brightness", out double brightness) || brightness is < 1 or > 50)) return CommandResult.Fail(r, "invalid_arguments", "brightness 为 1–50。");
            if (r.String("color") is string color && !new PulseStyle(Color: color).IsValid) return CommandResult.Fail(r, "invalid_arguments", "color 为 #RRGGBB。");
            if (r.String("enabled") is string enabled) preferences.AmbientEnabled = enabled == "on";
            if (r.String("pointer") is string pointer) preferences.AmbientFreePointer = pointer == "on";
            if (r.String("glow") is string glow) preferences.AmbientAfterglow = glow == "on";
            if (r.String("defer") is string defer) preferences.AmbientDefer = defer == "on";
            if (r.String("privacy") is string privacy) preferences.AmbientPrivacy = privacy == "on";
            if (r.String("quiet") is string quiet) preferences.InformationQuiet = quiet == "on";
            if (r.String("edge") != null) preferences.AmbientEdge = r.String("edge")!;
            if (TryNumber(r, "dwell", out double d)) preferences.AmbientDwellMs = (int)d;
            if (TryNumber(r, "delay", out double s)) preferences.AmbientMaximumDelaySeconds = (int)s;
            if (TryNumber(r, "brightness", out double b)) preferences.AmbientBrightness = b;
            if (r.String("color") != null) preferences.AmbientColor = r.String("color")!;
            if (r.String("games") is string games) preferences.AmbientGameProcesses = games.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(32).Select(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? x[..^4] : x).ToArray();
            if (preferences.AmbientEnabled) ambientTimer.Start(); else ambientTimer.Stop();
            StopPulse(); preferences.Save(); UpdateAmbientControls(); TickAmbient(); RenderInformation();
            return CommandResult.Ok(r, "环境设置已保存。");
        }, ct));
        router.Register("ambient.context", "明确指定 focus/available/auto；available 仅维持 60 秒", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("focus" or "available" or "auto")) return CommandResult.Fail(r, "invalid_arguments", "value 为 focus/available/auto。");
            if (r.String("value") == "available") availableUntil = DateTimeOffset.UtcNow.AddSeconds(60);
            else { ambientContext = r.String("value")!; availableUntil = default; }
            TickAmbient(); return CommandResult.Ok(r, "环境上下文已更新。");
        }, ct));
        foreach (string name in new[] { "open", "retreat", "pin", "read" })
            router.Register("ambient." + name, "环境信息显式访问与已读", (r, ct) => OnUi(r, () =>
            {
                switch (r.Command)
                {
                    case "ambient.open":
                        var latest=AmbientPending.LastOrDefault();
                        if(latest!=null)hudPresentation.Submit(latest.Id,latest.Category,latest.Source,latest.Title,latest.Body,true,Math.Max(3,latest.Seconds),DateTimeOffset.UtcNow);
                        hudDetail=true;ambient.Open();break;
                    case "ambient.retreat": ambient.Retreat(DateTimeOffset.UtcNow);hudPresentation.Clear();unifiedNotice=null;hudHoverHoldUntil=default;hudDetail=hudPinned=false;break;
                    case "ambient.pin": if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 为 on/off。"); hudPinned=r.String("value")=="on";ambient.Pin(hudPinned);break;
                    case "ambient.read": information.MarkRead(r.String("source"));hudPresentation.Clear();unifiedNotice=null;hudHoverHoldUntil=default;hudDetail=hudPinned=false;QueueInformationSave();break;
                }
                TickAmbient();RefreshUnifiedHud();return CommandResult.Ok(r, "环境信息已更新。");
            }, ct));
    }
    private async void AmbientToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        if (key == "edge") { await ExecuteAsync("ambient.configure", new { edge = preferences.AmbientEdge == "right" ? "left" : "right" }); return; }
        bool current = key switch { "enabled" => preferences.AmbientEnabled, "pointer" => preferences.AmbientFreePointer, "glow" => preferences.AmbientAfterglow, "defer" => preferences.AmbientDefer, "quiet" => preferences.InformationQuiet, _ => preferences.AmbientPrivacy };
        await ExecuteAsync("ambient.configure", new Dictionary<string, string> { [key] = current ? "off" : "on" });
    }
    private async void AmbientContextClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string value }) await ExecuteAsync("ambient.context", new { value }); }
    private void AmbientSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (syncingAmbient || !informationReady || !IsLoaded) return;
        preferences.AmbientDwellMs = (int)AmbientDwellSlider.Value; preferences.AmbientBrightness = AmbientBrightnessSlider.Value; preferences.AmbientMaximumDelaySeconds = (int)AmbientDelaySlider.Value;
        UpdateAmbientControls(); QueueInformationSave(); TickAmbient();
    }
}
