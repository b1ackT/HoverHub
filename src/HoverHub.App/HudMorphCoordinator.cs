using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HoverHub.App;

internal sealed record HudMorphTarget(Rect Bounds, double Radius, Color Background, Color Stroke, double Opacity);

internal sealed class HudMorphCoordinator(Window window, SolidColorBrush background, SolidColorBrush stroke, DependencyProperty? cornerProperty = null)
{
    private DependencyProperty CornerProperty => cornerProperty ?? MainWindow.VisualCornerProperty;
    internal long Generation { get; private set; }
    internal bool Running { get; private set; }
    internal HudMorphTarget? Target { get; private set; }
    internal event Action? Settled;
    internal void Redirect(HudMorphTarget target, bool animate, double milliseconds = 220, double delay = 0, bool expanding = true)
    {
        long version = ++Generation; Target = target; Running = animate;
        // The WPF clip follows the animated shell. Rebuilding a native region on
        // every WM_SIZE stalls transparent windows; restore the region on settle.
        if(animate)
        {
            nint hwnd=new WindowInteropHelper(window).Handle;
            if(hwnd!=0) Native.SetWindowRgn(hwnd,0,true);
        }
        // Sample effective animated values BEFORE replacing any clock. Never reset to logical defaults.
        double width = window.Width, height = window.Height, left = window.Left, top = window.Top;
        double radius = (double)window.GetValue(CornerProperty), opacity = window.Opacity;
        Color back = background.Color, line = stroke.Color;
        IEasingFunction ease = expanding && milliseconds > 150 && target.Bounds.Width >= width && target.Bounds.Height >= height
            ? new BackEase { Amplitude = .18, EasingMode = EasingMode.EaseOut }
            : new CubicEase { EasingMode = expanding ? EasingMode.EaseOut : EasingMode.EaseInOut };
        void Number(DependencyProperty property, double from, double to)
        {
            window.BeginAnimation(property, null); window.SetValue(property, animate ? from : to);
            if (animate) window.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
            { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = property == CornerProperty || property == UIElement.OpacityProperty ? new CubicEase { EasingMode = EasingMode.EaseOut } : ease, FillBehavior = FillBehavior.HoldEnd });
        }
        Number(Window.WidthProperty, width, target.Bounds.Width); Number(Window.HeightProperty, height, target.Bounds.Height);
        Number(Window.LeftProperty, left, target.Bounds.Left); Number(Window.TopProperty, top, target.Bounds.Top);
        Number(CornerProperty, radius, target.Radius); Number(UIElement.OpacityProperty, opacity, target.Opacity);
        void ColorTo(SolidColorBrush brush, Color from, Color to)
        {
            brush.BeginAnimation(SolidColorBrush.ColorProperty, null); brush.Color = animate ? from : to;
            if (animate) brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) { FillBehavior = FillBehavior.HoldEnd });
        }
        ColorTo(background, back, target.Background); ColorTo(stroke, line, target.Stroke);
        if (!animate) { SynchronizeNativeSize(target); Settled?.Invoke(); return; }
        // One replaceable clock, not a FIFO of tasks or delayed continuations.
        var completion = new DoubleAnimation(left, target.Bounds.Left, TimeSpan.FromMilliseconds(milliseconds))
        { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd };
        completion.Completed += (_, _) => { if (version == Generation) Finish(); };
        window.BeginAnimation(Window.LeftProperty, completion);
    }
    internal void Finish()
    {
        if (Target == null) return;
        long version = ++Generation; Running = false;
        var target = Target;
        void Commit(DependencyProperty property, double value) { window.SetValue(property, value); window.BeginAnimation(property, null); }
        Commit(Window.WidthProperty, target.Bounds.Width); Commit(Window.HeightProperty, target.Bounds.Height);
        if (Generation != version) return;
        Commit(Window.LeftProperty, target.Bounds.Left); Commit(Window.TopProperty, target.Bounds.Top);
        Commit(CornerProperty, target.Radius); Commit(UIElement.OpacityProperty, target.Opacity);
        background.Color = target.Background; background.BeginAnimation(SolidColorBrush.ColorProperty, null);
        stroke.Color = target.Stroke; stroke.BeginAnimation(SolidColorBrush.ColorProperty, null);
        if (Generation != version) return;
        SynchronizeNativeSize(target);
        if (Generation != version) return;
        Settled?.Invoke();
    }
    private void SynchronizeNativeSize(HudMorphTarget target)
    {
        // WM_SIZE can feed one dimension's old base value back while the other
        // dimension's animation clock is being removed. Commit both HWND axes
        // together after all clocks are gone; do not wait for the 1s HUD poll.
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0) return;
        var dpi = VisualTreeHelper.GetDpi(window);
        Native.SetWindowPos(hwnd, 0, 0, 0, Math.Max(1, (int)Math.Round(target.Bounds.Width * dpi.DpiScaleX)),
            Math.Max(1, (int)Math.Round(target.Bounds.Height * dpi.DpiScaleY)), 0x16); // NOMOVE | NOZORDER | NOACTIVATE
        window.UpdateLayout();
    }
    internal void Freeze()
    {
        var bounds = new Rect(window.Left, window.Top, window.Width, window.Height);
        Redirect(new(bounds, (double)window.GetValue(CornerProperty), background.Color, stroke.Color, window.Opacity), false);
    }
}
