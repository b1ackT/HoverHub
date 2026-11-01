using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
namespace HoverHub.App;

// Created once, reused for all events, never activated by arrivals or morphs.
internal sealed class DetachedHudWindow : Window
{
    internal static readonly DependencyProperty CornerProperty = DependencyProperty.Register("VisualCorner", typeof(double), typeof(DetachedHudWindow), new PropertyMetadata(16d, (d, _) => ((DetachedHudWindow)d).Shape()));
    private readonly Border surface;
    internal HudMorphCoordinator Morph { get; }
    private string targetKey = "";
    internal DetachedHudWindow()
    {
        Width = 180; Height = 34; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent; ShowActivated = false; ShowInTaskbar = false; Topmost = true; Focusable = false;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
        var back = new SolidColorBrush(Color.FromRgb(9,21,29)); var stroke = new SolidColorBrush(Colors.Transparent);
        surface = new Border { Background = back, BorderBrush = stroke, BorderThickness = new Thickness(.6), ClipToBounds = true }; Content = surface;
        Morph = new(this, back, stroke, CornerProperty);
        SourceInitialized += (_, _) => { var h = new WindowInteropHelper(this).Handle; Native.SetWindowLongPtrW(h,-20,(nint)(Native.GetWindowLongPtrW(h,-20).ToInt64() | Native.NoActivate | Native.ToolWindow)); };
        SizeChanged += (_, _) => Shape(); Morph.Settled += Shape;
    }
    internal void SetBody(UIElement body) => surface.Child = body;
    internal void Present(Rect bounds, double radius, Color background, Color stroke, double opacity, bool motion)
    {
        string key = $"{bounds}:{radius}:{background}:{stroke}:{opacity}:{motion}";
        bool entering = !IsVisible;
        if (entering) { Left = bounds.X; Top = bounds.Y; Width = bounds.Width; Height = bounds.Height; Opacity = 0; Show(); }
        if (key == targetKey && !entering) return;
        targetKey = key; Morph.Redirect(new(bounds, radius, background, stroke, opacity), motion, 220);
    }
    internal bool ContainsPoint(int x, int y)
    {
        return IsVisible && Native.GetWindowRect(new WindowInteropHelper(this).Handle, out var r) && x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;
    }
    private void Shape()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        double radius = (double)GetValue(CornerProperty);
        surface.CornerRadius = new CornerRadius(radius); surface.Clip = new RectangleGeometry(new Rect(0,0,ActualWidth,ActualHeight),radius,radius);
    }
}
