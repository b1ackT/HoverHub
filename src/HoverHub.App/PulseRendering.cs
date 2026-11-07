using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using HoverHub.Core;

namespace HoverHub.App;

internal static class PulseRendering
{
    internal static void Progress(Path track,Path halo,Path head,double width,double height,double radius,PulseStyle style,string pattern,double cycleMs,double elapsed,double remaining,bool motion)
    {
        remaining=Math.Clamp(remaining,0,1);
        string key=string.Join('|',width,height,radius,style,pattern);
        double inset=(style.Width+4)/2+1;
        double length=pattern=="orbit" ? 2*(Math.Max(1,width-2*inset)+Math.Max(1,height-2*inset))-(8-2*Math.PI)*Math.Max(0,radius-inset) : Math.Max(1,height-2*inset);
        if(!Equals(track.Tag,key))
        {
            track.Tag=key;
            var geometry=Geometry(width,height,radius,inset,pattern);
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(style.Color)); brush.Freeze();
            foreach(var path in new[] { track,halo,head })
            {
                path.BeginAnimation(Shape.StrokeDashOffsetProperty,null);
                path.Data=geometry; path.Stroke=brush; path.StrokeThickness=path==halo ? style.Width+4 : style.Width;
                path.StrokeStartLineCap=path.StrokeEndLineCap=PenLineCap.Round;
                path.StrokeDashArray=new DoubleCollection { 1,1 };
            }
        }
        double opacity=style.Brightness/100*Math.Min(1,remaining*10);
        double phase=motion ? elapsed/Math.Max(.1,cycleMs/1000)%1 : 1;
        foreach(var path in new[] { track,halo,head })
        {
            double units=length/path.StrokeThickness;
            double available=units*remaining;
            double span=path==track ? available : Math.Min(available,units*style.TrailPercent/100);
            path.StrokeDashArray[0]=Math.Max(.0001,span); path.StrokeDashArray[1]=Math.Max(0,units-span);
            path.StrokeDashOffset=path==track ? 0 : -phase*Math.Max(0,available-span);
            path.Opacity=opacity*(path==track ? .25 : path==halo ? .24 : 1);
        }
    }
    internal static Geometry Geometry(double width, double height, double radius, double inset, string pattern)
    {
        if (pattern == "orbit") return new RectangleGeometry(new Rect(inset, inset, Math.Max(1, width - 2 * inset), Math.Max(1, height - 2 * inset)), Math.Max(0, radius - inset), Math.Max(0, radius - inset));
        var geometry = new PathGeometry();
        foreach (double x in new[] { inset, Math.Max(inset, width - inset) })
        {
            bool down = pattern == "top-down";
            var figure = new PathFigure { StartPoint = new Point(x, down ? inset : Math.Max(inset, height - inset)), IsClosed = false, IsFilled = false };
            figure.Segments.Add(new LineSegment(new Point(x, down ? Math.Max(inset, height - inset) : inset), true));
            geometry.Figures.Add(figure);
        }
        geometry.Freeze(); return geometry;
    }
    internal static void Start(Path track, Path halo, Path head, double width, double height, double radius, PulseStyle style, string pattern, double cycleMs, Action done)
    {
        track.Tag=null; track.StrokeDashArray=[]; track.StrokeDashOffset=0;
        double inset = (style.Width + 4) / 2 + 1;
        var geometry = Geometry(width, height, radius, inset, pattern);
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(style.Color)); brush.Freeze();
        foreach (var path in new[] { track, halo, head })
        {
            path.Data = geometry; path.Stroke = brush; path.StrokeThickness = path == halo ? style.Width + 4 : style.Width;
            path.StrokeStartLineCap = path.StrokeEndLineCap = PenLineCap.Round;
            path.Opacity = style.Brightness / 100 * (path == track ? .16 : path == halo ? .24 : 1);
        }
        double length = pattern == "orbit" ? 2 * (Math.Max(1, width - 2 * inset) + Math.Max(1, height - 2 * inset)) - (8 - 2 * Math.PI) * Math.Max(0, radius - inset) : Math.Max(1, height - 2 * inset);
        foreach (var path in new[] { halo, head })
        {
            double units = length / path.StrokeThickness;
            double trail = units * style.TrailPercent / 100;
            path.StrokeDashArray = new DoubleCollection { trail, Math.Max(1, units - trail) };
            var animation = new DoubleAnimation(0, -units, TimeSpan.FromMilliseconds(cycleMs)) { RepeatBehavior = new RepeatBehavior(style.Laps), FillBehavior = FillBehavior.Stop };
            if (path == head) animation.Completed += (_, _) => done();
            path.BeginAnimation(Shape.StrokeDashOffsetProperty, animation);
        }
    }
}
internal sealed class ScreenPulseWindow : Window
{
    private readonly Path track = new(), halo = new(), head = new();
    internal ScreenPulseWindow(System.Drawing.Rectangle bounds, PulseStyle style, string pattern, double cycleMs, double cornerPercent, double opacity,bool followsNotice=false)
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowActivated = false; ShowInTaskbar = false; Focusable = false; IsHitTestVisible = false; Opacity = opacity / 100;
        Title = "HoverHub · 屏幕边缘提示"; Width = bounds.Width; Height = bounds.Height; Left = bounds.Left; Top = bounds.Top;
        var canvas = new Canvas { IsHitTestVisible = false }; Content = canvas;
        canvas.Children.Add(track); canvas.Children.Add(halo); canvas.Children.Add(head);
        SourceInitialized += (_, _) =>
        {
            nint hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtrW(hwnd, -20, (nint)(Native.GetWindowLongPtrW(hwnd, -20).ToInt64() | Native.NoActivate | Native.ToolWindow | 0x20));
            Native.SetWindowPos(hwnd, -1, bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x10);
        };
        Loaded += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
        {
            if (!IsVisible) return;
            nint hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowPos(hwnd, -1, bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x10);
            UpdateLayout(); var dpi = VisualTreeHelper.GetDpi(this);
            if(!followsNotice) PulseRendering.Start(track, halo, head, bounds.Width / dpi.DpiScaleX, bounds.Height / dpi.DpiScaleY, 18 * cornerPercent / 100, style, pattern, cycleMs, Close);
        });
        Closed += (_, _) => { halo.BeginAnimation(Shape.StrokeDashOffsetProperty, null); head.BeginAnimation(Shape.StrokeDashOffsetProperty, null); };
    }
    internal void AccentFlash(PulseStyle style,double cornerPercent,double opacity)
    {
        if(!IsVisible)return;
        halo.Visibility=head.Visibility=Visibility.Collapsed;
        track.Data=PulseRendering.Geometry(ActualWidth,ActualHeight,18*cornerPercent/100,1.2,"orbit");
        track.Stroke=new SolidColorBrush((Color)ColorConverter.ConvertFromString(style.Color));track.StrokeThickness=1.25;
        track.StrokeDashArray=null;track.Opacity=.35*style.Brightness/100*Math.Clamp(opacity,0,1);
    }
    internal void NoticeProgress(PulseStyle style,string pattern,double cycleMs,double cornerPercent,double elapsed,double remaining,bool motion)
    { if(IsVisible) PulseRendering.Progress(track,halo,head,ActualWidth,ActualHeight,18*cornerPercent/100,style,pattern,cycleMs,elapsed,remaining,motion); }
}
