using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly DispatcherTimer notificationPulseTimer=new(){Interval=TimeSpan.FromMilliseconds(33)};
    private bool notificationPulseActive,pulsePreviewing;
    private double notificationPulseRemaining;
    private DateTimeOffset notificationPulseOrigin;
    private HudNotice? notificationPulseNotice;
    private string notificationPulseIdentity="";
    private void SyncNotificationPulse()
    {
        if(pulsePreviewing)return;
        var now=DateTimeOffset.UtcNow;
        var notice=IsVisible && !closing && !editingLayout && !widgetResizeEditing && !hudLayoutSuspended && !preferences.InformationQuiet && CurrentPulseStyle.Enabled && MotionEnabled
            && (!preferences.AmbientEnabled || !ambient.Deferred || ambient.Stage==AmbientStage.Detail)?hudPresentation.Current(now):null;
        if(notice==null){if(notificationPulseActive)StopPulse();return;}
        string identity=notice.Id+":"+notice.Sequence;
        if(identity==notificationPulseIdentity)return;
        notificationPulseIdentity=identity;StartAccentFlash(notice,false);
    }
    private void StartAccentFlash(HudNotice? notice,bool preview)
    {
        StopPulse();notificationPulseNotice=notice;notificationPulseActive=true;pulsePreviewing=preview;
        notificationPulseOrigin=DateTimeOffset.UtcNow;PulseLayer.Visibility=Visibility.Visible;
        if(preferences.ScreenEdgePulse && FileLog.TestDirectoryOverride==null)
        {
            foreach(var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var window=new ScreenPulseWindow(screen.Bounds,CurrentPulseStyle,"orbit",AmbientDesign.Time("accentFlash"),preferences.CornerPercent,preferences.WindowOpacityPercent,true);
                nint tracked=0;window.SourceInitialized+=(_,_)=>{tracked=new System.Windows.Interop.WindowInteropHelper(window).Handle;foreground?.Track(tracked);};
                window.Closed+=(_,_)=>{screenPulses.Remove(window);foreground?.Untrack(tracked);};screenPulses.Add(window);window.Show();
            }
        }
        notificationPulseTimer.Interval=TimeSpan.FromMilliseconds(preferences.LowPerformanceHud?100:33);
        notificationPulseTimer.Start();RenderNotificationPulse();
    }
    private void RenderNotificationPulse()
    {
        if(!notificationPulseActive)return;
        if(!IsVisible || closing || preferences.InformationQuiet || !MotionEnabled || !CurrentPulseStyle.Enabled && !pulsePreviewing){StopPulse();return;}
        double t=(DateTimeOffset.UtcNow-notificationPulseOrigin).TotalMilliseconds/AmbientDesign.Time("accentFlash");
        if(t>=1){StopPulse();return;}
        notificationPulseRemaining=Math.Pow(1-Math.Clamp(t,0,1),2);
        PulseHalo.Visibility=PulsePath.Visibility=Visibility.Collapsed;PulseTrack.Visibility=Visibility.Visible;
        PulseTrack.Data=PulseRendering.Geometry(ActualWidth,ActualHeight,CurrentCornerRadius,1.2,"orbit");
        PulseTrack.Stroke=new SolidColorBrush((Color)ColorConverter.ConvertFromString(CurrentPulseStyle.Color));PulseTrack.StrokeThickness=1.25;PulseTrack.StrokeDashArray=null;
        PulseTrack.Opacity=.45*CurrentPulseStyle.Brightness/100*notificationPulseRemaining;
        foreach(var window in screenPulses)window.AccentFlash(CurrentPulseStyle,preferences.CornerPercent,notificationPulseRemaining);
    }
}
