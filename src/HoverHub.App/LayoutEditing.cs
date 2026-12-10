using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private bool editingLayout;
    private Rect originalLayout;
    private Rect dragLayout;
    private Point dragPointer;
    private bool resetLayout;
    private double automaticExpandedHeight = 220;
    private static CommandResult EditInProgress(CommandRequest request) => CommandResult.Fail(request, "editing_layout", "请先保存或取消当前布局编辑。");

    private void RegisterLayoutCommands()
    {
        router.Register("ui.edit", "on 开始布局编辑，off 保存，cancel 取消", (r, ct) => OnUi(r, () =>
        {
            switch (r.String("value"))
            {
                case "on": BeginLayoutEdit(); break;
                case "off": FinishLayoutEdit(true); break;
                case "cancel": FinishLayoutEdit(false); break;
                default: return CommandResult.Fail(r, "invalid_arguments", "value 应为 on、off 或 cancel。");
            }
            return CommandResult.Ok(r, editingLayout ? "拖动中间移动，拖动边缘调整尺寸；✓ 保存，× 取消。" : "布局编辑已结束。");
        }, ct));
        router.Register("ui.layout", "编辑期间设置当前形态的 width 和 height（DIP）", (r, ct) => OnUi(r, () =>
        {
            if (!editingLayout) return CommandResult.Fail(r, "not_editing", "请先用 ui.edit --value on 进入布局编辑。");
            var limits = LayoutLimits();
            if (!TryNumber(r, "width", out double width) || !TryNumber(r, "height", out double height) ||
                width < limits.Width || width > LayoutMaxWidth || height < limits.Height || height > MaxHeight)
                return CommandResult.Fail(r, "invalid_arguments", $"当前形态宽度范围 {limits.Width}–{LayoutMaxWidth}，高度范围 {limits.Height}–{MaxHeight} DIP。");
            double left = Left, top = Top;
            if ((r.Arguments.TryGetProperty("left", out _) && !TryNumber(r, "left", out left)) ||
                (r.Arguments.TryGetProperty("top", out _) && !TryNumber(r, "top", out top)))
                return CommandResult.Fail(r, "invalid_arguments", "left 和 top 必须是有限数字。");
            ApplyLayout(new Rect(left, top, width, height)); resetLayout = false;
            return CommandResult.Ok(r, "布局预览已更新；保存后生效。", new { width = Width, height = Height });
        }, ct));
        router.Register("ui.layout.reset", "编辑期间恢复当前形态默认尺寸，保存后生效", (r, ct) => OnUi(r, () =>
        {
            if (!editingLayout) return CommandResult.Fail(r, "not_editing", "请先进入布局编辑。");
            ResetLayoutDraft(); return CommandResult.Ok(r, "已预览默认尺寸；✓ 保存，× 取消。");
        }, ct));
    }

    private double LayoutMaxWidth => Math.Max(1, Math.Min(1200, CurrentHudWorkArea().Width - 16));
    private Size LayoutLimits() => preferences.DisplayMode switch
    {
        "micro" => new Size(88, 32), "capsule" => new Size(160, 40), _ => new Size(300, 220)
    };
    private static double ValidDimension(double value, double fallback, double minimum, double maximum) =>
        Math.Clamp(double.IsFinite(value) && value > 0 ? value : fallback, minimum, maximum);

    private Size PreferredLayout(double contentHeight)
    {
        if(widgetResizeEditing) return new Size(Math.Max(340,widgetResizeBaseSize.Width),Math.Min(MaxHeight,widgetResizeBaseSize.Height+86));
        if (miniHudActive && preferences.DisplayMode == "capsule") return new Size(Math.Max(340,capsuleMiniBaseSize.Width),Math.Min(MaxHeight,Math.Max(148,capsuleMiniBaseSize.Height+110)));
        var limits = LayoutLimits();
        var (width, height) = preferences.DisplayMode switch
        {
            "micro" => (preferences.MicroWidth, preferences.MicroHeight),
            "capsule" => (preferences.CapsuleWidth, preferences.CapsuleHeight),
            _ => (preferences.ExpandedWidth, preferences.ExpandedHeight > 0 ? preferences.ExpandedHeight : contentHeight)
        };
        if (preferences.DisplayMode == "capsule" && preferences.AutoCapsuleWidth) width = AutomaticCapsuleWidth();
        if (UseModularCapsule && preferences.DisplayMode == "capsule") height = WidgetNaturalHeight(width, height);
        double defaultWidth = preferences.DisplayMode switch { "micro" => 88, "capsule" => 200, _ => 340 };
        // Automatic expanded height may be smaller than the minimum for manual resizing.
        double minHeight = preferences.DisplayMode == "expanded" && preferences.ExpandedHeight <= 0 ? 1 : limits.Height;
        var work=CurrentHudWorkArea();
        var measured=new Size(ValidDimension(width,defaultWidth,Math.Min(limits.Width,LayoutMaxWidth),LayoutMaxWidth),
            ValidDimension(height,contentHeight,Math.Min(minHeight,work.Height-16),Math.Min(MaxHeight,work.Height-16)));
        return HudSizeResolver.FitMeasured(measured,new Size(work.Width-16,work.Height-16),System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    private void BeginLayoutEdit()
    {
        if (editingLayout) return;
        if(widgetResizeEditing) SetWidgetResizeEditing(false);
        SetMiniHud(false);
        hudLayoutSuspended = true; hudDetail = hudPinned = false; RefreshUnifiedHud(false, true);
        StopMotion(); UpdateLayout();
        originalLayout = new Rect(Left, Top, Width, Height);
        editingLayout = true; resetLayout = false;
        UpdateLyricsActivity();
        LayoutEditor.Visibility = Visibility.Visible;
        ShellBorder.IsHitTestVisible = false;
        var limits = LayoutLimits();
        ApplyLayout(new Rect(Left, Top, Math.Max(Width, limits.Width), Math.Max(Height, limits.Height)));
        ShowWithoutActivation();
    }

    private void FinishLayoutEdit(bool save)
    {
        if (!editingLayout) return;
        if (Mouse.Captured is Thumb thumb) thumb.CancelDrag();
        if (save)
        {
            switch (preferences.DisplayMode)
            {
                case "micro": preferences.MicroWidth = Width; preferences.MicroHeight = Height; break;
                case "capsule": preferences.CapsuleWidth = Width; preferences.CapsuleHeight = Height; preferences.AutoCapsuleWidth = false; break;
                default: preferences.ExpandedWidth = Width; preferences.ExpandedHeight = resetLayout ? 0 : Height; break;
            }
        }
        if(save&&FileLog.TestDirectoryOverride==null)SaveOverlayPosition(this,"hud");
        editingLayout = false;
        hudLayoutSuspended = false;
        UpdateHudLabels();
        UpdateLyricsActivity();
        LayoutEditor.Visibility = Visibility.Collapsed;
        ShellBorder.IsHitTestVisible = true;
        if (!save)
        {
            CommitHudBounds(originalLayout);
            appearanceWidth = Width; appearanceHeight = Height; hudLogicalBounds=hudAnchorBounds=originalLayout; UpdateLayout(); UpdateWindowShape(); SavePosition(); return;
        }
        hudLogicalBounds=hudAnchorBounds=new Rect(Left,Top,Width,Height);hudRestBounds=capsuleNoticeRest=null;
        appearanceWidth = double.NaN; appearanceHeight = double.NaN;
        ResizeAppearance(false);
        SavePosition();
    }

    private void ApplyLayout(Rect rect)
    {
        var bounds = CurrentHudWorkArea();
        double width=Math.Min(rect.Width,bounds.Width-8),height=Math.Min(rect.Height,bounds.Height-8);
        CommitHudBounds(new Rect(Math.Clamp(rect.Left,bounds.Left,Math.Max(bounds.Left,bounds.Right-width)),
            Math.Clamp(rect.Top,bounds.Top,Math.Max(bounds.Top,bounds.Bottom-height)),width,height));
        LayoutSizeLabel.Text = $"{Width:F0} × {Height:F0} DIP";
        LayoutSizeLabel.Visibility = Height >= 90 || Width >= 160 ? Visibility.Visible : Visibility.Collapsed;
        LayoutHelpLabel.Visibility = Height >= 120 && Width >= 200 ? Visibility.Visible : Visibility.Collapsed;
        LayoutReadout.HorizontalAlignment = Height < 90 ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        LayoutReadout.Margin = Height < 90 ? new Thickness(12, 0, 96, 0) : new Thickness(8, 0, 8, 42);
        LayoutGrip.Visibility = Height < 90 && Width < 160 ? Visibility.Visible : Visibility.Collapsed;
        LayoutResetButton.Visibility = Width >= 120 ? Visibility.Visible : Visibility.Collapsed;
        LayoutActions.HorizontalAlignment = Height < 90 ? HorizontalAlignment.Right : HorizontalAlignment.Center;
        LayoutActions.VerticalAlignment = Height < 90 ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        LayoutActions.Margin = Height < 90 ? new Thickness(0, 0, 8, 0) : new Thickness(0, 0, 0, 6);
        UpdateWindowShape();
    }

    private void LayoutDragStarted(object sender, DragStartedEventArgs e)
    {
        dragLayout = new Rect(Left, Top, Width, Height);
        dragPointer = PointToScreen(Mouse.GetPosition(this));
    }
    private void LayoutDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!editingLayout || sender is not Thumb { Tag: string edge }) return;
        // Screen coordinates keep left/top edge drags stable while the window itself moves.
        Point pointer = PointToScreen(Mouse.GetPosition(this));
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        double dx = (pointer.X - dragPointer.X) / dpi.DpiScaleX;
        double dy = (pointer.Y - dragPointer.Y) / dpi.DpiScaleY;
        if (edge == "move") { ApplyLayout(new Rect(dragLayout.Left + dx, dragLayout.Top + dy, dragLayout.Width, dragLayout.Height)); return; }
        var limits = LayoutLimits();
        var bounds = CurrentHudWorkArea();
        double left = dragLayout.Left, top = dragLayout.Top, width = dragLayout.Width, height = dragLayout.Height;
        if (edge.Contains("left")) { width = Math.Clamp(dragLayout.Width - dx, limits.Width, Math.Min(LayoutMaxWidth, dragLayout.Right - bounds.Left)); left = dragLayout.Right - width; }
        if (edge.Contains("right")) width = Math.Clamp(dragLayout.Width + dx, limits.Width, Math.Min(LayoutMaxWidth, bounds.Right - left));
        if (edge.Contains("top")) { height = Math.Clamp(dragLayout.Height - dy, limits.Height, Math.Min(MaxHeight, dragLayout.Bottom - bounds.Top)); top = dragLayout.Bottom - height; }
        if (edge.Contains("bottom")) height = Math.Clamp(dragLayout.Height + dy, limits.Height, Math.Min(MaxHeight, bounds.Bottom - top));
        ApplyLayout(new Rect(left, top, width, height)); resetLayout = false;
    }
    private void LayoutDragCompleted(object sender, DragCompletedEventArgs e) => UpdateWindowShape();

    private void ResetLayoutDraft()
    {
        var size = preferences.DisplayMode switch
        { "micro" => new Size(88, 32), "capsule" => new Size(200, 40), _ => new Size(340, Math.Max(220, automaticExpandedHeight)) };
        ApplyLayout(new Rect(Left, Top, size.Width, Math.Min(MaxHeight, size.Height))); resetLayout = true;
    }
    private async void EditLayoutClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string mode }) return;
        SetView(mode, false);
        await ExecuteAsync("ui.edit", new { value = "on" });
    }
    private async void SaveLayoutClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.edit", new { value = "off" });
    private async void CancelLayoutClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.edit", new { value = "cancel" });
    private async void ResetLayoutClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.layout.reset");
}
