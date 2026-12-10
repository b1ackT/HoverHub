namespace HoverHub.Core;
// UI presentation budget only. Telemetry, event processing and alerts stay live.
public sealed class UiRefreshBudget
{
    private readonly Dictionary<string,double> next=[];
    public bool Due(string key,double now,double seconds)
    {
        if(next.TryGetValue(key,out double time)&&now<time)return false;
        next[key]=now+Math.Max(0,seconds);return true;
    }
}
