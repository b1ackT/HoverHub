using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private sealed record HudMeasureKey(string Id,long Sequence,string Title,string Body,bool Detail,bool Pinned,int Unread,
        double RestWidth,double RestHeight,double WorkWidth,double WorkHeight,double Dpi,int Artwork,string Session,bool Progress,bool ControlMessage,long HistoryRevision,string Layout);
    private HudMeasureKey? measuredHudKey;
    private long measuredHudRevision;
    private FrameworkElement? measuredHudContent;
    private HudSizeDecision? measuredHudSize;
    private long hudMeasureCount;
    private readonly Grid hudMeasureHost=new(){Width=0,Height=0,Visibility=Visibility.Hidden,IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};

    private (FrameworkElement Content,HudSizeDecision Size) MeasureHudContent(HudNotice notice,Rect rest,Rect work,bool detail,bool game,int unread)
    {
        if(notice.Transient){detail=false;unread=0;}
        bool music=notice.Category=="music";
        var state=music?MusicForNotice(notice):null;
        var model=state==null?null:GetMusicViewModel(state);
        var key=new HudMeasureKey(notice.Id,notice.Sequence,notice.Title,notice.Body,detail,hudPinned,unread,
            rest.Width,rest.Height,work.Width,work.Height,VisualTreeHelper.GetDpi(this).DpiScaleX,
            hudArtwork.TryGetValue(notice.Id,out var artwork)?artwork.GetHashCode():0,
            model?.SessionId??"",model?.HasProgress??false,model?.HasControlMessage??false,
            detail && !music?information.Revision:0,preferences.NoticeLayout+"|"+(preferences.NoticeLayout=="flow"?string.Join(",",FlowRows(notice).Select(n=>n.Id)):""));
        if(key==measuredHudKey && measuredHudContent!=null && measuredHudSize!=null)return(measuredHudContent,measuredHudSize);
        HudSizePolicy policy=notice.Transient||music || notice.Category is "system-state" or "volume"?HudSizePolicy.StableTemplate:
            detail || game?HudSizePolicy.Progressive:HudSizePolicy.AdaptiveContent;
        double maxWidth=NoticeBelow(notice)?rest.Width:Math.Max(rest.Width,notice.Transient?400:music?380:detail?640:game?400:480);
        double maxHeight=preferences.NoticeLayout=="flow"&&!music&&!detail?Math.Min(260,Math.Max(64,work.Height-rest.Height-22)):notice.Transient?100:detail?Math.Min(640,work.Height*.8):game?120:180;
        FrameworkElement content=music?BuildMusicCard(notice,Math.Max(280,rest.Width),detail):preferences.NoticeLayout=="flow"&&!detail?BuildFlowNotice(notice):BuildMeasuredNotice(notice,detail,unread,maxHeight);
        if(NoticeBelow(notice))content=new Border{Background=(Brush)FindResource("SurfaceSecondary"),BorderBrush=(Brush)FindResource("Outline"),BorderThickness=new Thickness(.6),CornerRadius=new CornerRadius(14*preferences.CornerPercent/100),Margin=new Thickness(5,0,5,5),Child=content};
        var available=new Size(Math.Max(1,work.Width-16),Math.Max(1,work.Height-16-(NoticeBelow(notice)?rest.Height+6:0)));
        // Measure on this HWND's visual tree so inherited font, language and DPI match reveal.
        hudMeasureHost.Children.Add(content);
        HudSizeResolver.PrepareBindings(content);GlobalTypography.ApplyTo(content);
        HudSizeDecision decision;
        try { decision=HudSizeResolver.Resolve(content,new(policy,available,Math.Max(280,rest.Width),
            detail?360:260,maxWidth,Math.Min(maxHeight,Math.Max(48,rest.Height)),maxHeight,VisualTreeHelper.GetDpi(this).DpiScaleX)); }
        finally { hudMeasureHost.Children.Remove(content); }
        measuredHudKey=key;measuredHudContent=content;measuredHudSize=decision;hudMeasureCount++;measuredHudRevision++;
        return(content,decision);
    }

    private FrameworkElement BuildMeasuredNotice(HudNotice notice,bool detail,int unread,double maxHeight)
    {
        if(notice.Transient)return BuildFeedbackCard(notice);
        var stack=new StackPanel{Margin=new Thickness(16,12,16,12),VerticalAlignment=VerticalAlignment.Top};
        var header=new Grid();header.ColumnDefinitions.Add(new(){Width=new GridLength(48)});header.ColumnDefinitions.Add(new());header.ColumnDefinitions.Add(new(){Width=new GridLength(30)});
        var icon=new Border{Width=36,Height=36,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,
            Background=(Brush)FindResource("SurfaceSecondary"),CornerRadius=new CornerRadius(8),Child=AmbientDesign.Icon(notice.Category=="kill"?"radar":"notification",18)};
        if(hudArtwork.TryGetValue(notice.Id,out var image))
        {icon.Child=new Image{Source=image,Stretch=Stretch.UniformToFill};icon.Clip=new RectangleGeometry(new Rect(0,0,36,36),8,8);}
        header.Children.Add(icon);
        var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
        string source=notice.Source.StartsWith("system:",StringComparison.Ordinal)?notice.Source[7..]:notice.Source.StartsWith("preview:",StringComparison.Ordinal)?"预览":notice.Source;
        if(notice.Category is "manual" or "operation")source="HoverHub";
        if(source.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))source=source[..^4];
        text.Children.Add(new TextBlock{Text=(source.Length>40?source[..40]+"…":source)+(unread>1?$"  ·  {unread} 条未读":""),FontSize=10,Foreground=(Brush)FindResource("Muted"),TextTrimming=TextTrimming.CharacterEllipsis});
        text.Children.Add(new TextBlock{Text=string.IsNullOrWhiteSpace(notice.Title)?"新通知":notice.Title,FontSize=14,FontWeight=FontWeights.SemiBold,
            TextWrapping=TextWrapping.Wrap,LineHeight=18,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,MaxHeight=36,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,3,0,0),Foreground=(Brush)FindResource("TextPrimary")});
        if(!detail && !string.IsNullOrWhiteSpace(notice.Body))text.Children.Add(new TextBlock{Text=notice.Body,FontSize=12,TextWrapping=TextWrapping.Wrap,
            LineHeight=15,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,MaxHeight=30,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,3,0,0),Foreground=(Brush)FindResource("TextSecondary")});
        text.Cursor=System.Windows.Input.Cursors.Hand;text.ToolTip="点击查看详情 · 右键收起";
        text.MouseLeftButtonUp+=(_,e)=>{hudDetail=!detail;hudPinned=hudDetail;RefreshUnifiedHud();e.Handled=true;};
        text.MouseRightButtonUp+=(_,e)=>{hudPresentation.Remove(notice.Id);unifiedNotice=null;hudHoverHoldUntil=default;hudDetail=hudPinned=false;RefreshUnifiedHud();e.Handled=true;};
        Grid.SetColumn(text,1);header.Children.Add(text);
        var expand=NoticeIcon(detail?"M 3,11 L 8,6 L 13,11":"M 3,6 L 8,11 L 13,6",detail?"返回摘要":"查看详情");
        expand.Click+=(_,_)=>{hudDetail=!detail;hudPinned=hudDetail;RefreshUnifiedHud();};Grid.SetColumn(expand,2);header.Children.Add(expand);stack.Children.Add(header);
        if(detail)
        {
            var body=new StackPanel();
            if(!string.IsNullOrWhiteSpace(notice.Body))body.Children.Add(NoticeParagraph(notice.Body));
            if(image!=null)body.Children.Add(new Image{Source=image,MaxHeight=160,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,4)});
            foreach(var item in information.History.Where(x=>x.Unread && x.Category!="music" && x.Level!="ignore" && x.Id!=notice.Id).Reverse().Take(19))
                body.Children.Add(NoticeParagraph(item.Source+" · "+item.Title+"\n"+item.Body));
            stack.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                MaxHeight=Math.Max(32,maxHeight-128),Margin=new Thickness(0,6,0,4)});
            var actions=new WrapPanel();
            var read=NoticeIcon("M 2,8 L 6,12 L 14,3","全部已读");read.Click+=(_,_)=>{information.MarkRead();hudPresentation.Clear();unifiedNotice=null;hudHoverHoldUntil=default;hudDetail=hudPinned=false;QueueInformationSave();TickAmbient();RefreshUnifiedHud();};actions.Children.Add(read);
            var pin=NoticeIcon("M 5,2 L 11,2 L 10,6 L 13,9 L 3,9 L 6,6 Z M 8,9 L 8,15",hudPinned?"取消固定":"固定");pin.Click+=(_,_)=>{hudPinned=!hudPinned;RefreshUnifiedHud();};actions.Children.Add(pin);
            if(notice.Source.StartsWith("system:",StringComparison.OrdinalIgnoreCase))
            {var reply=NoticeIcon("M 6,3 L 2,7 L 6,11 M 2,7 L 9,7 Q 14,7 14,13","打开 Windows 原通知／回复");reply.Click+=(_,_)=>Native.OpenNotificationCenter();actions.Children.Add(reply);}
            stack.Children.Add(actions);
        }
        return stack;
    }
    private TextBlock NoticeParagraph(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=(Brush)FindResource("TextPrimary"),Margin=new Thickness(0,4,0,7)};
    private Button NoticeIcon(string data,string label)
    {
        var button=new Button{Content=new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stroke=(Brush)FindResource("TextPrimary"),StrokeThickness=1.4,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=16,Height=16},Width=28,Height=28,Padding=new Thickness(0),VerticalAlignment=VerticalAlignment.Center,ToolTip=label};
        System.Windows.Automation.AutomationProperties.SetName(button,label);return button;
    }
}
