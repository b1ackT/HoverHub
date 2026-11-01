namespace HoverHub.Core;
public readonly record struct RadarPoint(double X,double Y);

// Visual interpolation between observed positions only: never predicts hidden motion.
public sealed class RadarMotion
{
    private sealed record Move(RadarPoint From,RadarPoint To,DateTimeOffset Start,double Milliseconds);
    private readonly Dictionary<string,Move> moves = [];
    public void Observe(string key,double x,double y,DateTimeOffset now,double milliseconds,bool animate)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        var to = new RadarPoint(x,y);
        if (!animate) { moves[key] = new(to,to,now,0); return; }
        if (!moves.TryGetValue(key,out var old)) { moves[key] = new(to,to,now,0); return; }
        if (Math.Abs(old.To.X-x) + Math.Abs(old.To.Y-y) < .00001) return;
        moves[key] = new(Position(key,now,old.To),to,now,animate ? Math.Clamp(milliseconds,50,180) : 0);
    }
    public RadarPoint Position(string key,DateTimeOffset now,RadarPoint fallback)
    {
        if (!moves.TryGetValue(key,out var move)) return fallback;
        double t = move.Milliseconds <= 0 ? 1 : Math.Clamp((now-move.Start).TotalMilliseconds/move.Milliseconds,0,1);
        if (t >= 1) return move.To;
        if (t <= 0) return move.From;
        return new(move.From.X+(move.To.X-move.From.X)*t,move.From.Y+(move.To.Y-move.From.Y)*t);
    }
    public RadarPoint Latest(string key,RadarPoint fallback) => moves.TryGetValue(key,out var move) ? move.To : fallback;
    public bool Active(DateTimeOffset now) => moves.Values.Any(x => x.Milliseconds > 0 && now < x.Start.AddMilliseconds(x.Milliseconds));
    public void Retain(IEnumerable<string> keys) { var active = keys.ToHashSet(); foreach(var key in moves.Keys.Where(x => !active.Contains(x)).ToArray()) moves.Remove(key); }
    public void Clear() => moves.Clear();
}
