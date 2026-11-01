using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private bool syncingWindowVisuals;
    private readonly DispatcherTimer visualSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private void InitializeWindowVisuals()
    {
        if (!double.IsFinite(preferences.WindowOpacityPercent)) preferences.WindowOpacityPercent = 100;
        preferences.WindowOpacityPercent = Math.Clamp(preferences.WindowOpacityPercent, 20, 100);
        visualSaveTimer.Tick += (_, _) => { visualSaveTimer.Stop(); preferences.Save(); };
        ApplyWindowVisuals();
    }
    private void ApplyWindowVisuals()
    {
        if (hudMorph == null) Opacity = preferences.WindowOpacityPercent / 100;
        else RefreshUnifiedHud(true, true);
        webWindow?.ApplyVisuals(preferences.WindowOpacityPercent, preferences.WebContentOnly);
        if (fileLockWindow != null) fileLockWindow.Opacity = preferences.WindowOpacityPercent / 100;
        foreach (var window in attachedDiagnostics) window.Opacity = preferences.WindowOpacityPercent / 100;
        foreach (var window in screenPulses) window.Opacity = preferences.WindowOpacityPercent / 100;
        TickAmbient();
        ApplyRadarVisuals(); ApplyMinimapVisuals();
        syncingWindowVisuals = true;
        WindowOpacitySlider.Value = preferences.WindowOpacityPercent;
        OpacityValueText.Text = $"{preferences.WindowOpacityPercent:F0}%";
        WebContentButton.Content = preferences.WebContentOnly ? "纯内容：开启" : "纯内容：关闭";
        syncingWindowVisuals = false;
    }
    private void RegisterWindowVisualCommands()
    {
        router.Register("ui.opacity", "设置全部窗口不透明度 20–100%", (r, ct) => OnUi(r, () =>
        {
            if (!TryNumber(r, "value", out double value) || value is < 20 or > 100) return CommandResult.Fail(r, "invalid_arguments", "不透明度应为 20–100。");
            visualSaveTimer.Stop(); preferences.WindowOpacityPercent = Math.Round(value); ApplyWindowVisuals(); preferences.Save();
            return CommandResult.Ok(r, "全部窗口不透明度已保存。");
        }, ct));
        router.Register("ui.opacity.reset", "恢复全部窗口 100% 不透明", (r, ct) => OnUi(r, () =>
        {
            visualSaveTimer.Stop(); preferences.WindowOpacityPercent = 100; ApplyWindowVisuals(); preferences.Save();
            return CommandResult.Ok(r, "已恢复 100% 不透明。");
        }, ct));
        router.Register("web.content", "切换网页视频／图片纯内容模式", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 on 或 off。");
            preferences.WebContentOnly = r.String("value") == "on";
            if (preferences.WebContentOnly && webWindow?.InputEnabled == true) webWindow.SetInputMode(false);
            ApplyWindowVisuals(); preferences.Save();
            return CommandResult.Ok(r, "网页纯内容偏好已保存。");
        }, ct));
    }
    private void WindowOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (syncingWindowVisuals || OpacityValueText == null || !IsLoaded) return;
        preferences.WindowOpacityPercent = Math.Round(e.NewValue); ApplyWindowVisuals();
        visualSaveTimer.Stop(); visualSaveTimer.Start();
    }
    private async void WebContentClick(object sender, RoutedEventArgs e) =>
        await ExecuteAsync("web.content", new { value = preferences.WebContentOnly ? "off" : "on" });
    private void CleanupWindowVisuals()
    {
        if (visualSaveTimer.IsEnabled) { visualSaveTimer.Stop(); preferences.Save(); }
    }
}
