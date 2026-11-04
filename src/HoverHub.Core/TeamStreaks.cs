namespace HoverHub.Core;

public enum TeamStreakSide { Unknown,Ally,Enemy }
public sealed record TeamStreakOptions(bool Enabled=true,bool Alerts=true,int AirThreshold=4,int NukeThreshold=9,
    bool WarnUnknownNuke=true,bool InferEnemyFromOwnCombat=false)
{
    public bool Valid=>AirThreshold is >=1 and <=50 && NukeThreshold is >=1 and <=100;
}
public sealed record TeamStreakPlayer(string Name,string Vehicle,TeamStreakSide Side,string SideEvidence,
    int Streak,int BestStreak,int Kills,int Deaths,bool StartedAfterKnownDeath,DateTimeOffset LastSeen);
public sealed record TeamStreakObservation(string Session,DateTimeOffset RecordedAt,string Action,string Player,string Vehicle,
    string Opponent,string OpponentVehicle,int Streak,TeamStreakSide Side,string SideEvidence,bool StartedAfterKnownDeath,
    long EventId,long? InterfaceTime,string Fingerprint);
public sealed record TeamStreakAlert(string Id,string Kind,string Player,TeamStreakSide Side,int ObservedStreak,string Text);
public sealed record TeamStreakBatch(bool Reset,bool Changed,TeamStreakObservation[] Observations,TeamStreakAlert[] Alerts);

public sealed class TeamStreakEngine
{
    private sealed class State
    {
        public required string Name;
        public string Vehicle="",Evidence="unknown";
        public TeamStreakSide Side;
        public int Streak,Best,Kills,Deaths;
        public bool KnownDeath,NukeNotified;
        public DateTimeOffset LastSeen;
        public TeamStreakPlayer Snapshot()=>new(Name,Vehicle,Side,Evidence,Streak,Best,Kills,Deaths,KnownDeath,LastSeen);
    }
    private readonly Dictionary<string,State> players=new(StringComparer.Ordinal);
    private readonly HashSet<string> seen=new(StringComparer.Ordinal);
    private bool primed;
    private string map="";
    public string Session { get; private set; }=Guid.NewGuid().ToString("N");
    public long Revision { get; private set; }
    public int Duplicates { get; private set; }
    public bool Primed=>primed;
    public TeamStreakPlayer[] Players=>players.Values.OrderByDescending(x=>x.Streak).ThenByDescending(x=>x.LastSeen).Select(x=>x.Snapshot()).ToArray();
    public void Reset()
    { players.Clear(); seen.Clear(); primed=false; map=""; Session=Guid.NewGuid().ToString("N"); Duplicates=0; Revision++; }
    private State Get(string name,DateTimeOffset now)
    {
        if(!players.TryGetValue(name,out var state))
        {
            if(players.Count>=512) players.Remove(players.Values.MinBy(x=>x.LastSeen)!.Name);
            players[name]=state=new State { Name=name,LastSeen=now };
        }
        state.LastSeen=now; return state;
    }
    public bool SetSide(string name,TeamStreakSide side,DateTimeOffset now)
    {
        name=WarThunderClient.NormalizeHudText(name).Trim(); if(name.Length is <1 or >160) return false;
        var state=Get(name,now); state.Side=side; state.Evidence="manual"; Revision++; return true;
    }
    public void ClearInferredSides()
    {
        foreach(var state in players.Values.Where(x=>x.Evidence=="inferred_own_combat")) { state.Side=TeamStreakSide.Unknown; state.Evidence="unknown"; }
        Revision++;
    }
    public TeamStreakBatch Apply(WarThunderSnapshot snapshot,string ownPlayer,DateTimeOffset now,TeamStreakOptions options)
    {
        if(!options.Valid) throw new ArgumentException("Invalid streak thresholds.");
        if(!options.Enabled) return new(false,false,[],[]);
        if(!snapshot.Endpoints.Any(x=>x.Name=="hudmsg" && x.State=="available")) return new(false,false,[],[]);
        bool reset=map.Length>0 && snapshot.MapKey.Length>0 && map!=snapshot.MapKey;
        if(reset) Reset();
        if(snapshot.MapKey.Length>0) map=snapshot.MapKey;
        bool baseline=!primed; var observations=new List<TeamStreakObservation>(); var alerts=new List<TeamStreakAlert>();
        ownPlayer=WarThunderClient.NormalizeHudText(ownPlayer).Trim();
        foreach(var raw in snapshot.HudRecords.Where(x=>x.Channel=="damage").OrderBy(x=>x.Id))
        {
            string fingerprint=raw.Id+":"+raw.ServerTime+":"+WarThunderClient.NormalizeHudText(raw.Message);
            if(!seen.Add(fingerprint)) { Duplicates++; continue; }
            if(seen.Count>20000) { Reset(); map=snapshot.MapKey; seen.Add(fingerprint); baseline=true; reset=true; }
            if(baseline) continue;
            var kill=WarThunderCombatParser.Parse(raw);
            if(kill!=null)
            {
                var actor=Get(kill.Actor,now); var victim=Get(kill.Victim,now);
                actor.Vehicle=kill.ActorVehicle; victim.Vehicle=kill.VictimVehicle;
                if(ownPlayer.Length>0)
                {
                    if(actor.Name==ownPlayer) { actor.Side=TeamStreakSide.Ally; actor.Evidence="self"; if(options.InferEnemyFromOwnCombat) InferEnemy(victim); }
                    if(victim.Name==ownPlayer) { victim.Side=TeamStreakSide.Ally; victim.Evidence="self"; if(options.InferEnemyFromOwnCombat) InferEnemy(actor); }
                }
                actor.Kills++; actor.Streak++; actor.Best=Math.Max(actor.Best,actor.Streak);
                observations.Add(Observe(actor,"kill",kill.Victim,kill.VictimVehicle,raw,kill.Fingerprint,now));
                if(actor.Streak>=options.NukeThreshold && !actor.NukeNotified && options.Alerts && (actor.Side!=TeamStreakSide.Unknown || options.WarnUnknownNuke))
                {
                    actor.NukeNotified=true;
                    alerts.Add(new(Session+":nuke:"+kill.Fingerprint,"possible_nuke",actor.Name,actor.Side,actor.Streak,
                        $"{Label(actor)}的战报已连续记录{actor.Streak}次击毁，可能具备核弹出击条件；未确认其分数、出生点或实际出击。"));
                }
                Death(victim,kill.Actor,kill.ActorVehicle,raw,kill.Fingerprint,now,options,observations,alerts);
            }
            else if(WarThunderCombatParser.ParseStandaloneDeath(raw) is { } death)
            {
                var victim=Get(death.Player,now); victim.Vehicle=death.Vehicle;
                Death(victim,"","",raw,death.Fingerprint,now,options,observations,alerts);
            }
        }
        primed=true; if(observations.Count>0) Revision++;
        return new(reset,reset || observations.Count>0,observations.ToArray(),alerts.ToArray());
    }
    private static void InferEnemy(State state)
    { if(state.Evidence is not ("manual" or "self")) { state.Side=TeamStreakSide.Enemy; state.Evidence="inferred_own_combat"; } }
    private static string Label(State state)=>state.Side switch
    { TeamStreakSide.Ally=>"队友 "+state.Name,TeamStreakSide.Enemy=>"敌方 "+state.Name+(state.Evidence=="inferred_own_combat" ? "（交战关系推测）" : ""),_=>"阵营未知玩家 "+state.Name };
    private TeamStreakObservation Observe(State state,string action,string opponent,string opponentVehicle,WarThunderHudEvent raw,string fingerprint,DateTimeOffset now)
        =>new(Session,now,action,state.Name,state.Vehicle,opponent,opponentVehicle,state.Streak,state.Side,state.Evidence,state.KnownDeath,raw.Id,raw.ServerTime,fingerprint);
    private void Death(State victim,string opponent,string opponentVehicle,WarThunderHudEvent raw,string fingerprint,DateTimeOffset now,
        TeamStreakOptions options,List<TeamStreakObservation> observations,List<TeamStreakAlert> alerts)
    {
        int ended=victim.Streak;
        observations.Add(Observe(victim,"death",opponent,opponentVehicle,raw,fingerprint,now));
        if(options.Alerts && victim.Side==TeamStreakSide.Enemy && ended>=options.AirThreshold)
            alerts.Add(new(Session+":air:"+fingerprint,"possible_air_spawn",victim.Name,victim.Side,ended,
                $"{Label(victim)}连续记录{ended}次击毁后已死亡，可能换出飞机或直升机；仅按连杀规则提示，未确认实际出击。"));
        victim.Deaths++; victim.Streak=0; victim.KnownDeath=true; victim.NukeNotified=false;
    }
}
