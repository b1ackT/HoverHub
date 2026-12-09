using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace HoverHub.App;

// Alpha belongs to background/stroke paints. Never lower a Window or content
// container's Opacity: text, images, video and controls stay readable.
internal static class SurfaceTransparency
{
    private sealed record Original(Brush Brush);
    private static readonly ConditionalWeakTable<Brush,Original> originals=new();
    private static Func<double> amount=()=>1;
    private static Func<Window,double>? resolve;
    private static readonly ConditionalWeakTable<Window,object> hooked=new();
    private static bool registered;
    internal static void Initialize(Func<double> alpha,Func<Window,double>? windowAlpha=null)
    {
        amount=alpha;resolve=windowAlpha;if(registered)return;registered=true;
        EventManager.RegisterClassHandler(typeof(FrameworkElement),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>
        {
            if(sender is not DependencyObject d)return;var w=Window.GetWindow(d);ApplyOne(d,w!=null?resolve?.Invoke(w)??amount():amount());
            if(d is Window window && !hooked.TryGetValue(window,out var existingHook))
            {hooked.Add(window,new());window.MouseEnter+=(_,_)=>Apply(window,resolve?.Invoke(window)??amount());window.MouseLeave+=(_,_)=>Apply(window,resolve?.Invoke(window)??amount());}
        }));
    }
    private static Brush? Paint(Brush? brush,double alpha)
    {
        if(brush==null)return null;var original=originals.TryGetValue(brush,out var old)?old.Brush:brush;
        var result=original.CloneCurrentValue();result.Opacity=original.Opacity*Math.Clamp(alpha,0,1);originals.Add(result,new(original));return result;
    }
    private static void ApplyOne(DependencyObject node,double alpha)
    {
        if(node is Window window)window.Opacity=1;
        if(node is Border b)
        {
            if(b.Name=="CapsuleProgressBackgroundFill")return; // Component applies its own paint alpha on each progress update.
            if(b.Name=="ShellBorder")
            {if(b.Background is{IsFrozen:false} bg)bg.Opacity=alpha;if(b.BorderBrush is{IsFrozen:false} line)line.Opacity=alpha;}
            else{b.Background=Paint(b.Background,alpha);b.BorderBrush=Paint(b.BorderBrush,alpha);}
        }
        else if(node is Panel p)p.Background=Paint(p.Background,alpha);
        else if(node is Control c){c.Background=Paint(c.Background,alpha);c.BorderBrush=Paint(c.BorderBrush,alpha);}
    }
    internal static void Apply(DependencyObject node,double alpha)
    {ApplyOne(node,alpha);for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)Apply(VisualTreeHelper.GetChild(node,i),alpha);}
}
