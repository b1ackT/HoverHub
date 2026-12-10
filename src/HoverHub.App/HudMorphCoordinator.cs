using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HoverHub.App;

internal sealed record HudMorphTarget(Rect Bounds, double Radius, Color Background, Color Stroke, double Opacity);

internal sealed class HudMorphCoordinator(Window window, SolidColorBrush background, SolidColorBrush stroke,
    DependencyProperty? cornerProperty = null, Action<Size,double>? shape = null)
{
    private DependencyProperty CornerProperty => cornerProperty ?? MainWindow.VisualCornerProperty;
    internal long Generation { get; private set; }
    internal bool Running { get; private set; }
    internal HudMorphTarget? Target { get; private set; }
    internal event Action? Settled;
    private readonly HudProgressDriver progress = new();
    private (int X,int Y,int Width,int Height)? lastPixelBounds;
    private (Size Size,double Radius,double Dpi)? lastShape;
    private double[] velocity = new double[5];
    private readonly double[] frameValues=new double[5];
    private bool applyingVisual;
    internal IReadOnlyList<double> Velocity => velocity;
    internal long GeometryFrames { get; private set; }
    internal long NativeBoundsUpdates { get; private set; }
    internal long ShapeUpdates { get; private set; }
    internal long OpacityApplications { get; private set; }

    internal void Redirect(HudMorphTarget target, bool animate, double milliseconds = 220, double delay = 0, bool expanding = true)
    {
        if(!double.IsFinite(target.Bounds.X) || !double.IsFinite(target.Bounds.Y) || !double.IsFinite(target.Bounds.Width) || !double.IsFinite(target.Bounds.Height)
            || target.Bounds.Width<=0 || target.Bounds.Height<=0 || !double.IsFinite(target.Radius) || !double.IsFinite(target.Opacity))
            throw new ArgumentException("Nonfinite morph target.");
        bool interrupted=Running;
        long version=++Generation;Target=target;
        var from=new HudMorphTarget(new(window.Left,window.Top,window.Width,window.Height),
            (double)window.GetValue(CornerProperty),background.Color,stroke.Color,window.Opacity);
        var dpi=VisualTreeHelper.GetDpi(window);
        (int,int,int,int) Pixels(Rect rect)=>((int)Math.Round(rect.Left*dpi.DpiScaleX),(int)Math.Round(rect.Top*dpi.DpiScaleY),
            Math.Max(1,(int)Math.Round(rect.Width*dpi.DpiScaleX)),Math.Max(1,(int)Math.Round(rect.Height*dpi.DpiScaleY)));
        lastPixelBounds=Pixels(from.Bounds);
        bool same=lastPixelBounds==Pixels(target.Bounds) && Math.Abs(from.Radius-target.Radius)<.01 && from.Background==target.Background && from.Stroke==target.Stroke;
        animate=animate && !same;Running=animate;
        var inherited=interrupted?velocity.ToArray():new double[5];
        progress.ProgressChanged=null;progress.BeginAnimation(HudProgressDriver.ValueProperty,null);progress.Value=0;
        // Whole-window alpha is a user preference, never the entrance/exit animation.
        if(Math.Abs(window.Opacity-target.Opacity)>.0001)
        {window.Opacity=Math.Clamp(target.Opacity,0,1);OpacityApplications++;}
        if(!animate){Finish();return;}
        double duration=Math.Clamp(milliseconds,40,1000)/1000;
        double[] start=[from.Bounds.Left,from.Bounds.Top,from.Bounds.Width,from.Bounds.Height,from.Radius];
        double[] end=[target.Bounds.Left,target.Bounds.Top,target.Bounds.Width,target.Bounds.Height,target.Radius];
        Color Blend(Color a,Color b,double t)=>Color.FromArgb((byte)Math.Clamp(a.A+(b.A-a.A)*t,0,255),
            (byte)Math.Clamp(a.R+(b.R-a.R)*t,0,255),(byte)Math.Clamp(a.G+(b.G-a.G)*t,0,255),(byte)Math.Clamp(a.B+(b.B-a.B)*t,0,255));
        progress.ProgressChanged=t=>
        {
            if(version!=Generation)return;
            GeometryFrames++;
            var values=frameValues;
            for(int i=0;i<5;i++)
            {var sample=HudMotionCurve.Sample(start[i],end[i],inherited[i],duration,t,expanding);values[i]=sample.Value;velocity[i]=sample.Velocity;}
            applyingVisual=true;
            try
            {
                ApplyBounds(new(values[0],values[1],Math.Max(1,values[2]),Math.Max(1,values[3])));
                window.SetValue(CornerProperty,Math.Max(0,values[4]));
            }
            finally { applyingVisual=false; }
            RefreshShape();
            double blend=Math.Clamp(HudMotionCurve.Sample(0,1,0,duration,t,expanding).Value,0,1);
            background.Color=Blend(from.Background,target.Background,blend);stroke.Color=Blend(from.Stroke,target.Stroke,blend);
        };
        var animation=new DoubleAnimation(0,1,TimeSpan.FromSeconds(duration)) { BeginTime=TimeSpan.FromMilliseconds(interrupted?0:Math.Max(0,delay)) };
        Timeline.SetDesiredFrameRate(animation,(RenderCapability.Tier>>16)<2?30:60);
        animation.Completed+=(_,_)=>{if(version==Generation)Finish();};
        progress.BeginAnimation(HudProgressDriver.ValueProperty,animation);
    }
    internal void Finish()
    {
        if(Target==null)return;
        long version=++Generation;Running=true;var target=Target;
        progress.ProgressChanged=null;progress.BeginAnimation(HudProgressDriver.ValueProperty,null);
        applyingVisual=true;
        try { ApplyBounds(target.Bounds);window.SetValue(CornerProperty,target.Radius); }
        finally { applyingVisual=false; }
        if(Generation!=version)return;
        background.Color=target.Background;stroke.Color=target.Stroke;
        if(Generation!=version)return;
        window.UpdateLayout();RefreshShape();Array.Clear(velocity);
        Running=false;Settled?.Invoke();
    }
    internal void RefreshShape()
    {
        if(shape==null || applyingVisual)return;
        // WM_SIZE updates the effective dimensions before deferred layout updates ActualWidth.
        // Clip to the current HWND dimensions, not the previous arranged content size.
        var size=new Size(Math.Max(1,window.Width),Math.Max(1,window.Height));
        double radius=(double)window.GetValue(CornerProperty);
        var current=(size,radius,VisualTreeHelper.GetDpi(window).DpiScaleX);if(lastShape==current)return;
        lastShape=current;ShapeUpdates++;shape(size,radius);
    }
    private void ApplyBounds(Rect bounds)
    {
        nint hwnd=new WindowInteropHelper(window).Handle;
        if(hwnd==0){window.Width=bounds.Width;window.Height=bounds.Height;window.Left=bounds.Left;window.Top=bounds.Top;return;}
        var dpi=VisualTreeHelper.GetDpi(window);
        var pixels=((int)Math.Round(bounds.Left*dpi.DpiScaleX),(int)Math.Round(bounds.Top*dpi.DpiScaleY),
            Math.Max(1,(int)Math.Round(bounds.Width*dpi.DpiScaleX)),Math.Max(1,(int)Math.Round(bounds.Height*dpi.DpiScaleY)));
        if(lastPixelBounds==pixels)return;
        if(Native.SetWindowPos(hwnd,0,pixels.Item1,pixels.Item2,pixels.Item3,pixels.Item4,0x214))
        {lastPixelBounds=pixels;NativeBoundsUpdates++;}
    }
    internal void Place(Rect bounds)=>Redirect(new(bounds,(double)window.GetValue(CornerProperty),background.Color,stroke.Color,window.Opacity),false);
    internal void Freeze()
    {
        Array.Clear(velocity);
        Place(new Rect(window.Left,window.Top,window.Width,window.Height));
    }
}

// Position AND velocity are continuous when a running animation is redirected.
// No timer/render loop: evaluated only by the finite WPF progress clock.
internal static class HudMotionCurve
{
    internal static (double Value,double Velocity) Sample(double start,double end,double initialVelocity,double duration,double t,bool spring)
    {
        t=Math.Clamp(t,0,1);duration=Math.Max(.001,duration);
        double s,ds;
        if(spring)
        {
            static double Step(double x)=>1-Math.Exp(-10*x)*(Math.Cos(8*x)+1.25*Math.Sin(8*x));
            double norm=Step(1),tail=20.5*Math.Exp(-10)*Math.Sin(8)/norm;
            s=Step(t)/norm-tail*t*t*(t-1);
            ds=20.5*Math.Exp(-10*t)*Math.Sin(8*t)/norm-tail*(3*t*t-2*t);
        }
        else{s=t*t*(3-2*t);ds=6*t*(1-t);}
        double h=t*(1-t)*(1-t),dh=1-4*t+3*t*t;
        return(start+(end-start)*s+initialVelocity*duration*h,(end-start)*ds/duration+initialVelocity*dh);
    }
}

internal sealed class HudProgressDriver : Animatable
{
    internal static readonly DependencyProperty ValueProperty=DependencyProperty.Register(nameof(Value),typeof(double),typeof(HudProgressDriver),new PropertyMetadata(0d,(d,e)=>((HudProgressDriver)d).ProgressChanged?.Invoke((double)e.NewValue)));
    internal Action<double>? ProgressChanged;
    internal double Value{get=>(double)GetValue(ValueProperty);set=>SetValue(ValueProperty,value);}
    protected override Freezable CreateInstanceCore()=>new HudProgressDriver();
}
