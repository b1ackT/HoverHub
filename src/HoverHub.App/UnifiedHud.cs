using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    internal static readonly DependencyProperty VisualCornerProperty = DependencyProperty.Register(nameof(VisualCorner), typeof(double), typeof(MainWindow),
        new PropertyMetadata(20d, (d, _) => ((MainWindow)d).hudMorph?.RefreshShape()));
    internal double VisualCorner { get => (double)GetValue(VisualCornerProperty); set => SetValue(VisualCornerProperty, value); }
    private readonly HudPresentation hudPresentation = new();
    private HudMorphCoordinator? hudMorph;
    private readonly TranslateTransform baseHudTranslate = new();
    private readonly Dictionary<string, ImageSource> hudArtwork = [];
    private readonly Queue<string> hudArtworkOrder = new();
    private string unifiedKey = "", unifiedKind = "Idle", hudContentKey = "";
    private HudNotice? unifiedNotice;
    private long unifiedContentGeneration;
    private bool updatingUnified, unifiedActive, hudLayoutSuspended,hudUserDragging;
    private Rect? hudRestBounds;
    private Rect? hudLogicalBounds,hudAnchorBounds;
    private Size hudRestSize;
    private double hudRestScrollHeight = 500;
    private bool hudDetail, hudPinned, hudWasGameFocused;
    private bool UnifiedOwnsShell => hudRestBounds != null || capsuleNoticeRest != null || unifiedActive && preferences.DisplayMode=="capsule";
    private bool HudMotion => MotionEnabled && !EffectiveLowPerformance;
    private void InitializeUnifiedHud()
    {
        var background = ((SolidColorBrush)FindResource("Surface")).Clone();
        var stroke = ((SolidColorBrush)FindResource("Outline")).Clone();
        ShellBorder.Background = background; ShellBorder.BorderBrush = stroke; ShellBorder.BorderThickness = new Thickness(.6);
        BaseHudContent.RenderTransform = baseHudTranslate;
        hudRestSize = new(Width, Height);hudLogicalBounds=hudAnchorBounds=new Rect(Left,Top,Width,Height);
        Panel.SetZIndex(UnifiedHudHost,10);
        Shell.Children.Add(hudMeasureHost);
        InitializeNoticeLayouts();
        InitializeCapsuleHover();
        HudPerformanceButton.Content = preferences.LowPerformanceHud ? "HUD 低性能模式：开启" : "HUD 低性能模式：关闭";
        hudMorph = new(this, background, stroke, shape: ApplyHudShape);
        hudMorph.RefreshShape();
        hudMorph.Settled += () =>
        {
            resizingAppearance = false; UpdateWindowShape();
            long version = hudMorph.Generation;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (closing || hudMorph.Generation != version) return;
                UpdateLayout(); UpdateWindowShape();
            });
            hudRestBounds = null;
            if(!unifiedActive)capsuleNoticeRest=null;
        };
        LocationChanged+=(_,_)=>
        {
            if(editingLayout || updatingUnified || hudMorph?.Running==true || UnifiedOwnsShell)return;
            hudLogicalBounds=hudAnchorBounds=new Rect(Left,Top,hudRestSize.Width,hudRestSize.Height);
        };
        IsVisibleChanged += (_, _) => { if (!IsVisible) hudPresentation.Clear(); RefreshUnifiedHud(); };
        DpiChanged+=(_,_)=>Dispatcher.BeginInvoke(()=>{hudMorph.RefreshShape();ResizeAppearance(false);RefreshUnifiedHud(false,true);});
    }
    private void RedirectRestLayout(double width, double height, bool animate)
    {
        // Status polling and activity logging must not cancel an in-flight morph with
        // the same logical layout (legacy callers often request a nonanimated resize).
        if (hudMorph != null && unifiedKey.Length > 0 && Math.Abs(hudRestSize.Width - width) < .5 && Math.Abs(hudRestSize.Height - height) < .5) return;
        if (hudMorph != null && IsLoaded)
        {
            var old = hudAnchorBounds ?? hudLogicalBounds ?? capsuleNoticeRest ?? hudRestBounds ?? new Rect(Left, Top, Width, Height);
            var work=CurrentHudWorkArea();
            hudRestBounds = hudLogicalBounds = HudSizeResolver.Anchor(old,new Size(width,height),work,0);
        }
        if(capsuleNoticeRest!=null)capsuleNoticeRest=hudRestBounds;
        hudRestSize = new(width, height);
        if (hudMorph == null) { CommitHudBounds(new Rect(Left,Top,width,height)); return; }
        RefreshUnifiedHud(animate || IsLoaded, true);
    }
    private Rect CurrentHudWorkArea()
    {
        if(FileLog.TestDirectoryOverride!=null && Left < -10000)return new Rect(Left-400,Top,1600,1200);
        var dpi=VisualTreeHelper.GetDpi(this);var area=Native.WorkArea(handle);
        return new Rect(area.Left/dpi.DpiScaleX,area.Top/dpi.DpiScaleY,area.Width/dpi.DpiScaleX,area.Height/dpi.DpiScaleY);
    }
    private void CommitHudBounds(Rect rect)
    {
        if(hudMorph!=null){hudMorph.Place(rect);return;}
        // Bootstrap before HWND/coordinator construction; all runtime writes go through Place.
        Width=rect.Width;Height=rect.Height;Left=rect.Left;Top=rect.Top;
    }
    private double RestCorner(double height) => (preferences.DisplayMode == "expanded" ? 14 : Math.Min(height / 2, 20)) * preferences.CornerPercent / 100;
    private Rect? capsuleNoticeRest;
    private DateTimeOffset hudHoverHoldUntil;
    private bool HudGameFocused
    {
        get
        {
            var now=DateTimeOffset.UtcNow;
            if(now>=nextForegroundCheck)
            {
                nextForegroundCheck=now.AddSeconds(1);ambientForegroundName="";
                try { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out uint pid);using var process=System.Diagnostics.Process.GetProcessById((int)pid);ambientForegroundName=process.ProcessName; }
                catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            return ambientContext=="focus" || ambientContext=="auto" && preferences.AmbientGameProcesses.Contains(ambientForegroundName,StringComparer.OrdinalIgnoreCase);
        }
    }
    private void RefreshUnifiedHud(bool animate = true, bool layoutChanged = false)
    {
        if(hudMorph==null || updatingUnified || closing || editingLayout || hudUserDragging)return;
        updatingUnified=true;
        try
        {
            var now=DateTimeOffset.UtcNow;
            bool allowed=IsVisible && !preferences.InformationQuiet && !hudLayoutSuspended;
            bool game=HudGameFocused;
            if(game && !hudWasGameFocused){hudDetail=hudPinned=false;hudHoverHoldUntil=default;}
            hudWasGameFocused=game;
            if(capsulePointerInside)hudHoverHoldUntil=now.AddMilliseconds(900);
            bool held=capsulePointerInside || hudPinned || hudHoverHoldUntil>now;
            bool locked=allowed && hudPinned && hudDetail && unifiedNotice is{Transient:false} && (unifiedNotice.Category!="music" || MusicForNotice(unifiedNotice)!=null);
            if(locked)foreach(var pending in hudPresentation.Items.Where(x=>!x.Transient).ToArray())
                hudPresentation.ExtendUntil(pending.Id,now.AddSeconds(Math.Max(1,information.History.FirstOrDefault(x=>x.Id==pending.Id)?.Seconds??3)));
            var current=allowed?hudPresentation.Current(now):null;
            if(current==null&&allowed&&preferences.NoticeLayout=="flow")current=FlowCurrent();
            var notice=current?.Transient==true?current:locked?unifiedNotice:current;
            if(notice==null && held && allowed && unifiedNotice is{Transient:false})
                notice=unifiedNotice;
            if(notice is{Transient:false} && held)
            {
                hudPresentation.ExtendUntil(notice.Id,now.AddSeconds(1));
                notice=notice with { Until=notice.Until>now.AddSeconds(1)?notice.Until:now.AddSeconds(1) };
            }
            // Ambient history/edge state never replays expired notifications as fresh cards.
            // In-game previews remain brief, on the same shell, without opening details.
            bool detail=hudDetail && notice is{Transient:false};
            if(notice==null){hudDetail=hudPinned=false;}
            if(notice is{Transient:false} && notice.Category!="music" && preferences.AmbientEnabled && preferences.AmbientPrivacy && !detail && notice.Category!="kill")
                notice=notice with {Source="",Title="新通知 · 隐私预览",Body="内容已隐藏，点击查看详情"};
            string kind=notice==null?"Idle":notice.Transient?"Feedback":detail?"Expanded":notice.Category=="music"?"Music":notice.Category=="volume"?"Volume":"Message";
            int unread=information.History.Where(x=>x.Unread && x.Category!="music" && x.Level!="ignore").Sum(x=>x.Count);
            bool wasActive=unifiedActive;
            unifiedKind=kind;unifiedNotice=notice;unifiedActive=notice!=null;
            // These former side windows are retired; edge illumination stays in the pulse system.
            var rest=capsuleNoticeRest ?? hudRestBounds ?? hudLogicalBounds ?? new Rect(Left,Top,hudRestSize.Width,hudRestSize.Height);
            bool show=notice!=null && preferences.DisplayMode=="capsule";
            if(show && capsuleNoticeRest==null)
            {
                if(miniHudActive)
                {
                    rest=new Rect(rest.X+(rest.Width-capsuleMiniBaseSize.Width)/2,rest.Y,capsuleMiniBaseSize.Width,capsuleMiniBaseSize.Height);
                    hudRestSize=capsuleMiniBaseSize;CompactHeader.Height=Math.Max(30,hudRestSize.Height-2);
                }
                capsuleNoticeRest=rest;miniHudActive=false;capsuleHoverTimer.Stop();MiniHudContent.Visibility=Visibility.Collapsed;
            }
            bool motion=animate && IsLoaded && IsVisible && HudMotion;
            var dpi=VisualTreeHelper.GetDpi(this);var area=Native.WorkArea(handle);
            var bounds=new Rect(area.Left/dpi.DpiScaleX,area.Top/dpi.DpiScaleY,area.Width/dpi.DpiScaleX,area.Height/dpi.DpiScaleY);
            if(!editingLayout&&!hudUserDragging&&FileLog.TestDirectoryOverride==null&&preferences.OverlayPositions.ContainsKey("hud"))
            {var point=OverlayPoint(this,"hud",hudRestSize.Width,hudRestSize.Height);rest=new Rect(point.X,point.Y,rest.Width,rest.Height);hudAnchorBounds=hudLogicalBounds=rest;}
            if(FileLog.TestDirectoryOverride!=null && rest.X < -10000)bounds=new Rect(rest.X-400,rest.Y,1600,1200); // Isolated checks must stay off the user desktop.
            // Resolution/work-area changes can invalidate a previously saved resting position.
            // Rebase the resting anchor once; never infer docking from an expanded animation frame.
            if(hudAnchorBounds is {} anchor && !bounds.Contains(anchor))
                hudAnchorBounds=HudSizeResolver.Anchor(anchor,new Size(Math.Min(anchor.Width,bounds.Width),Math.Min(anchor.Height,bounds.Height)),bounds,0);
            if(!bounds.Contains(rest))
            {
                rest=HudSizeResolver.Anchor(rest,new Size(Math.Min(rest.Width,bounds.Width),Math.Min(rest.Height,bounds.Height)),bounds,0);
                hudLogicalBounds=rest;if(capsuleNoticeRest!=null)capsuleNoticeRest=rest;
            }
            FrameworkElement? nextContent=null;
            double width=hudRestSize.Width,height=hudRestSize.Height;
            bool attached=show&&NoticeBelow(notice);double childHeight=height;
            if(show)
            {
                var measured=MeasureHudContent(notice!,rest,bounds,detail,game,unread);
                nextContent=measured.Content;width=measured.Size.Size.Width;height=measured.Size.Size.Height;childHeight=height;
                if(attached)height+=hudRestSize.Height+6;
            }
            var target=show?HudSizeResolver.Anchor(rest,new Size(width,height),bounds):HudSizeResolver.Anchor(rest,new Size(width,height),bounds,0);
            string contentKey=show?measuredHudRevision.ToString(System.Globalization.CultureInfo.InvariantCulture):"";
            if(show)
            {
                BaseHudContent.IsHitTestVisible=attached;BaseHudContent.Height=attached?hudRestSize.Height:double.NaN;BaseHudContent.VerticalAlignment=attached?VerticalAlignment.Top:VerticalAlignment.Stretch;BaseHudContent.ClipToBounds=attached;
                SetHudOpacity(BaseHudContent,attached?1:0,motion);
                UnifiedHudHost.Visibility=Visibility.Visible;UnifiedHudHost.IsHitTestVisible=true;
                UnifiedHudHost.Width=width;UnifiedHudHost.Height=childHeight;UnifiedHudHost.Margin=new Thickness(0,attached?hudRestSize.Height+6:0,0,0);SetHudOpacity(UnifiedHudHost,1,motion);
                if(contentKey!=hudContentKey)
                {
                    hudContentKey=contentKey;
                    ReplaceHudContent(nextContent!,++unifiedContentGeneration,motion,notice!.Category=="music",!wasActive);
                }
            }
            else
            {
                if(hudContentKey.Length>0)
                {
                    hudContentKey="";long generation=++unifiedContentGeneration;
                    UnifiedHudHost.IsHitTestVisible=false;
                    SetHudOpacity(UnifiedHudHost,0,motion);
                    if(!motion){UnifiedHudHost.Visibility=Visibility.Collapsed;UnifiedHudHost.Children.Clear();}
                    else
                    {
                        var fade=new DoubleAnimation(UnifiedHudHost.Opacity,0,TimeSpan.FromMilliseconds(100));
                        fade.Completed+=(_,_)=>{if(generation==unifiedContentGeneration){UnifiedHudHost.Visibility=Visibility.Collapsed;UnifiedHudHost.Children.Clear();}};
                        UnifiedHudHost.BeginAnimation(OpacityProperty,fade);
                    }
                }
                BaseHudContent.Height=double.NaN;BaseHudContent.VerticalAlignment=VerticalAlignment.Stretch;BaseHudContent.ClipToBounds=false;UnifiedHudHost.Margin=new Thickness(0);
                BaseHudContent.IsHitTestVisible=true;SetHudOpacity(BaseHudContent,1,motion,show?0:80);
                ContentScroll.MaxHeight=hudRestScrollHeight;
            }
            string key=string.Join('|',kind,notice?.Id,notice?.Sequence,detail,game,preferences.NoticeLayout,preferences.WindowOpacityPercent,preferences.CornerPercent);
            bool geometryChanged=hudMorph.Target==null || hudMorph.Target.Bounds!=target;
            if(geometryChanged || key!=unifiedKey || layoutChanged)
            {
                unifiedKey=key;appearanceWidth=width;appearanceHeight=height;resizingAppearance=motion;
                BaseHudContent.Width=hudRestSize.Width;
                double radius=show?(detail?18:19)*preferences.CornerPercent/100:RestCorner(hudRestSize.Height);
                hudMorph.Redirect(new(target,radius,((SolidColorBrush)FindResource("Surface")).Color,((SolidColorBrush)FindResource("Outline")).Color,1),motion,
                    milliseconds:show?detail?AmbientDesign.Time("expand"):AmbientDesign.Time("peek"):preferences.DisplayMode=="expanded" && height>Height?AmbientDesign.Time("expand"):AmbientDesign.Time("collapse"),delay:!show && wasActive?90:0,expanding:show);
            }
            if(!show && capsuleNoticeRest!=null && !hudMorph.Running)capsuleNoticeRest=null;
            // The old text overlay remains available to progress/hover code, but the
            // visible summary is rendered by the unified host above the same HWND.
            foreach(var card in UnifiedHudHost.Children.OfType<MusicCardView>())card.AllowMotion=HudMotion;
            RefreshCapsuleNotice(false);
            RefreshWidgetMotion();SyncNotificationPulse();
        }
        finally {updatingUnified=false;}
    }
    private static readonly DependencyProperty HudOpacityTargetProperty=DependencyProperty.RegisterAttached("HudOpacityTarget",typeof(double),typeof(MainWindow),new PropertyMetadata(double.NaN));
    private static void SetHudOpacity(UIElement element, double to, bool motion, double delay = 0)
    {
        if((double)element.GetValue(HudOpacityTargetProperty)==to)return;
        element.SetValue(HudOpacityTargetProperty,to);
        double current = element.Opacity;
        if(Math.Abs(current-to)<.001){element.BeginAnimation(OpacityProperty,null);element.Opacity=to;return;}
        element.BeginAnimation(OpacityProperty, null); element.Opacity = to;
        if (motion) element.BeginAnimation(OpacityProperty, new DoubleAnimation(current, to, TimeSpan.FromMilliseconds(130)) { BeginTime = TimeSpan.FromMilliseconds(delay), FillBehavior = FillBehavior.Stop });
    }
    private Image? stagedMusicFrame;
    private Image? CaptureHudFrame()
    {
        if(!HudMotion || UnifiedHudHost.Children.Count==0 || UnifiedHudHost.ActualWidth<=1 || UnifiedHudHost.ActualHeight<=1)return null;
        int w=(int)Math.Ceiling(Math.Min(1200,UnifiedHudHost.ActualWidth)),h=(int)Math.Ceiling(Math.Min(800,UnifiedHudHost.ActualHeight));
        var dpi=VisualTreeHelper.GetDpi(this);
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(w*dpi.DpiScaleX),(int)Math.Ceiling(h*dpi.DpiScaleY),96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Pbgra32);bitmap.Render(UnifiedHudHost);bitmap.Freeze();
        return new Image{Source=bitmap,Width=w,Height=h,Stretch=Stretch.None,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false};
    }
    private void ReplaceHudContent(FrameworkElement next, long version, bool motion, bool music, bool entering)
    {
        FrameworkElement? outgoing=motion?(music?stagedMusicFrame??CaptureHudFrame():UnifiedHudHost.Children.OfType<FrameworkElement>().LastOrDefault()):null;stagedMusicFrame=null;
        if(ReferenceEquals(outgoing,next))return;
        if(outgoing!=null){outgoing.IsHitTestVisible=false;if(outgoing.ActualWidth>1)outgoing.Width=outgoing.ActualWidth;if(outgoing.ActualHeight>1)outgoing.Height=outgoing.ActualHeight;}
        UnifiedHudHost.Children.Clear();
        if (outgoing != null) UnifiedHudHost.Children.Add(outgoing);
        UnifiedHudHost.Children.Add(next);
        if (!motion) return;
        next.Opacity = 0;
        double duration = AmbientDesign.Time("crossfade");
        var direction = new TranslateTransform(0, music ? 0 : 4); if (music) direction.X = 4;
        next.RenderTransform = direction;
        next.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(duration)) { BeginTime = TimeSpan.FromMilliseconds(entering ? 105 : 0), FillBehavior = FillBehavior.HoldEnd });
        direction.BeginAnimation(music ? TranslateTransform.XProperty : TranslateTransform.YProperty, new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(duration)) { EasingFunction = new CubicEase { EasingMode = music ? EasingMode.EaseInOut : EasingMode.EaseOut } });
        if (outgoing != null)
        {
            var previous = outgoing; var fade = new DoubleAnimation(previous.Opacity, 0, TimeSpan.FromMilliseconds(duration));
            fade.Completed += (_, _) => { if (version == unifiedContentGeneration) UnifiedHudHost.Children.Remove(previous); };
            previous.BeginAnimation(OpacityProperty, fade);
            var slide = new TranslateTransform(); previous.RenderTransform = slide;
            slide.BeginAnimation(music ? TranslateTransform.XProperty : TranslateTransform.YProperty, new DoubleAnimation(0, -4, TimeSpan.FromMilliseconds(duration)));
        }
    }
}
