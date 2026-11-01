namespace HoverHub.Core;

public sealed record CopilotFact(string Id, string Text);
public sealed record CopilotContext(string Game, string Mode, string Scope, int ConfirmedKills,
    int? Streak, int RecentWindowSec, int RecentKills, CopilotFact[] Facts, string UserRequest);
public sealed record CopilotCue(string Id, string Channel, string Text, int Priority, DateTimeOffset Expires);

public sealed class CopilotEvents
{
    private readonly HashSet<string> seen=[];
    private readonly Queue<DateTimeOffset> kills=[];
    private bool primed;
    private string map="";
    public int Count { get; private set; }
    public int Streak { get; private set; }
    public bool StreakKnown { get; private set; }
    public int Duplicates { get; private set; }
    public string Mode { get; private set; }="unknown";
    public string ResetRule { get; set; }="session";
    public int WindowSeconds { get; set; }=60;
    public long Revision { get; private set; }
    public void Reset(bool explicitStreak=false)
    { Count=Streak=Duplicates=0; StreakKnown=explicitStreak; primed=false; map=""; seen.Clear(); kills.Clear(); Revision++; }
    public void ResetStreak() { Streak=0; StreakKnown=true; Revision++; }
    public CopilotCue? Apply(WarThunderSnapshot snapshot,string player,DateTimeOffset now)
    {
        Mode=snapshot.Vehicle.Valid ? snapshot.Vehicle.Army switch { "air"=>"air_battle","tank"=>"ground_battle",_=>"unknown" } : "unknown";
        if(map.Length>0 && snapshot.MapKey.Length>0 && map!=snapshot.MapKey) Reset();
        if(snapshot.MapKey.Length>0) map=snapshot.MapKey;
        if(!snapshot.Endpoints.Any(x=>x.Name=="hudmsg" && x.State=="available")) return null;
        bool initial=!primed; int added=0;
        foreach(var item in snapshot.HudRecords.Where(x=>x.Channel=="damage").OrderBy(x=>x.Id))
        {
            string text=WarThunderClient.NormalizeHudText(item.Message);
            string key=item.Id+":"+item.ServerTime+":"+text;
            if(!seen.Add(key)) { Duplicates++; continue; }
            if(seen.Count>10000) { Reset(); map=snapshot.MapKey; initial=true; seen.Add(key); }
            if(initial) continue;
            if(IsOwnDeath(text,player) && ResetRule=="death") ResetStreak();
            if(!IsOwnKill(text,player)) continue;
            if(ResetRule=="window")
            { if(kills.Count==0 || now-kills.Last()>TimeSpan.FromSeconds(WindowSeconds)) Streak=0; StreakKnown=true; }
            Count++; Streak++; Revision++; added++; kills.Enqueue(now);
            while(kills.Count>512) kills.Dequeue();
        }
        primed=true;
        if(added==0) return null;
        string lead=(Count%3) switch { 1=>"漂亮，拿下一个！",2=>"这一发不错。",_=>"又记录到一次击毁。" };
        string spoken=StreakKnown && Streak is 3 or 5 or 10 ? $"按当前规则，已连续记录{Streak}次击毁，稳住节奏。" : added>1 ? $"又记录到{added}次击毁，本次连接已记录{Count}次。" : lead+$"本次连接已记录{Count}次击毁。";
        return new("kill:"+Revision,"kill",spoken,100,now.AddSeconds(8));
    }
    private static bool IsOwnKill(string text,string player)
    {
        player=WarThunderClient.NormalizeHudText(player).Trim();
        if(player.Length is <1 or >160 || !text.StartsWith(player+" (",StringComparison.Ordinal)) return false;
        return new[] { ") 击毁了 ",") 击落了 " }.Any(separator=>
        { int end=text.IndexOf(separator,player.Length+2,StringComparison.Ordinal); return end>player.Length+2 && text[(end+separator.Length)..].Trim().Length>0; });
    }
    private static bool IsOwnDeath(string text,string player)
    {
        player=WarThunderClient.NormalizeHudText(player).Trim();
        if(player.Length is <1 or >160) return false;
        foreach(string separator in new[] { ") 击毁了 ",") 击落了 " })
        {
            int split=text.IndexOf(separator,StringComparison.Ordinal);
            if(split<0) continue;
            string victim=text[(split+separator.Length)..];
            if(victim.StartsWith(player+" (",StringComparison.Ordinal) && victim.EndsWith(')') && !text.StartsWith(player+" (",StringComparison.Ordinal)) return true;
        }
        return false;
    }
    public CopilotContext Context(DateTimeOffset now,string request="")
    {
        int recent=kills.Count(x=>now-x<=TimeSpan.FromSeconds(60) && x<=now);
        var facts=new List<CopilotFact> { new("connection_kills",$"本次连接已确认记录{Count}次击毁。"),new("recent_kills",$"最近60秒记录了{recent}次击毁。") };
        if(StreakKnown) facts.Add(new("streak",$"当前已确认连杀数为{Streak}。"));
        return new("War Thunder",Mode,"since_connection",Count,StreakKnown ? Streak : null,60,recent,facts.ToArray(),request);
    }
}

// Latest item per channel, bounded and expiring. No FIFO of stale praise.
public sealed class CopilotQueue
{
    private readonly Dictionary<string,CopilotCue> pending=[];
    private DateTimeOffset lastCritical;
    public int Count=>pending.Count;
    public int Dropped { get; private set; }
    public void Submit(CopilotCue cue)
    {
        if(pending.ContainsKey(cue.Channel)) Dropped++;
        if(!pending.ContainsKey(cue.Channel) && pending.Count>=4)
        { var low=pending.Values.MinBy(x=>x.Priority)!; pending.Remove(low.Channel); Dropped++; }
        pending[cue.Channel]=cue;
    }
    public CopilotCue? Take(DateTimeOffset now,bool allowPassive,bool microphone,string activity)
    {
        foreach(var expired in pending.Values.Where(x=>x.Expires<=now).ToArray()) { pending.Remove(expired.Channel); Dropped++; }
        if(microphone) return null;
        var next=pending.Values.Where(x=>x.Priority>=80 || allowPassive).OrderByDescending(x=>x.Priority).FirstOrDefault();
        if(next==null) return null;
        double cooldown=activity=="quiet" ? 4 : activity=="active" ? 1.5 : 2.5;
        if(next.Priority>=100 && now-lastCritical<TimeSpan.FromSeconds(cooldown)) return null;
        pending.Remove(next.Channel); if(next.Priority>=100) lastCritical=now; return next;
    }
    public void Clear() => pending.Clear();
}
