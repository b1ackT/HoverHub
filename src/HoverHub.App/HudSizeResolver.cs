using System.Windows;
using System.Windows.Data;

namespace HoverHub.App;

internal enum HudSizePolicy { AdaptiveContent, StableTemplate, Progressive }
internal sealed record HudSizeRequest(HudSizePolicy Policy, Size Available, double PreferredWidth,
    double MinWidth=260, double MaxWidth=640, double MinHeight=48, double MaxHeight=640, double DpiScale=1);
internal sealed record HudSizeDecision(Size Size, Size Measured, bool ScrollRequired, HudSizePolicy Policy);

// Pure layout decision: no Window writes, timers, SizeToContent, or dependence on ActualWidth.
internal static class HudSizeResolver
{
    internal static HudSizeDecision Resolve(FrameworkElement content,HudSizeRequest request)
    {
        static double Finite(double value,double fallback)=>double.IsFinite(value) && value>0?value:fallback;
        double maxWidth=Math.Max(1,Math.Min(Finite(request.MaxWidth,640),Finite(request.Available.Width,640)));
        double minWidth=Math.Min(maxWidth,Finite(request.MinWidth,260));
        double maxHeight=Math.Max(1,Math.Min(Finite(request.MaxHeight,640),Finite(request.Available.Height,640)));
        double minHeight=Math.Min(maxHeight,Finite(request.MinHeight,48));
        double preferred=Math.Clamp(Finite(request.PreferredWidth,minWidth),minWidth,maxWidth);
        double width=request.Policy==HudSizePolicy.StableTemplate?preferred:maxWidth;
        PrepareBindings(content);
        content.Width=double.NaN;
        content.InvalidateMeasure();content.Measure(new Size(width,double.PositiveInfinity));
        if(request.Policy!=HudSizePolicy.StableTemplate)
        {
            double measured=Finite(content.DesiredSize.Width,minWidth);
            // A small width quantum prevents tiny text changes from moving the shell edge.
            width=Math.Clamp(Math.Ceiling(measured/8)*8,minWidth,maxWidth);
        }
        // Width excludes Margin in WPF, while DesiredSize includes it. Otherwise the
        // right-hand controls are arranged beyond the HWND even when Measure looks bounded.
        content.Width=Math.Max(0,width-content.Margin.Left-content.Margin.Right);
        content.InvalidateMeasure();content.Measure(new Size(width,double.PositiveInfinity));
        var natural=content.DesiredSize;
        double scale=Finite(request.DpiScale,1);
        double Snap(double value,double limit)=>Math.Min(limit,Math.Ceiling(value*scale)/scale);
        var size=new Size(Snap(width,maxWidth),Snap(Math.Clamp(Finite(natural.Height,minHeight)+2,minHeight,maxHeight),maxHeight));
        return new(size,natural,natural.Height+2>maxHeight+.5,request.Policy);
    }

    internal static void PrepareBindings(DependencyObject root)
    {
        if(root is FrameworkElement element)element.ApplyTemplate();
        var properties=new List<DependencyProperty>();var values=root.GetLocalValueEnumerator();
        while(values.MoveNext())properties.Add(values.Current.Property);
        foreach(var property in properties)BindingOperations.GetBindingExpression(root,property)?.UpdateTarget();
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())PrepareBindings(child);
    }

    // Resting module grids and the control centre already have measured/persisted
    // template dimensions. They share the same work-area and physical-pixel limits.
    internal static Size FitMeasured(Size measured,Size available,double dpi)
    {
        double scale=double.IsFinite(dpi) && dpi>0?dpi:1;
        double Fit(double value,double limit)=>Math.Min(Math.Max(1,limit),Math.Ceiling(Math.Clamp(value,1,Math.Max(1,limit))*scale)/scale);
        return new Size(Fit(measured.Width,available.Width),Fit(measured.Height,available.Height));
    }

    internal static Rect Anchor(Rect resting,Size size,Rect work,double margin=4)
    {
        // Decide docking from the resting capsule, never from a transient expanded rectangle.
        double x=resting.Left-work.Left<24?resting.Left:work.Right-resting.Right<24?resting.Right-size.Width:resting.Left+(resting.Width-size.Width)/2;
        double y=work.Bottom-resting.Bottom<24 && resting.Top-work.Top>24?resting.Bottom-size.Height:resting.Top;
        double inset=Math.Min(margin,Math.Min(work.Width,work.Height)/2);
        double left=work.Left+(resting.Left-work.Left<24?0:inset),right=work.Right-(work.Right-resting.Right<24?0:inset);
        double top=work.Top+(resting.Top-work.Top<24?0:inset),bottom=work.Bottom-(work.Bottom-resting.Bottom<24?0:inset);
        return new Rect(Math.Clamp(x,left,Math.Max(left,right-size.Width)),
            Math.Clamp(y,top,Math.Max(top,bottom-size.Height)),size.Width,size.Height);
    }
}
