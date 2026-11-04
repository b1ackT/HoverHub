namespace HoverHub.Core;

// Read once, then count down. Reflow can lengthen reading without restarting a notice.
public sealed class CapsuleNoticeClock
{
    public string Identity { get; private set; } = "";
    public DateTimeOffset Started { get; private set; }
    public double ReadingSeconds { get; private set; }
    public double DwellSeconds { get; private set; }
    public DateTimeOffset ReadingUntil => Started.AddSeconds(ReadingSeconds);
    public DateTimeOffset Until => ReadingUntil.AddSeconds(DwellSeconds);
    public void Configure(string identity, DateTimeOffset now, double distance, double speed, double dwell)
    {
        if (!double.IsFinite(distance) || !double.IsFinite(speed) || !double.IsFinite(dwell) || speed <= 0 || distance < 0 || dwell is < 1 or > 120) throw new ArgumentException("Invalid notification timing");
        double read = distance > 1 ? .8 + distance / speed + .6 : 0;
        if (Identity != identity) { Identity = identity; Started = now; ReadingSeconds = read; DwellSeconds = dwell; }
        else ReadingSeconds = Math.Max(ReadingSeconds,read);
    }
    public double Offset(double distance, double speed, DateTimeOffset now) => Math.Clamp(((now-Started).TotalSeconds-.8)*speed,0,Math.Max(0,distance));
    public double Remaining(DateTimeOffset now) => Identity.Length == 0 ? 0 : Math.Clamp((Until-now).TotalSeconds / DwellSeconds,0,1);
    public void Clear() => Identity = "";
}
