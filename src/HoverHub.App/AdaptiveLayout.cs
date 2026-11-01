using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

internal static class CornerStyling
{
    private static readonly DependencyProperty Original = DependencyProperty.RegisterAttached("OriginalCorner", typeof(object), typeof(CornerStyling));
    internal static void Apply(DependencyObject root, double percent)
    {
        if (root is Border border && border.Name != "ShellBorder" && !DependencyPropertyHelper.GetValueSource(border, Border.CornerRadiusProperty).IsExpression)
        {
            if (border.GetValue(Original) is not CornerRadius radius) { radius = border.CornerRadius; border.SetValue(Original, radius); }
            double ratio = percent / 100; border.CornerRadius = new(radius.TopLeft * ratio, radius.TopRight * ratio, radius.BottomRight * ratio, radius.BottomLeft * ratio);
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) Apply(VisualTreeHelper.GetChild(root, i), percent);
    }
}
public partial class MainWindow
{
    private bool updatingAdaptive;
    private List<HudPart> orderedHudParts = [];
    private string capsuleFullSummary = "";
    private sealed record HudChoice(string Id, string Label);
    private static readonly string[] HudKeys = ["cpu", "memory", "download", "upload", "clash", "appCpu", "appMemory"];
    private double CurrentCornerRadius => hudMorph != null ? VisualCorner : (preferences.DisplayMode == "expanded" ? 14 : Math.Min(ActualHeight / 2, 20)) * preferences.CornerPercent / 100;
    private void InitializeAdaptiveLayout()
    {
        preferences.HudOrder = (preferences.HudOrder ?? []).Where(HudKeys.Contains).Distinct().Concat(HudKeys).Distinct().ToArray();
        if (!double.IsFinite(preferences.CornerPercent)) preferences.CornerPercent = 100;
        preferences.CornerPercent = Math.Clamp(preferences.CornerPercent, 0, 100);
        updatingAdaptive = true; CornerSlider.Value = preferences.CornerPercent; updatingAdaptive = false; UpdateAdaptiveControls();
    }
    private bool HudEnabled(string id) => id switch
    {
        "cpu" => preferences.ShowSystemCpu, "memory" => preferences.ShowSystemMemory,
        "download" => preferences.ShowNetwork && preferences.ShowDownload, "upload" => preferences.ShowNetwork && preferences.ShowUpload,
        "clash" => preferences.ShowClash, "appCpu" => preferences.ShowAppCpu, "appMemory" => preferences.ShowAppMemory, _ => false
    };
    private void UpdateAdaptiveControls()
    {
        string? selected = (HudOrderList.SelectedItem as HudChoice)?.Id;
        HudOrderList.ItemsSource = preferences.HudOrder.Select(id => new HudChoice(id, (HudEnabled(id) ? "● " : "○ ") + (id switch
        { "cpu" => "整机 CPU", "memory" => "系统内存", "download" => "下载网速", "upload" => "上传网速", "clash" => "FlClash 节点", "appCpu" => "所选应用 CPU", _ => "所选应用工作集" }))).ToArray();
        HudOrderList.SelectedIndex = Math.Max(0, Array.IndexOf(preferences.HudOrder, selected));
        HudFitButton.Content = preferences.HudFitWidth ? "按宽度自动取舍：开启" : "按宽度自动取舍：关闭（完整滚动）";
        CornerLabel.Text = $"圆角比例  {preferences.CornerPercent:F0}%（0 为直角）";
    }
    private double MeasureSummary(string text) => new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(SummaryText.FontFamily, SummaryText.FontStyle, SummaryText.FontWeight, SummaryText.FontStretch), SummaryText.FontSize, Brushes.White,
        VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
    private string FittedHud(string mediaText)
    {
        if (!preferences.HudFitWidth || preferences.DisplayMode != "capsule") return metricSummary;
        double width = preferences.AutoCapsuleWidth ? AutomaticCapsuleWidth() - 108 : SummaryViewport.ActualWidth;
        if (preferences.CapsuleContent == "combined") width -= MeasureSummary(mediaText + " · ");
        return width < 16 ? "" : HudFitting.Fit(orderedHudParts, width, MeasureSummary);
    }
    private void ApplyCorners()
    {
        Application.Current.Resources["ControlCorner"] = new CornerRadius(8 * preferences.CornerPercent / 100);
        Application.Current.Resources["SmallCorner"] = new CornerRadius(5 * preferences.CornerPercent / 100);
        CornerStyling.Apply(this, preferences.CornerPercent); UpdateWindowShape(); webWindow?.ApplyCorners(preferences.CornerPercent);
        if (fileLockWindow != null) CornerStyling.Apply(fileLockWindow, preferences.CornerPercent);
        foreach (var window in attachedDiagnostics) CornerStyling.Apply(window, preferences.CornerPercent);
    }
    private void RegisterAdaptiveCommands()
    {
        router.Register("ui.hud.fit", "按胶囊宽度自动取舍 HUD 数据", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 为 on/off。");
            preferences.HudFitWidth = r.String("value") == "on"; preferences.Save(); UpdateAdaptiveControls(); UpdateSummary(); return CommandResult.Ok(r, "宽度取舍已保存。");
        }, ct));
        router.Register("ui.hud.item", "开关指定 HUD 项", (r, ct) => OnUi(r, () =>
        {
            string id = r.String("item") ?? ""; if (!HudKeys.Contains(id) || r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "请提供有效 item 和 on/off。");
            bool on = r.String("value") == "on";
            switch (id)
            {
                case "cpu": preferences.ShowSystemCpu = on; break; case "memory": preferences.ShowSystemMemory = on; break;
                case "download": preferences.ShowDownload = on; if (on) preferences.ShowNetwork = true; break;
                case "upload": preferences.ShowUpload = on; if (on) preferences.ShowNetwork = true; break;
                case "clash": preferences.ShowClash = on; break; case "appCpu": preferences.ShowAppCpu = on; break; case "appMemory": preferences.ShowAppMemory = on; break;
            }
            preferences.Save(); UpdateAdaptiveControls(); ComposeHudSummary(); UpdateHudLabels(); UpdateSummary(); return CommandResult.Ok(r, "HUD 项已保存。");
        }, ct));
        router.Register("ui.hud.order", "设置 HUD 优先顺序（逗号分隔项目 ID）", (r, ct) => OnUi(r, () =>
        {
            string[] order = (r.String("value") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (order.Length == 0 || order.Any(x => !HudKeys.Contains(x)) || order.Distinct().Count() != order.Length) return CommandResult.Fail(r, "invalid_arguments", "项目未知或重复。");
            preferences.HudOrder = order.Concat(HudKeys).Distinct().ToArray(); preferences.Save(); UpdateAdaptiveControls(); ComposeHudSummary(); UpdateSummary(); return CommandResult.Ok(r, "HUD 顺序已保存。");
        }, ct));
        router.Register("ui.corners", "设置全部自有界面圆角比例 0–100%", (r, ct) => OnUi(r, () =>
        {
            if (!TryNumber(r, "value", out double value) || value is < 0 or > 100) return CommandResult.Fail(r, "invalid_arguments", "圆角比例为 0–100。");
            preferences.CornerPercent = Math.Round(value); preferences.Save(); updatingAdaptive = true; CornerSlider.Value = value; updatingAdaptive = false;
            StopPulse(); UpdateAdaptiveControls(); ApplyCorners(); RefreshUnifiedHud(true, true); RenderInformation(); TickAmbient(); ApplyRadarVisuals(); return CommandResult.Ok(r, "圆角比例已保存。");
        }, ct));
    }
    private async void CornerChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    { if (!updatingAdaptive && IsLoaded && !closing) await ExecuteAsync("ui.corners", new { value = e.NewValue.ToString(System.Globalization.CultureInfo.InvariantCulture) }); }
    private async void HudFitClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.hud.fit", new { value = preferences.HudFitWidth ? "off" : "on" });
    private async void HudItemClick(object sender, RoutedEventArgs e)
    { if (HudOrderList.SelectedItem is HudChoice item) await ExecuteAsync("ui.hud.item", new { item = item.Id, value = HudEnabled(item.Id) ? "off" : "on" }); }
    private async void HudOrderClick(object sender, RoutedEventArgs e)
    {
        if (HudOrderList.SelectedItem is not HudChoice item || sender is not Button { Tag: string direction }) return;
        var order = preferences.HudOrder.ToArray(); int index = Array.IndexOf(order, item.Id), next = index + (direction == "up" ? -1 : 1);
        if (next < 0 || next >= order.Length) return;
        (order[index], order[next]) = (order[next], order[index]); await ExecuteAsync("ui.hud.order", new { value = string.Join(',', order) });
    }
}
