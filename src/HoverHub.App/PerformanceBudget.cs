using System.Diagnostics;
using System.Windows.Media;
using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private DateTimeOffset automaticLowUntil;
    private int slowUiFrames;
    private double uiApplyMs;
    private bool EffectiveLowPerformance=>preferences.LowPerformanceHud||preferences.AutoPerformance&&((RenderCapability.Tier>>16)==0||DateTimeOffset.UtcNow<automaticLowUntil);
    private void RecordUiCost(double milliseconds)
    {
        uiApplyMs=milliseconds;slowUiFrames=milliseconds>14?Math.Min(12,slowUiFrames+1):Math.Max(0,slowUiFrames-1);
        if(slowUiFrames>=8)automaticLowUntil=DateTimeOffset.UtcNow.AddSeconds(30);
    }
    private readonly UiRefreshBudget uiRefreshBudget=new();
    private bool UiDue(string key,double normalMs,double lowMs)=>uiRefreshBudget.Due(key,Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency,EffectiveLowPerformance?lowMs/1000:normalMs/1000);
}
