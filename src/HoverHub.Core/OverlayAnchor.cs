namespace HoverHub.Core;
public static class OverlayAnchor
{
    public static (double X,double Y) Resolve(double left,double top,double width,double height,double windowWidth,double windowHeight,double x,double y)
        =>(left+Math.Clamp(x,0,1)*Math.Max(0,width-windowWidth),top+Math.Clamp(y,0,1)*Math.Max(0,height-windowHeight));
}
