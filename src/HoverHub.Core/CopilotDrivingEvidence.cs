namespace HoverHub.Core;

// Public telemetry can remain valid/running in the hangar. This is evidence of
// usable driving data, not an assertion about the game's actual screen or scene.
public static class CopilotDrivingEvidence
{
    public static bool Available(WarThunderSnapshot? s,DateTimeOffset now)
    {
        if(s==null||!s.Connected||s.Time>now.AddSeconds(1)||now-s.Time>TimeSpan.FromSeconds(2)||s.MissionStatus is "success" or "fail" or "waiting")return false;
        if(s.Vehicle is{Valid:true,Army:"tank"})return GroundReading.Read(s,now).Valid;
        var f=WarThunderFlight.Read(s);
        if(!WarThunderFlight.Available(s)||now-(s.StateTime??s.Time)>TimeSpan.FromSeconds(1.5)||f.Altitude==null||f.Ias is not>=0||f.Tas is not>=0||f.Climb==null)return false;
        // Observed post-match residue: valid state, zero fuel/speed, no self/map.
        // Missing fuel is Unknown. Do not reject normal map-less airborne data,
        // an actual out-of-fuel glide, or a mapped aircraft stopped on the runway.
        return !(f.Fuel is 0&&f.Ias<1&&f.Tas<1&&!s.OwnPositionAvailable&&s.Objects.Length==0);
    }
}
