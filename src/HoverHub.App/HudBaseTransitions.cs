using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace HoverHub.App;

public partial class MainWindow
{
    private long baseTransitionGeneration;
    private void CaptureBaseTransition(bool animate)
    {
        if (!animate || !IsLoaded || !HudMotion || UnifiedOwnsShell || ActualWidth < 1 || ActualHeight < 1) return;
        ++baseTransitionGeneration;
        var dpi=VisualTreeHelper.GetDpi(this);
        var image = new RenderTargetBitmap((int)Math.Ceiling(ActualWidth*dpi.DpiScaleX), (int)Math.Ceiling(ActualHeight*dpi.DpiScaleY), 96*dpi.DpiScaleX, 96*dpi.DpiScaleY, PixelFormats.Pbgra32);
        image.Render(BaseHudContent); image.Render(BaseTransitionLayer); image.Freeze();
        BaseTransitionLayer.Children.Clear();
        BaseTransitionLayer.Children.Add(new Image { Source = image, Stretch = Stretch.None, Width = ActualWidth, Height = ActualHeight, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center });
    }
    private void PlayBaseTransition(bool animate)
    {
        if (BaseTransitionLayer.Children.Count == 0) return;
        long generation = baseTransitionGeneration;
        if (!animate || !HudMotion) { BaseTransitionLayer.Children.Clear(); return; }
        var outgoing = BaseTransitionLayer.Children[0];
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(130));
        fade.Completed += (_, _) => { if (generation == baseTransitionGeneration) BaseTransitionLayer.Children.Clear(); };
        outgoing.BeginAnimation(OpacityProperty, fade);
        SetHudOpacity(BaseHudContent, 1, false); BaseHudContent.Opacity = 0;
        BaseHudContent.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { BeginTime = TimeSpan.FromMilliseconds(45), FillBehavior = FillBehavior.HoldEnd });
    }
}
