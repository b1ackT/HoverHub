namespace HoverHub.Core;

/// <summary>Confirmed own death only. A valid wreck frame is never sufficient to resume a sortie.</summary>
public sealed class CombatSortieGate
{
    private int observedDeath;
    private bool invalidSeen;
    private string deathMap="",deathVehicle="";
    private (double X,double Y)? deathPosition;
    private WarThunderSnapshot? lastSample;
    private double? deathAltitude,deathFuel;
    private DateTimeOffset? spawnSince;
    private bool hadLive,gap;
    public string EntryReason {get;private set;}="等待驾驶数据";
    public bool Dead {get;private set;}
    public bool JustResumed {get;private set;}
    public void Reset(int revision){observedDeath=revision;Dead=false;invalidSeen=false;deathPosition=null;JustResumed=false;lastSample=null;hadLive=gap=false;spawnSince=null;deathAltitude=deathFuel=null;EntryReason="等待驾驶数据";}
    public bool Update(WarThunderSnapshot? s,bool telemetryValid,int revision)
    {
        JustResumed=false;
        if(revision!=observedDeath){observedDeath=revision;Dead=true;invalidSeen=false;deathMap=s?.MapKey??"";deathVehicle=s?.Vehicle.Type??"";deathPosition=s is{OwnPositionAvailable:true,RunwayBounds:{Valid:true}}?s.RunwayBounds.Meters(s.Player!.X,s.Player.Y):null;var deathFlight=WarThunderFlight.Read(lastSample??s);deathAltitude=deathFlight.Altitude;deathFuel=deathFlight.Fuel;spawnSince=null;return false;}
        var flight=WarThunderFlight.Read(s);var previous=WarThunderFlight.Read(lastSample);
        bool discontinuity=flight.Altitude is{} h&&previous.Altitude is{} old&&lastSample!=null&&s!=null&&s.Time>lastSample.Time&&s.Time-lastSample.Time<TimeSpan.FromSeconds(3)
            &&Math.Abs(h-old)>Math.Max(500,Math.Max(Math.Abs(flight.Climb??0),Math.Abs(previous.Climb??0))*(s.Time-lastSample.Time).TotalSeconds*3+250);
        bool replenished=flight.Fuel is{} fuel&&previous.Fuel is{} oldFuel&&fuel-oldFuel>100;
        bool changedScene=s!=null&&lastSample!=null&&(s.MapKey.Length>0&&lastSample.MapKey.Length>0&&s.MapKey!=lastSample.MapKey
            ||s.Vehicle.Valid&&lastSample.Vehicle.Valid&&s.Vehicle.Type.Length>0&&lastSample.Vehicle.Type.Length>0&&s.Vehicle.Type!=lastSample.Vehicle.Type);
        if(!Dead)
        {
            if(!telemetryValid){if(hadLive)gap=true;return false;}
            if(gap&&(changedScene||replenished||discontinuity)||discontinuity&&replenished){JustResumed=true;EntryReason=gap?"驾驶遥测恢复，且载具／地图／燃油／高度提供新的出击证据":"高度出现不符合垂速的突变，且燃油补充：推测重新出生";}
            hadLive=true;gap=false;lastSample=s;return true;
        }
        if(!telemetryValid)invalidSeen=true;
        if(!telemetryValid){spawnSince=null;return false;}
        bool altitudeSpawn=deathAltitude is{} dh&&flight.Altitude is{} ah&&Math.Abs(ah-dh)>500
            &&(invalidSeen&&flight.Tas>50||deathFuel is{} df&&flight.Fuel is{} af&&af-df>100);
        if(altitudeSpawn)
        {
            spawnSince??=s!.Time;
            if(s!.Time-spawnSince>=TimeSpan.FromSeconds(1)){Dead=false;JustResumed=true;hadLive=true;gap=false;lastSample=s;EntryReason="死亡后高度突变并恢复飞行／补充燃油，持续确认重新出生（推测）";return true;}
        }
        else spawnSince=null;
        if(s is not{OwnPositionAvailable:true,RunwayBounds:{Valid:true}})return false;
        var p=s.RunwayBounds.Meters(s.Player!.X,s.Player.Y);
        bool moved=deathPosition is{} before&&double.Hypot(p.X-before.X,p.Y-before.Y)>3000;
        if(invalidSeen||moved||deathMap.Length>0&&s.MapKey.Length>0&&s.MapKey!=deathMap||deathVehicle.Length>0&&s.Vehicle.Valid&&s.Vehicle.Type.Length>0&&s.Vehicle.Type!=deathVehicle){Dead=false;JustResumed=true;hadLive=true;gap=false;lastSample=s;EntryReason="死亡后地图自机与载具恢复，确认新的驾驶片段";return true;}
        return false;
    }
}
