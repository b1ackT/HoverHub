using System.Globalization;
namespace HoverHub.Core;

// Conditional indicators disappear on completion. Only accept a recent near-zero
// countdown in the same valid vehicle/map, never a disconnected or invalid frame.
public sealed class WarThunderRepairTracker
{
    private bool armed;
    private double remaining;
    private DateTimeOffset last;
    private string vehicle="",map="";
    public bool Observe(WarThunderSnapshot s)
    {
        bool usable=s.Vehicle.Valid && s.Connected && s.MissionStatus is not("success" or "fail" or "waiting")
            &&s.Endpoints.Any(e=>e.Name=="indicators"&&e.State=="available");
        bool continuous=usable && s.Vehicle.Type==vehicle && s.MapKey==map
            && s.Time>=last && s.Time-last<TimeSpan.FromSeconds(3);
        var values=s.IndicatorValues;
        string? flag=values?.GetValueOrDefault("is_repairing");
        bool flagKnown=double.TryParse(flag,NumberStyles.Float,CultureInfo.InvariantCulture,out double numeric)&&numeric is 0 or 1;
        bool active=flagKnown&&numeric==1;
        bool hasTime=double.TryParse(values?.GetValueOrDefault("repair_time"),NumberStyles.Float,CultureInfo.InvariantCulture,out double seconds) && double.IsFinite(seconds) && seconds>=0;
        double elapsed=(s.Time-last).TotalSeconds;
        bool completed=armed && continuous && (hasTime&&seconds==0
            ||!active&&!hasTime&&remaining<=Math.Min(4,Math.Max(2,elapsed+1)));
        armed=usable && (!flagKnown||active) && hasTime && seconds>0;
        remaining=seconds;last=s.Time;vehicle=s.Vehicle.Type;map=s.MapKey;
        return completed;
    }
}
