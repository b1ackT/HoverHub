using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private string capsuleNoticeKey = "";
    private HudNotice? capsuleNotice;
    private readonly CapsuleNoticeClock capsuleReadClock = new();
    private string capsuleScrollPlan = "";
    private bool CapsuleNoticeVisible => CapsuleNoticeOverlay.Visibility == Visibility.Visible;
    private void RefreshCapsuleNotice(bool animate = true)
    {
        bool show = IsVisible && preferences.DisplayMode == "capsule" && !editingLayout && !widgetResizeEditing && !hudLayoutSuspended
            && !preferences.InformationQuiet;
        show&=!NoticeBelow(unifiedNotice);
        var notice = unifiedNotice;
        if (preferences.AmbientEnabled && notice?.Transient!=true)
        {
            if (ambient.Stage is not (AmbientStage.Peek or AmbientStage.Detail))
                notice = ambient.Deferred ? null : hudPresentation.Current(DateTimeOffset.UtcNow);
            if (notice != null && preferences.AmbientPrivacy && ambient.Stage != AmbientStage.Detail)
                notice = notice with { Source="",Title="有新通知",Body="悬停查看，点击微型 HUD 展开详情" };
        }
        if(notice?.Transient==true){CapsuleWidgetViewport.Opacity=SummaryText.Opacity=WarThunderCapsuleText.Opacity=1;capsuleNotice=notice;CapsuleNoticeOverlay.Visibility=Visibility.Collapsed;capsuleReadClock.Clear();capsuleScrollPlan="";return;}
        capsuleNotice = show ? notice : null;
        show &= notice != null;
        if (!show)
        {
            CapsuleWidgetViewport.Opacity=SummaryText.Opacity=WarThunderCapsuleText.Opacity=1;
            CapsuleNoticeOverlay.Visibility = Visibility.Collapsed;
            CapsuleNoticeOverlay.ToolTip = null;
            CapsuleNoticeTitle.Text = CapsuleNoticeBody.Text = "";
            capsuleNoticeKey = "";
            capsuleReadClock.Clear(); capsuleScrollPlan = "";
            ResetCapsuleScroll(CapsuleNoticeTitle); ResetCapsuleScroll(CapsuleNoticeBody);
            UpdateMiniHud();
            return;
        }
        int count = information.History.Where(x => x.Unread && x.Category != "music" && x.Level != "ignore").Sum(x => x.Count);
        static string Line(string value) => value.Replace('\r',' ').Replace('\n',' ').Trim();
        string title = notice == null ? "新通知" : Line(notice.Title);
        string source = notice == null ? "" : notice.Category=="music"?MusicSessionState.SourceLabel(notice.Source):Line(notice.Source);
        if (source.StartsWith("system:",StringComparison.Ordinal)) source = source[7..];
        if (source.StartsWith("preview:",StringComparison.Ordinal)) source = "预览";
        if (source.Length > 18) source = source[..17] + "…";
        if (title.Length == 0) title = "新通知";
        string body = notice == null ? "" : Line(notice.Body);
        bool two = CompactHeader.Height >= 48;
        string heading = (source.Length > 0 ? source + " · " : "") + title;
        if (count > 1 && notice?.Category != "music") heading += $" · {count}条";
        string text = two || body.Length == 0 ? heading : heading + " · " + body;
        string key = string.Join('|',notice?.Id,notice?.Sequence,heading,body,two);
        bool changed = capsuleNoticeKey != key;
        capsuleNoticeKey = key;
        CapsuleNoticeTitle.Text = text;
        CapsuleNoticeBody.Text = body;
        CapsuleNoticeTitle.FontSize = Math.Clamp(widgetLayout?.FontSize ?? preferences.CapsuleBaseFont,10,16);
        CapsuleNoticeBody.FontSize = Math.Max(10,CapsuleNoticeTitle.FontSize-1);
        CapsuleNoticeBody.Visibility = two && body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        CapsuleNoticeOverlay.ToolTip = heading + (body.Length > 0 ? "\n" + body : "") + "\n悬停查看摘要，点击微型 HUD 展开通知详情";
        CapsuleNoticeOverlay.Visibility = Visibility.Visible;
        CapsuleWidgetViewport.Opacity=SummaryText.Opacity=WarThunderCapsuleText.Opacity=0;
        ConfigureCapsuleScroll(notice!);
        StopSummaryScroll(); StopWidgetMotion();
        if (changed) SetHudOpacity(CapsuleNoticeOverlay,1,animate && IsLoaded && HudMotion);
        UpdateMiniHud();
        UpdateCapsuleProgress();
    }
    private static void ResetCapsuleScroll(TextBlock text)
    {
        if(text.RenderTransform is TranslateTransform old) old.BeginAnimation(TranslateTransform.XProperty,null);
        text.RenderTransform=Transform.Identity; text.Width=double.NaN; text.TextTrimming=TextTrimming.CharacterEllipsis;
    }
    private void ConfigureCapsuleScroll(HudNotice notice)
    {
        if(notice.Category=="music")
        {ResetCapsuleScroll(CapsuleNoticeTitle);ResetCapsuleScroll(CapsuleNoticeBody);return;}
        double width=CapsuleNoticeTitleViewport.ActualWidth;
        if(width<1) width=Math.Max(40,SummaryViewport.ActualWidth-4);
        double speed=preferences.CapsuleNoticeScrollSpeed;
        string plan=string.Join('|',notice.Id,notice.Sequence,CapsuleNoticeTitle.Text,CapsuleNoticeBody.Text,CapsuleNoticeBody.Visibility,CapsuleNoticeTitle.FontSize,CapsuleNoticeBody.FontSize,width,speed,HudMotion);
        if(capsuleScrollPlan==plan) return;
        double Measure(TextBlock text)=>new FormattedText(text.Text,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface(text.FontFamily,text.FontStyle,text.FontWeight,text.FontStretch),text.FontSize,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
        double titleWidth=Measure(CapsuleNoticeTitle),bodyWidth=CapsuleNoticeBody.Visibility==Visibility.Visible ? Measure(CapsuleNoticeBody) : 0;
        double distance=Math.Max(0,Math.Max(titleWidth,bodyWidth)-width);
        var now=DateTimeOffset.UtcNow;
        var entry=information.History.FirstOrDefault(x=>x.Id==notice.Id);
        capsuleReadClock.Configure(notice.Id+":"+notice.Sequence,now,distance,speed,entry?.Seconds ?? Math.Clamp((notice.Until-now).TotalSeconds,1,120));
        hudPresentation.ExtendUntil(notice.Id,capsuleReadClock.Until);
        if(entry!=null) entry.Expires=capsuleReadClock.Until;
        if(unifiedNotice?.Id==notice.Id && unifiedNotice.Sequence==notice.Sequence && unifiedNotice.Until<capsuleReadClock.Until)
            unifiedNotice=unifiedNotice with { Until=capsuleReadClock.Until };
        capsuleScrollPlan=plan;
        void Scroll(TextBlock text,double fullWidth)
        {
            ResetCapsuleScroll(text);
            double travel=fullWidth-width;
            if(travel<=1 || !HudMotion) return;
            text.Width=fullWidth; text.HorizontalAlignment=HorizontalAlignment.Left; text.TextTrimming=TextTrimming.None;
            double from=-capsuleReadClock.Offset(travel,speed,now);
            var transform=new TranslateTransform(from,0); text.RenderTransform=transform;
            double wait=Math.Max(0,.8-(now-capsuleReadClock.Started).TotalSeconds);
            double seconds=Math.Max(0,(travel+from)/speed);
            if(seconds<=0) return;
            transform.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(from,-travel,TimeSpan.FromSeconds(seconds)) { BeginTime=TimeSpan.FromSeconds(wait),FillBehavior=FillBehavior.HoldEnd });
        }
        Scroll(CapsuleNoticeTitle,titleWidth); Scroll(CapsuleNoticeBody,bodyWidth);
    }
    private bool OpenCapsuleNoticeDetail()
    {
        if (!CapsuleNoticeVisible) return false;
        hudDetail = hudPinned = true; RefreshUnifiedHud();
        return true;
    }
}
