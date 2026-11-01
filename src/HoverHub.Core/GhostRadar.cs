namespace HoverHub.Core;

public sealed record RadarObservation(string? Id, double X, double Y, bool ConfirmedEnemy);
public sealed record RadarKill(string Id, string Target, bool PlayerKill);
public sealed record RadarFrame(DateTimeOffset Time, string Session, bool Connected, RadarObservation[] Targets, RadarKill[] Kills, bool NewSortie = false, double OriginX = 0, double OriginY = 0, double Radius = 1);
public sealed record RadarOptions(double GhostSeconds = 8, double NearEnter = .35, double NearExit = .45, double AlertCooldownSeconds = 5);
public sealed class RadarContact
{
    public string Key { get; init; } = "";
    public string? SourceId { get; init; }
    public double X { get; set; }
    public double Y { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    public DateTimeOffset FirstSeen { get; set; }
    public DateTimeOffset? Lost { get; set; }
    public bool Near { get; set; }
}
public sealed record RadarEvent(DateTimeOffset Time, string Kind, string Target);
public sealed class GhostRadar
{
    private readonly List<RadarContact> contacts = [];
    private readonly HashSet<string> killIds = [];
    private readonly List<RadarEvent> kills = [];
    private string session = "";
    private DateTimeOffset lastTime, lastAlert;
    public bool Connected { get; private set; }
    public int Streak { get; private set; }
    public bool StreakConfirmed { get; private set; }
    public IReadOnlyList<RadarContact> Contacts => contacts;
    public IReadOnlyList<RadarEvent> Kills => kills;
    public string Session => session;
    public RadarEvent[] Apply(RadarFrame frame, RadarOptions options)
    {
        if (!double.IsFinite(options.GhostSeconds) || options.GhostSeconds is < 0 or > 60 || !double.IsFinite(options.NearEnter) || options.NearEnter is < .05 or > 1 || !double.IsFinite(options.NearExit) || options.NearExit <= options.NearEnter || options.NearExit > 1.5 || !double.IsFinite(options.AlertCooldownSeconds) || options.AlertCooldownSeconds is < 0 or > 60)
            throw new ArgumentException("Invalid radar options.");
        if (!double.IsFinite(frame.OriginX) || !double.IsFinite(frame.OriginY) || Math.Abs(frame.OriginX) > 1 || Math.Abs(frame.OriginY) > 1 || !double.IsFinite(frame.Radius) || frame.Radius is <= 0 or > 2) throw new ArgumentException("Invalid radar frame origin/radius.");
        if (frame.Time < lastTime) return [];
        if (frame.Session != session)
        { Clear(); session = frame.Session; }
        lastTime = frame.Time;
        if (!frame.Connected) { Connected = false; return []; } // Freeze: missing transport is not loss of every target.
        if (!Connected) contacts.Clear();
        Connected = true;
        if (frame.NewSortie) { Streak = 0; StreakConfirmed = true; contacts.Clear(); }
        var events = new List<RadarEvent>(); var matched = new HashSet<string>();
        foreach (var observation in frame.Targets.Take(128).Where(x => x.ConfirmedEnemy && double.IsFinite(x.X) && double.IsFinite(x.Y) && Math.Abs(x.X) <= 1 && Math.Abs(x.Y) <= 1))
        {
            string? id = observation.Id is { Length: > 0 and <= 128 } ? observation.Id : null;
            var existing = id == null ? null : contacts.FirstOrDefault(x => x.SourceId == id);
            if (existing == null && id == null)
            {
                var candidates = contacts.Where(x => x.SourceId == null && !matched.Contains(x.Key))
                    .Select(x => (Contact: x, Distance: Math.Sqrt(Math.Pow(x.X - observation.X, 2) + Math.Pow(x.Y - observation.Y, 2))))
                    .Where(x => x.Distance < .08).OrderBy(x => x.Distance).ToArray();
                if (candidates.Length == 1) existing = candidates[0].Contact; // Ambiguous objects never become invented tracks.
            }
            if (existing != null && matched.Contains(existing.Key)) continue;
            if (existing == null)
            {
                existing = new RadarContact { Key = Guid.NewGuid().ToString("N"), SourceId = id, FirstSeen = frame.Time };
                contacts.Add(existing); events.Add(new(frame.Time, "contact", id ?? "unidentified"));
            }
            existing.X = observation.X; existing.Y = observation.Y; existing.LastSeen = frame.Time; existing.Lost = null;
            double distance = Math.Sqrt(Math.Pow((observation.X - frame.OriginX) / frame.Radius, 2) + Math.Pow((observation.Y - frame.OriginY) / frame.Radius, 2));
            bool entered = !existing.Near && distance <= options.NearEnter;
            existing.Near = existing.Near ? distance < options.NearExit : distance <= options.NearEnter;
            if (entered && frame.Time - lastAlert >= TimeSpan.FromSeconds(options.AlertCooldownSeconds))
            { lastAlert = frame.Time; events.Add(new(frame.Time, "near", id ?? "unidentified")); }
            matched.Add(existing.Key);
        }
        foreach (var contact in contacts.Where(x => !matched.Contains(x.Key))) contact.Lost ??= frame.Time;
        contacts.RemoveAll(x => x.Lost != null && frame.Time - x.Lost >= TimeSpan.FromSeconds(options.GhostSeconds));
        if (contacts.Count > 128) contacts.RemoveRange(0, contacts.Count - 128);
        foreach (var kill in frame.Kills.Take(128).Where(x => x.PlayerKill && x.Id is { Length: > 0 and <= 128 }))
        {
            if (killIds.Count >= 10000 || !killIds.Add(kill.Id)) continue;
            Streak++; var item = new RadarEvent(frame.Time, "kill", new string((kill.Target ?? "").Take(160).ToArray())); kills.Add(item); events.Add(item);
            if (kills.Count > 200) kills.RemoveAt(0);
        }
        return events.ToArray();
    }
    public void InvalidateStreak() => StreakConfirmed = false;
    public void ResetStreak() { Streak = 0; StreakConfirmed = true; }
    public void Clear() { contacts.Clear(); killIds.Clear(); kills.Clear(); Streak = 0; StreakConfirmed = false; Connected = false; session = ""; lastTime = lastAlert = default; }
}
