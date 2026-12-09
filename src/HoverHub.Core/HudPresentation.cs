namespace HoverHub.Core;

public sealed record HudNotice(string Id, string Category, string Source, string Title, string Body,
    int Priority, DateTimeOffset Until, long Sequence)
{ public bool Transient {get;init;} }

// One latest value per channel. History lives in InformationCenter, never in an animation queue.
public sealed class HudPresentation
{
    private readonly Dictionary<string, HudNotice> channels = [];
    private long sequence;
    public IReadOnlyCollection<HudNotice> Items => channels.Values;
    public HudNotice Submit(string id, string category, string source, string title, string body, bool important,
        double seconds, DateTimeOffset now)
    {
        if (!double.IsFinite(seconds) || seconds is < 1 or > 120) throw new ArgumentException("Invalid dwell.");
        string channel = category switch { "music" => "music", "volume" => "volume", "kill"=>"combat", "system-state" or "operation" => "state", _ => "message" };
        int priority = channel switch { "combat"=>110, "music" => 50, "volume" => 70, "state" => category == "operation" ? 10 : 40, _ => important ? 100 : 60 };
        var notice = new HudNotice(id, category, source, title, body, priority, now.AddSeconds(seconds), ++sequence);
        channels[channel] = notice; return notice;
    }
    public HudNotice? Current(DateTimeOffset now)
    {
        foreach (string key in channels.Where(x => x.Value.Until <= now).Select(x => x.Key).ToArray()) channels.Remove(key);
        return channels.Values.OrderByDescending(x => x.Priority).ThenByDescending(x => x.Sequence).FirstOrDefault();
    }
    public HudNotice SubmitFeedback(string source,string title,string body,double seconds,DateTimeOffset now,bool combat=false)
    {
        if(!double.IsFinite(seconds)||seconds is<.4 or>3)throw new ArgumentException("即时提示停留范围 0.4–3 秒");
        var until=now.AddSeconds(seconds);var previous=channels.GetValueOrDefault("feedback");
        double extra=Math.Max(0,(until-(previous?.Until>now?previous.Until:now)).TotalSeconds);
        foreach(var p in channels.Where(p=>!p.Value.Transient&&p.Value.Until>now).ToArray())channels[p.Key]=p.Value with{Until=p.Value.Until.AddSeconds(extra)};
        var notice=new HudNotice(Guid.NewGuid().ToString("N"),combat?"combat-feedback":"feedback",source,title,body,combat?115:105,until,++sequence){Transient=true};channels["feedback"]=notice;return notice;
    }
    public void Remove(string id)
    { foreach (string key in channels.Where(x => x.Value.Id == id).Select(x => x.Key).ToArray()) channels.Remove(key); }
    public void ClearFeedback()=>channels.Remove("feedback");
    public void Clear() => channels.Clear();
    public void ExtendUntil(string id, DateTimeOffset until)
    {
        foreach (var pair in channels.Where(x => x.Value.Id == id && x.Value.Until < until).ToArray())
            channels[pair.Key] = pair.Value with { Until = until };
    }
}
