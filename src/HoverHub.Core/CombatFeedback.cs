namespace HoverHub.Core;

public sealed record CombatFeedback(string Target,string? Vehicle,string? Weapon,string Kind,bool PlayerIdentityKnown)
{
    public string Accolade {get;init;}="KILL CONFIRMED";
    public string? ActorVehicle {get;init;}
    public int RapidKills {get;init;}=1;
    public int ObservedStreak {get;init;}
    public bool StreakStartKnown {get;init;}
    public string StreakLabel=>ObservedStreak==0?"":StreakStartKnown?$"连杀 {ObservedStreak}":$"连续记录 {ObservedStreak} 杀 · 起点未确认";
    public static CombatFeedback? Parse(WarThunderHudEvent record,string player)
    {
        var e=WarThunderCombatParser.Parse(record);
        if(e!=null&&e.Actor==WarThunderClient.NormalizeHudText(player).Trim())return new(e.Victim,e.VictimVehicle,record.Weapon,e.Kind,true){ActorVehicle=e.ActorVehicle};
        var own=WarThunderClient.ParseConfirmedChinesePlayerKill(record,player);
        if(own==null)return null;
        string text=WarThunderClient.NormalizeHudText(record.Message);string name=WarThunderClient.NormalizeHudText(player).Trim();
        int start=name.Length+2;int end=text.IndexOf(") 击",start,StringComparison.Ordinal);
        return new(own.Target,null,record.Weapon,text.Contains(") 击落了 ",StringComparison.Ordinal)?"击落":"击毁",false){ActorVehicle=end>start?text[start..end]:null};
    }
    public string Detail => ActorVehicle is{Length:>0} own
        ? "本车 "+VehicleName(own)+(Vehicle is{Length:>0} enemy?"  →  "+VehicleName(enemy):"")
        : Vehicle is{Length:>0} target?VehicleName(target):"";
    public static string VehicleName(string value)=>value.Replace("tankModels/","",StringComparison.OrdinalIgnoreCase).Replace("aircraft/","",StringComparison.OrdinalIgnoreCase).Trim();
}

// Presentation aggregation only: fed by the existing deduplicated damage stream.
public sealed class CombatAccoladeTracker
{
    private long? lastKillTime;
    public CombatFeedback? LastFeedback {get;private set;}
    public int RapidKills {get;private set;}
    public int ObservedStreak {get;private set;}
    public bool StreakStartKnown {get;private set;}
    public void Reset(){LastFeedback=null;lastKillTime=null;RapidKills=ObservedStreak=0;StreakStartKnown=false;}
    public CombatFeedback? Observe(WarThunderHudEvent record,string player)
    {
        string own=WarThunderClient.NormalizeHudText(player).Trim();
        if(own.Length==0)return null;
        var kill=WarThunderCombatParser.Parse(record);var death=WarThunderCombatParser.ParseStandaloneDeath(record);
        if(kill?.Victim==own||death?.Player==own){LastFeedback=null;lastKillTime=null;RapidKills=ObservedStreak=0;StreakStartKnown=true;return null;}
        var feedback=CombatFeedback.Parse(record,own);if(feedback==null)return null;
        // The game's own 8111 HTML formats record.time as seconds. Do not use
        // batch arrival time, which would mislabel delayed kills as multikills.
        RapidKills=record.ServerTime is >=0&&lastKillTime is{} before&&record.ServerTime>=before&&record.ServerTime-before<=8?RapidKills+1:1;
        lastKillTime=record.ServerTime is>=0?record.ServerTime:null;ObservedStreak++;
        string accolade=RapidKills switch{2=>"DOUBLE KILL · 双杀",3=>"TRIPLE KILL · 三杀",4=>"FURY KILL · 四杀",>=5=>$"MULTI KILL ×{RapidKills} · 多杀",_=>ObservedStreak>=10?"UNSTOPPABLE · 势不可挡":ObservedStreak>=5?"RAMPAGE · 火力全开":ObservedStreak>=3?"ON A ROLL · 连战连捷":"KILL CONFIRMED"};
        return LastFeedback=feedback with{Accolade=accolade,RapidKills=RapidKills,ObservedStreak=ObservedStreak,StreakStartKnown=StreakStartKnown};
    }
}
