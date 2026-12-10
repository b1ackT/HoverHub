namespace HoverHub.Core;

public sealed class TelemetryVoiceGate
{
    private bool? announced,candidate;private double since;
    public bool? Observe(bool available,double now)
    {
        if(announced==null){announced=available;candidate=available;since=now;return null;}
        if(candidate!=available){candidate=available;since=now;}
        if(announced!=available&&now-since>=1.2){announced=available;return available;}
        return null;
    }
}
public sealed class FuelVoiceGate
{
    private string? level,candidate;private double since;
    private readonly Dictionary<string,double> spoken=[];
    public void Reset(){level=candidate=null;spoken.Clear();since=0;}
    public string? Observe(double? percent,bool valid,double now,double low=10,double critical=3)
    {
        if(!valid||percent is not(>=0 and<=100)){level=candidate=null;return null;}
        string desired=percent<critical?"fuel.critical":level=="fuel.critical"&&percent<critical+1?"fuel.critical":percent<low?"fuel.low":level=="fuel.low"&&percent<low+2?"fuel.low":"normal";
        if(candidate!=desired){candidate=desired;since=now;}
        if(now-since<3)return null;level=desired;
        if(level=="normal")return null;
        double repeat=level=="fuel.critical"?60:180;
        if(spoken.TryGetValue(level,out double last)&&now-last<repeat)return null;
        spoken[level]=now;return level;
    }
}
