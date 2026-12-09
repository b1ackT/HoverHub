namespace HoverHub.Core;

/// <summary>Confirmed own death only. A valid wreck frame is never sufficient to resume a sortie.</summary>
public sealed class CombatSortieGate
{
    private int observedDeath;
    private bool invalidSeen;
    private string deathMap="",deathVehicle="";
    private (double X,double Y)? deathPosition;
    public bool Dead {get;private set;}
    public bool JustResumed {get;private set;}
    public void Reset(int revision){observedDeath=revision;Dead=false;invalidSeen=false;deathPosition=null;JustResumed=false;}
    public bool Update(WarThunderSnapshot? s,bool telemetryValid,int revision)
    {
        JustResumed=false;
        if(revision!=observedDeath){observedDeath=revision;Dead=true;invalidSeen=false;deathMap=s?.MapKey??"";deathVehicle=s?.Vehicle.Type??"";deathPosition=s is{OwnPositionAvailable:true,RunwayBounds:{Valid:true}}?s.RunwayBounds.Meters(s.Player!.X,s.Player.Y):null;return false;}
        if(!Dead)return telemetryValid;
        if(!telemetryValid)invalidSeen=true;
        if(!telemetryValid||s is not{OwnPositionAvailable:true,RunwayBounds:{Valid:true}})return false;
        var p=s.RunwayBounds.Meters(s.Player!.X,s.Player.Y);
        bool moved=deathPosition is{} before&&double.Hypot(p.X-before.X,p.Y-before.Y)>3000;
        if(invalidSeen||moved||deathMap.Length>0&&s.MapKey.Length>0&&s.MapKey!=deathMap||deathVehicle.Length>0&&s.Vehicle.Valid&&s.Vehicle.Type.Length>0&&s.Vehicle.Type!=deathVehicle){Dead=false;JustResumed=true;return true;}
        return false;
    }
}
