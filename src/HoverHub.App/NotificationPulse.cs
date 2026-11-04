using System.Windows;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly DispatcherTimer notificationPulseTimer=new() { Interval=TimeSpan.FromMilliseconds(33) };
    private bool notificationPulseActive,pulsePreviewing;
    private double notificationPulseRemaining;
    private DateTimeOffset notificationPulseOrigin;
    private HudNotice? notificationPulseNotice;
    private void SyncNotificationPulse()
    {
        if(pulsePreviewing) return;
        var now=DateTimeOffset.UtcNow;
        var notice=IsVisible && !closing && !editingLayout && !widgetResizeEditing && !hudLayoutSuspended && !preferences.InformationQuiet && CurrentPulseStyle.Enabled && MotionEnabled
            && (!preferences.AmbientEnabled || !ambient.Deferred || ambient.Stage==AmbientStage.Detail)
            ? hudPresentation.Current(now) : null;
        if(notice==null)
        {
            if(notificationPulseActive) StopPulse();
            return;
        }
        notificationPulseNotice=notice;
        if(!notificationPulseActive)
        {
            StopPulse(); notificationPulseNotice=notice; notificationPulseActive=true; notificationPulseOrigin=now;
            PulseLayer.Visibility=PulsePath.Visibility=Visibility.Visible;
        }
        if(preferences.ScreenEdgePulse && screenPulses.Count==0 && FileLog.TestDirectoryOverride==null)
        {
            foreach(var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var window=new ScreenPulseWindow(screen.Bounds,CurrentPulseStyle,preferences.PulsePattern,PulseCycleMs,preferences.CornerPercent,preferences.WindowOpacityPercent,true);
                nint tracked=0;
                window.SourceInitialized+=(_,_)=> { tracked=new System.Windows.Interop.WindowInteropHelper(window).Handle; foreground?.Track(tracked); };
                window.Closed+=(_,_)=> { screenPulses.Remove(window); foreground?.Untrack(tracked); };
                screenPulses.Add(window); window.Show();
            }
        }
        if(!preferences.ScreenEdgePulse) foreach(var window in screenPulses.ToArray()) window.Close();
        notificationPulseTimer.Interval=TimeSpan.FromMilliseconds(preferences.LowPerformanceHud ? 100 : 33);
        if(!notificationPulseTimer.IsEnabled) notificationPulseTimer.Start();
        RenderNotificationPulse();
    }
    private void RenderNotificationPulse()
    {
        if(!notificationPulseActive || notificationPulseNotice==null) return;
        var now=DateTimeOffset.UtcNow;
        var notice=hudPresentation.Current(now);
        if(notice==null || !IsVisible || closing || preferences.InformationQuiet || !CurrentPulseStyle.Enabled || !MotionEnabled)
        { StopPulse(); return; }
        if(notice.Id!=notificationPulseNotice.Id || notice.Sequence!=notificationPulseNotice.Sequence) { SyncNotificationPulse(); return; }
        double seconds=information.History.FirstOrDefault(x=>x.Id==notice.Id)?.Seconds ?? 6;
        notificationPulseRemaining=capsuleReadClock.Identity==notice.Id+":"+notice.Sequence
            ? capsuleReadClock.Remaining(now) : Math.Clamp((notice.Until-now).TotalSeconds/seconds,0,1);
        double elapsed=(now-notificationPulseOrigin).TotalSeconds;
        PulseRendering.Progress(PulseTrack,PulseHalo,PulsePath,ActualWidth,ActualHeight,CurrentCornerRadius,CurrentPulseStyle,preferences.PulsePattern,PulseCycleMs,elapsed,notificationPulseRemaining,!preferences.LowPerformanceHud);
        foreach(var window in screenPulses)
            window.NoticeProgress(CurrentPulseStyle,preferences.PulsePattern,PulseCycleMs,preferences.CornerPercent,elapsed,notificationPulseRemaining,!preferences.LowPerformanceHud);
    }
}
