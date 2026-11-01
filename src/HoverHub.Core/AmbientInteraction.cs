namespace HoverHub.Core;

public enum AmbientStage { Hidden, AmbientGlow, EdgePulse, Peek, Detail }
public sealed record AmbientOptions(bool Enabled = false, bool Afterglow = true, bool Defer = true,
    int DwellMs = 300, int MaximumDelaySeconds = 0);
public sealed record AmbientInput(DateTimeOffset Now, int Pending, long Revision, bool Visible,
    bool Focused, bool TrustedAvailable, bool Busy, bool PointerFree, bool Near, bool Inner, bool OverPanel);

// Presentation is deliberately independent from unread state. No idle-duration inference of safety.
public sealed class AmbientInteraction
{
    public AmbientStage Stage { get; private set; }
    public bool Pinned { get; private set; }
    public bool Deferred { get; private set; }
    private long deliveredRevision;
    private DateTimeOffset? innerSince, pendingSince;
    private DateTimeOffset pulseUntil, retreatUntil, lastNear;
    private bool opened;
    public void Open() => opened = true;
    public void Pin(bool value) => Pinned = value;
    public void Retreat(DateTimeOffset now) { opened = false; Pinned = false; innerSince = null; retreatUntil = now.AddSeconds(2); Stage = AmbientStage.Hidden; }
    public AmbientStage Tick(AmbientOptions options, AmbientInput input)
    {
        if (!options.Enabled || !input.Visible || input.Pending == 0)
        { Stage = AmbientStage.Hidden; Deferred = false; innerSince = null; pendingSince = null; opened = false; Pinned = false; return Stage; }
        pendingSince ??= input.Now;
        Deferred = options.Defer && input.Focused && !input.TrustedAvailable;
        bool delayDue = options.MaximumDelaySeconds > 0 && input.Now - pendingSince >= TimeSpan.FromSeconds(options.MaximumDelaySeconds);
        if (input.Revision != deliveredRevision && (!Deferred || delayDue))
        { deliveredRevision = input.Revision; pulseUntil = input.Now.AddMilliseconds(900); }
        if (input.Busy && !Pinned && !opened && !input.OverPanel)
        { opened = false; innerSince = null; retreatUntil = input.Now.AddSeconds(1.5); }
        if (opened || Pinned) { Stage = AmbientStage.Detail; return Stage; }
        if (input.PointerFree && input.Now >= retreatUntil)
        {
            if (input.Near || input.OverPanel) lastNear = input.Now;
            if (input.Inner) innerSince ??= input.Now; else innerSince = null;
            if (innerSince != null && input.Now - innerSince >= TimeSpan.FromMilliseconds(Math.Clamp(options.DwellMs, 200, 1000)))
            { Stage = AmbientStage.Detail; return Stage; }
            if (input.Near || input.OverPanel || input.Now - lastNear < TimeSpan.FromMilliseconds(450))
            { Stage = Stage == AmbientStage.Detail ? AmbientStage.Detail : AmbientStage.Peek; return Stage; }
        }
        innerSince = null;
        Stage = input.Now < pulseUntil ? AmbientStage.EdgePulse : options.Afterglow ? AmbientStage.AmbientGlow : AmbientStage.Hidden;
        return Stage;
    }
}
