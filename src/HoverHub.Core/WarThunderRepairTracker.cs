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
        bool continuous=s.Vehicle.Valid && s.Connected && s.Vehicle.Type==vehicle && s.MapKey==map
            && s.Time>=last && s.Time-last<TimeSpan.FromSeconds(3);
        var values=s.IndicatorValues;
        bool active=values?.GetValueOrDefault("is_repairing")=="1" || values?.GetValueOrDefault("is_repairing")=="1.0";
        bool hasTime=double.TryParse(values?.GetValueOrDefault("repair_time"),NumberStyles.Float,CultureInfo.InvariantCulture,out double seconds) && double.IsFinite(seconds) && seconds>=0;
        bool completed=armed && continuous && remaining<=2 && ((!active && !hasTime) || hasTime && seconds==0);
        armed=s.Vehicle.Valid && s.Connected && active && hasTime && seconds>0;
        remaining=seconds;last=s.Time;vehicle=s.Vehicle.Type;map=s.MapKey;
        return completed;
    }
}
