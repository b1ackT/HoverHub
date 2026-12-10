using System.Globalization;
namespace HoverHub.Core;

public sealed record GroundReading(bool Valid,string? Vehicle,double? Crew,double? TotalCrew,double? ReadyAmmo,double? RepairSeconds,bool? Repairing)
{
    public static GroundReading Read(WarThunderSnapshot? s,DateTimeOffset now,bool dead=false)
    {
        bool valid=!dead&&s is{Vehicle.Valid:true,Vehicle.Army:"tank"}&&s.Connected&&now>=s.Time&&now-s.Time<TimeSpan.FromSeconds(2)
            &&s.Endpoints.Any(e=>e.Name=="indicators"&&e.State=="available")&&s.MissionStatus is not("success" or "fail" or "waiting")&&s.Vehicle.Crew is not <=0;
        if(!valid)return new(false,null,null,null,null,null,null);
        double? Count(double? n)=>n is>=0&&double.IsFinite(n.Value)&&n==Math.Floor(n.Value)?n:null;
        double? Raw(string key)=>s!.IndicatorValues?.TryGetValue(key,out var text)==true&&double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)&&n>=0?n:null;
        var flag=Raw("is_repairing");
        return new(true,s!.Vehicle.Type,Count(s.Vehicle.Crew),Count(s.Vehicle.TotalCrew),Count(s.Vehicle.ReadyAmmo),Raw("repair_time"),flag is 0?false:flag is 1?true:null);
    }
}
public sealed record GroundCall(string Id,string Chinese,string English,int Priority=60);
public sealed class GroundCopilotMonitor
{
    private string vehicle="",map="";private DateTimeOffset last,lowSince;private double? crew;private bool repairing,lowLatched;
    private double? previousRepair;private DateTimeOffset? extensionSince;private DateTimeOffset extensionBaseline;
    public void Reset(){vehicle=map="";last=lowSince=default;crew=previousRepair=null;extensionSince=null;repairing=lowLatched=false;}
    public GroundCall[] Observe(WarThunderSnapshot s,DateTimeOffset now,bool dead,bool repairCompleted,int readyThreshold=2)
    {
        var r=GroundReading.Read(s,now,dead);if(!r.Valid){Reset();return [];}
        bool continuous=vehicle==r.Vehicle&&map==s.MapKey&&now>=last&&now-last<TimeSpan.FromSeconds(2);
        if(!continuous){Reset();vehicle=r.Vehicle??"";map=s.MapKey;}
        var calls=new List<GroundCall>();
        // The tracker already validates vehicle/map and elapsed time. A UI gap
        // between 2–3 seconds must not discard its confirmed completion event.
        if(repairCompleted)calls.Add(new("repair_complete","维修完成，可以行动。","Repairs complete. Move out.",70));
        bool active=r.Repairing!=false&&r.RepairSeconds is>0;
        if(active&&!repairing)calls.Add(new("repair_start",$"开始维修，剩余 {r.RepairSeconds:0} 秒。",$"Repairing. {Math.Ceiling(r.RepairSeconds!.Value):0} seconds."));
        if(active&&repairing&&previousRepair is{} before&&r.RepairSeconds is{} current)
        {
            if(current-before>=2){extensionSince=now;extensionBaseline=last.AddSeconds(before);}
            if(extensionSince is{} since)
            {
                double extra=(now.AddSeconds(current)-extensionBaseline).TotalSeconds;
                if(extra<1.5)extensionSince=null;
                else if(now-since>=TimeSpan.FromMilliseconds(300))
                {calls.Add(new("repair_extended",$"维修时间延长，当前还需 {Math.Ceiling(current):0} 秒。",$"Repairs extended. {Math.Ceiling(current):0} seconds remaining.",70));extensionSince=null;}
            }
        }
        else extensionSince=null;
        if(continuous&&crew is{} previous&&r.Crew is>0&&r.Crew<previous)calls.Add(new("crew_loss",$"乘员减少，剩余 {r.Crew:0} 人。",$"Crew hit. {r.Crew:0} remaining.",80));
        if(r.ReadyAmmo is{} ammo)
        {
            if(ammo<=Math.Clamp(readyThreshold,0,20))
            {
                if(lowSince==default)lowSince=now;
                if(!lowLatched&&now-lowSince>=TimeSpan.FromSeconds(1)){lowLatched=true;calls.Add(new("ready_low",ammo==0?"待发弹已空。":$"待发弹仅剩 {ammo:0} 发。",ammo==0?"Ready rack empty.":$"Ready rack low. {ammo:0} rounds."));}
            }
            else {lowSince=default;if(ammo>readyThreshold+1)lowLatched=false;}
        }
        else lowSince=default;
        crew=r.Crew;previousRepair=r.RepairSeconds;repairing=active;last=now;return calls.ToArray();
    }
}
