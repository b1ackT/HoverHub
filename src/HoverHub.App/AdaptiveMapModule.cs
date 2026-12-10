using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private AdaptiveMapView? adaptiveMapView;
    private DateTimeOffset manualMapUntil,lastAdaptiveMap;
    private string adaptiveMapKey="";
    private void UpdateAdaptiveMap()
    {
        var now=DateTimeOffset.UtcNow;var s=warThunderEnabled?warThunderSnapshot:null;
        var target=preferences.AdaptiveMapCamera&&now>=manualMapUntil&&!minimapEditing&&minimapWindow?.Surface.StudyEditing!=true&&minimapWindow?.GuideMode!=true?AdaptiveMapView.Resolve(s,PolicyPhase,Volatile.Read(ref returnFrame),preferences.CombatMapRadiusKm):null;
        if(target==null||s?.MapKey!=adaptiveMapKey){adaptiveMapView=target;adaptiveMapKey=s?.MapKey??"";}
        else if(adaptiveMapView is{} old)
        {
            double alpha=1-Math.Exp(-Math.Clamp((now-lastAdaptiveMap).TotalSeconds,0,1)/.35);
            double L(double a,double b)=>a+(b-a)*alpha;
            adaptiveMapView=target with{CenterX=L(old.CenterX,target.CenterX),CenterY=L(old.CenterY,target.CenterY),SpanMeters=L(old.SpanMeters,target.SpanMeters)};
        }
        else adaptiveMapView=target;
        lastAdaptiveMap=now;tacticalMapPreview.AdaptiveView=adaptiveMapView;minimapWindow?.SetAdaptiveView(adaptiveMapView);
    }
}
