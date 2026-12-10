namespace HoverHub.Core;
public sealed record AdaptiveMapView(double CenterX,double CenterY,double SpanMeters,string Mode)
{
    public static AdaptiveMapView? Resolve(WarThunderSnapshot? s,string? phase,ReturnFrame? route,double combatRadiusKm=40)
    {
        if(s is not{OwnPositionAvailable:true,RunwayBounds:{Valid:true} b,Player:{} p})return null;
        double w=b.MaxX-b.MinX,h=b.MaxY-b.MinY,full=Math.Max(w,h);
        if(phase is "RTB" or "APPROACHING"&&route is{Available:true,Target:{} target})
        {
            double tx=(target.X-b.MinX)/w,ty=(target.Y-b.MinY)/h;
            // Both endpoints fit even in an isometric view; preserve the world route.
            return new((p.X+tx)/2,(p.Y+ty)/2,Math.Max(phase=="APPROACHING"?5000:10000,Math.Max(Math.Abs(tx-p.X)*w,Math.Abs(ty-p.Y)*h)*1.65),phase);
        }
        if(phase=="ENGAGING")return new(p.X,p.Y,Math.Clamp(combatRadiusKm,5,100)*2000,"ENGAGING");
        if(phase=="CLIMBING")return new(.5,.5,full*1.12,"CLIMBING");
        return new(.5,.5,full*1.08,"全局");
    }
}
