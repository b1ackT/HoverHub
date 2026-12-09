namespace HoverHub.Core;

public sealed record InformationRule(string Level = "basic", double Seconds = 6)
{
    public bool IsValid => Level is "basic" or "important" or "ignore" && double.IsFinite(Seconds) && Seconds is >= 1 and <= 120;
}
public sealed class InformationEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Source { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Level { get; set; } = "basic";
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Shown { get; set; }
    public DateTimeOffset? Expires { get; set; }
    public double Seconds { get; set; } = 6;
    public int Count { get; set; } = 1;
    public bool Dismissed { get; set; }
    public bool Unread { get; set; }
}
public sealed class InformationCenter
{
    private readonly List<InformationEntry> history = [];
    public IReadOnlyList<InformationEntry> History => history;
    public long Revision { get; private set; }
    public InformationEntry Publish(string category, string source, string title, string body, InformationRule rule, DateTimeOffset now)
    {
        if (!rule.IsValid) throw new ArgumentException("Invalid information rule.");
        if (rule.Level != "ignore") Revision++;
        static string Limit(string text, int maximum) => new((text ?? "").Where(c => !char.IsControl(c) || c is '\n' or '\t').Take(maximum).ToArray());
        category = Limit(category, 40); source = Limit(source, 160); title = Limit(title, 1024); body = Limit(body, 16384);
        var duplicate = history.LastOrDefault(x => !x.Dismissed && x.Source == source && x.Title == title && x.Body == body && x.Level == rule.Level && now >= x.Created && now - x.Created < TimeSpan.FromSeconds(2));
        if (duplicate != null) { duplicate.Count++; duplicate.Unread = rule.Level != "ignore"; return duplicate; }
        var entry = new InformationEntry { Category = category, Source = source, Title = title, Body = body, Level = rule.Level, Seconds = rule.Seconds, Created = now, Unread = rule.Level != "ignore" };
        history.Add(entry);
        while (history.Count > 200) { int index = history.FindIndex(x => x.Level != "important" || x.Dismissed); history.RemoveAt(index >= 0 ? index : 0); }
        return entry;
    }
    public InformationEntry[] Active(DateTimeOffset now, int maximum, bool promote = true)
    {
        maximum = Math.Clamp(maximum, 1, 5);
        foreach (var entry in history.Where(x => x.Expires <= now)) entry.Dismissed = true;
        var active = history.Where(x => x.Level == "important" && !x.Dismissed && x.Shown != null).ToList();
        foreach (var entry in active.Skip(maximum)) { entry.Shown = null; entry.Expires = null; }
        active = active.Take(maximum).ToList();
        if (promote)
            foreach (var entry in history.Where(x => x.Level == "important" && !x.Dismissed && x.Shown == null))
            {
                if (active.Count >= maximum) break;
                entry.Shown = now; entry.Expires = now.AddSeconds(entry.Seconds); active.Add(entry);
            }
        return active.Take(maximum).ToArray();
    }
    public void Dismiss(string id) { var entry = history.FirstOrDefault(x => x.Id == id); if (entry != null) entry.Dismissed = true; }
    public void MarkRead(string? source = null)
    { foreach (var entry in history.Where(x => source == null || x.Source == source)) { entry.Unread = false; entry.Dismissed = true; } }
    public void Clear() => history.Clear();
    public void RemoveLegacyFeedback()
    { if(history.RemoveAll(x=>x.Category is "copilot-aircraft" or "kill" or "feedback" or "combat-feedback")>0)Revision++; }
    public void Restore(IEnumerable<InformationEntry> entries)
    {
        history.Clear();
        Revision++;
        foreach (var entry in entries.TakeLast(200))
            if (entry.Id is { Length: > 0 and <= 64 } && entry.Source?.Length <= 160 && entry.Title?.Length <= 1024 && entry.Body?.Length <= 16384 &&
                new InformationRule(entry.Level, entry.Seconds).IsValid)
            { entry.Dismissed = true; if (entry.Level == "ignore") entry.Unread = false; history.Add(entry); }
    }
}
