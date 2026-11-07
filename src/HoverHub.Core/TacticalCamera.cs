namespace HoverHub.Core;

public sealed record TacticalCamera(double Zoom=1,double Yaw=25,double Pitch=45,double Roll=0,bool FollowPlayer=true)
{
    public TacticalCamera Normalized()=>new(
        double.IsFinite(Zoom)?Math.Clamp(Zoom,.25,12):1,
        double.IsFinite(Yaw)?(Yaw%360+360)%360:25,
        double.IsFinite(Pitch)?Math.Clamp(Pitch,-89,89):45,
        double.IsFinite(Roll)?Math.Clamp(Roll,-180,180):0,FollowPlayer);
    // Three-axis orbit about the chosen world-space pivot; zoom cannot move that pivot.
    public RadarPoint Project(double x,double y,double z,double pivotX,double pivotY,double pivotZ,double scale,double screenX,double screenY)
    {
        var view=this;x-=pivotX;y-=pivotY;z-=pivotZ;
        double a=view.Yaw*Math.PI/180,e=view.Pitch*Math.PI/180,r=view.Roll*Math.PI/180;
        double xx=x*Math.Cos(a)-y*Math.Sin(a),yy=x*Math.Sin(a)+y*Math.Cos(a);
        double rx=xx*Math.Cos(r)+z*Math.Sin(r),rz=-xx*Math.Sin(r)+z*Math.Cos(r);
        return new(screenX+scale*view.Zoom*rx,screenY+scale*view.Zoom*(yy*Math.Sin(e)-rz*Math.Cos(e)));
    }
}
