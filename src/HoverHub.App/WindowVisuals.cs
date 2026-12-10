using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private bool syncingWindowVisuals;
    private bool hoverSurfaceActive;
    private readonly DispatcherTimer surfaceHoverTimer=new(){Interval=TimeSpan.FromMilliseconds(100)};
    private double SurfaceAlpha(Window window)=>preferences.HoverSurfaceReveal && (window==this?hoverSurfaceActive || window.IsMouseOver:window.IsMouseOver)
        ?Math.Max(preferences.WindowOpacityPercent,preferences.HoverSurfacePercent)/100:preferences.WindowOpacityPercent/100;
    private readonly DispatcherTimer visualSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private void InitializeWindowVisuals()
    {
        InitializeOverlayCustomization();
        preferences.HoverSurfacePercent=double.IsFinite(preferences.HoverSurfacePercent)?Math.Clamp(preferences.HoverSurfacePercent,0,100):85;
        SurfaceTransparency.Initialize(()=>preferences.WindowOpacityPercent/100,SurfaceAlpha);
        surfaceHoverTimer.Tick+=(_,_)=>
        {
            bool hover=false;
            if(IsVisible && preferences.HoverSurfaceReveal && Native.GetCursorPos(out var p) && Native.GetWindowRect(handle,out var rect))hover=p.X>=rect.Left && p.X<rect.Right && p.Y>=rect.Top && p.Y<rect.Bottom;
            if(hover==hoverSurfaceActive)return;hoverSurfaceActive=hover;SurfaceTransparency.Apply(this,SurfaceAlpha(this));
        };
        IsVisibleChanged+=(_,_)=>UpdateSurfaceHoverTimer();Closed+=(_,_)=>surfaceHoverTimer.Stop();
        if (!double.IsFinite(preferences.WindowOpacityPercent)) preferences.WindowOpacityPercent = 100;
        preferences.WindowOpacityPercent = Math.Clamp(preferences.WindowOpacityPercent, 0, 100);
        visualSaveTimer.Tick += (_, _) => { visualSaveTimer.Stop(); preferences.Save(); };
        ApplyWindowVisuals();
    }
    private void ApplyWindowVisuals()
    {
        UpdateSurfaceHoverTimer();
        if (hudMorph == null) Opacity = 1;
        else RefreshUnifiedHud(true, true);
        if(webWindow!=null)webWindow.ApplyVisuals(SurfaceAlpha(webWindow)*100,preferences.WebContentOnly);
        if (fileLockWindow != null) SurfaceTransparency.Apply(fileLockWindow,SurfaceAlpha(fileLockWindow));
        foreach (var window in attachedDiagnostics) SurfaceTransparency.Apply(window,SurfaceAlpha(window));
        TickAmbient();
        ApplyRadarVisuals(); ApplyMinimapVisuals();
        if(IsLoaded)UpdateTacticalMaps();
        SurfaceTransparency.Apply(this,SurfaceAlpha(this));
        if(approachWindow!=null)approachWindow.Opacity=1;
        syncingWindowVisuals = true;
        WindowOpacitySlider.Value = preferences.WindowOpacityPercent;
        OpacityValueText.Text = $"{preferences.WindowOpacityPercent:F0}%";
        WebContentButton.Content = preferences.WebContentOnly ? "纯内容：开启" : "纯内容：关闭";
        syncingWindowVisuals = false;
    }
    private void UpdateSurfaceHoverTimer()
    {if(IsVisible && preferences.HoverSurfaceReveal && preferences.WindowOpacityPercent<preferences.HoverSurfacePercent)surfaceHoverTimer.Start();else{surfaceHoverTimer.Stop();hoverSurfaceActive=false;}}
    private void RegisterWindowVisualCommands()
    {
        router.Register("ui.opacity", "设置背景表面不透明度 0–100%，保留文字", (r, ct) => OnUi(r, () =>
        {
            if (!TryNumber(r, "value", out double value) || value is < 0 or > 100) return CommandResult.Fail(r, "invalid_arguments", "背景不透明度应为 0–100。");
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
