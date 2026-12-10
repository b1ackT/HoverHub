namespace HoverHub.Core;

public sealed record CopilotFact(string Id, string Text);
public sealed record CopilotContext(string Game, string Mode, string Scope, int ConfirmedKills,
    int? Streak, int RecentWindowSec, int RecentKills, CopilotFact[] Facts, string UserRequest);
public sealed record CopilotCue(string Id, string Channel, string Text, int Priority, DateTimeOffset Expires)
{
    public string Locale {get;init;}="zh-CN";
    public bool PlayerRequest {get;init;}
    public bool Critical {get;init;}
    public bool Interruptible {get;init;}=true;
    public bool RequiresTelemetry {get;init;}
    public bool RequiresGroundTelemetry {get;init;}
    public bool RequiresMap {get;init;}
    public bool MaySpeakInGame {get;init;}
    public string DedupKey {get;init;}="";
    public double CooldownSeconds {get;init;}
    public string PhraseId {get;init;}="";
    public bool Contextual {get;init;}
    public string? Caption {get;init;}
    public string? AudioPath {get;init;}
    public string? EffectPath {get;init;}
    public DateTimeOffset? StartBy {get;init;}
    public double? AudioVolume {get;init;}
    public bool SuppressSpeech {get;init;}
    public bool AllowSystemFallback {get;init;}
}

public sealed class CopilotEvents
{
    private readonly HashSet<string> seen=[];
    private readonly Queue<DateTimeOffset> kills=[];
    private bool primed;
    public bool CountKnown=>primed;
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
    public static bool ShouldPreempt(CopilotCue current,int nextPriority)=>nextPriority>current.Priority&&(nextPriority>=90||nextPriority>=80&&current.Priority<80)&&(current.Interruptible||nextPriority>=100);
    private readonly object gate=new();
    private readonly Dictionary<string,CopilotCue> pending=[];
    private readonly Dictionary<string,TaskCompletionSource<bool>> completion=[];
    private readonly Dictionary<string,double> last=[];
    private readonly HashSet<string> cancelled=[];
    private readonly Dictionary<string,string> playing=[];
    public bool IsCancelled(string id){lock(gate)return cancelled.Contains(id);}
    private readonly Func<double> clock;
    public CopilotQueue(Func<double>? monotonic=null)=>clock=monotonic??(()=>System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency);
    private double lastCritical=double.NegativeInfinity;
    private int dropped;
    public int Count{get{lock(gate)return pending.Count;}}
    public int Dropped{get{lock(gate)return dropped;}}
    public int? HighestPriority{get{lock(gate)return pending.Count==0?null:pending.Values.Max(x=>x.Priority);}}
    public bool Silent {get;set;}
    public bool CriticalBreaksSilence {get;set;}=true;
    public void CancelCustomChannels()
    {
        lock(gate)foreach(string channel in pending.Keys.Concat(playing.Keys).Where(c=>c.StartsWith("custom:",StringComparison.Ordinal)).Distinct().ToArray())CancelChannel(channel);
    }
    public void Submit(CopilotCue cue)
    {
        lock(gate)SubmitCore(cue);
    }
    private bool SubmitCore(CopilotCue cue)
    {
        double now=clock();string key=cue.DedupKey.Length>0?cue.DedupKey:cue.Channel;
        if(cue.Expires<=DateTimeOffset.UtcNow || cue.StartBy is{} deadline&&deadline<=DateTimeOffset.UtcNow || !cue.PlayerRequest && last.TryGetValue(key,out var used) && now-used<cue.CooldownSeconds){dropped++;return false;}
        if(Silent && !cue.PlayerRequest && !(cue.Critical&&CriticalBreaksSilence)){dropped++;return false;}
        if(pending.TryGetValue(cue.Channel,out var old)){FinishCore(old.Id,false);pending.Remove(cue.Channel);dropped++;}
        if(pending.Count>=4)
        {var low=pending.Values.MinBy(x=>x.Priority)!;if(low.Priority>cue.Priority){dropped++;return false;}pending.Remove(low.Channel);FinishCore(low.Id,false);dropped++;}
        cancelled.Remove(cue.Id);pending[cue.Channel]=cue;last[key]=now;
        if(last.Count>1024)foreach(var expired in last.OrderBy(x=>x.Value).Take(256).Select(x=>x.Key).ToArray())last.Remove(expired);
        return true;
    }
    public async Task<bool> SubmitTracked(CopilotCue cue,CancellationToken ct)
    {
        TaskCompletionSource<bool> done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(gate){if(!SubmitCore(cue))return false;completion[cue.Id]=done;}
        try{return await done.Task.WaitAsync(TimeSpan.FromSeconds(Math.Max(.01,(cue.Expires-DateTimeOffset.UtcNow).TotalSeconds+30)),ct).ConfigureAwait(false);}
        catch(OperationCanceledException){return false;}catch(TimeoutException){return false;}
        finally{lock(gate){if(!done.Task.IsCompletedSuccessfully || !done.Task.Result){cancelled.Add(cue.Id);if(cancelled.Count>128)cancelled.Remove(cancelled.First());}if(pending.GetValueOrDefault(cue.Channel)?.Id==cue.Id)pending.Remove(cue.Channel);FinishCore(cue.Id,false);}}
    }
    private void FinishCore(string id,bool success){if(completion.Remove(id,out var done))done.TrySetResult(success);}
    public void Complete(string id,bool success){lock(gate){FinishCore(id,success);foreach(var key in playing.Where(p=>p.Value==id).Select(p=>p.Key).ToArray())playing.Remove(key);}}
    public void CancelPendingChannel(string channel)
    {
        lock(gate)if(pending.Remove(channel,out var cue)){cancelled.Add(cue.Id);FinishCore(cue.Id,false);while(cancelled.Count>128)cancelled.Remove(cancelled.First());}
    }
    public void CancelAutomaticPending()
    {
        lock(gate)foreach(var channel in pending.Values.Where(c=>!c.PlayerRequest&&!c.Channel.StartsWith("notification:",StringComparison.Ordinal)).Select(c=>c.Channel).ToArray())CancelChannel(channel);
    }
    public void CancelChannel(string channel)
    {
        lock(gate)
        {
            if(pending.Remove(channel,out var cue)){FinishCore(cue.Id,false);cancelled.Add(cue.Id);}
            if(playing.Remove(channel,out var id)){cancelled.Add(id);FinishCore(id,false);}
            while(cancelled.Count>128)cancelled.Remove(cancelled.First());
        }
    }
    public void Prune(DateTimeOffset now,bool telemetryValid,bool suppressContext=false,bool mapValid=true,bool groundValid=true)
    {
        lock(gate)foreach(var c in pending.Values.Where(x=>x.Expires<=now || x.StartBy is{} deadline&&deadline<=now || x.RequiresTelemetry&&!telemetryValid || x.RequiresGroundTelemetry&&!groundValid || x.RequiresMap&&!mapValid || suppressContext&&x.Contextual || Silent&&!x.PlayerRequest&&!(x.Critical&&CriticalBreaksSilence)).ToArray())
        {pending.Remove(c.Channel);FinishCore(c.Id,false);dropped++;}
    }
    public CopilotCue? Take(DateTimeOffset now,bool allowPassive,bool microphone,string activity,bool requestsOnly=false)
    {
        lock(gate){
        foreach(var expired in pending.Values.Where(x=>x.Expires<=now||x.StartBy is{} deadline&&deadline<=now).ToArray()) { pending.Remove(expired.Channel);FinishCore(expired.Id,false); dropped++; }
        if(microphone) return null;
        var next=pending.Values.Where(x=>(!requestsOnly||x.PlayerRequest)&&(x.Priority>=80 || x.PlayerRequest || x.MaySpeakInGame || allowPassive)&&(!Silent||x.PlayerRequest||x.Critical&&CriticalBreaksSilence)).OrderByDescending(x=>x.Priority).FirstOrDefault();
        if(next==null) return null;
        double cooldown=activity=="quiet" ? 4 : activity=="active" ? 1.5 : 2.5;
        if(next.Priority>=100 && clock()-lastCritical<cooldown) return null;
        pending.Remove(next.Channel);playing[next.Channel]=next.Id; if(next.Priority>=100) lastCritical=clock(); return next;}
    }
    public void Clear(){lock(gate){pending.Clear();foreach(var id in playing.Values)cancelled.Add(id);playing.Clear();foreach(var c in completion.Values)c.TrySetResult(false);completion.Clear();last.Clear();}}
}
