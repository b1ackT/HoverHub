using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private CombatFeedbackWindow? combatFeedbackWindow;
    private void PublishFeedback(string source,string title,string body="",bool combat=false)
    {
        if(closing||preferences.InformationQuiet||Volatile.Read(ref combatDead)&&source!="external")return;
        static string Limit(string s,int max)=>new((s??"").Where(c=>!char.IsControl(c)||c=='\n').Take(max).ToArray());
        hudPresentation.SubmitFeedback(source,Limit(title,160),Limit(body,400),Math.Clamp(preferences.HudFeedbackSeconds,.4,3),DateTimeOffset.UtcNow,combat);
        RefreshUnifiedHud();
    }
    private FrameworkElement BuildFeedbackCard(HudNotice notice)
    {
        bool combat=notice.Category=="combat-feedback";var root=new Grid{Margin=new Thickness(14,9,14,9)};root.ColumnDefinitions.Add(new(){Width=new GridLength(30)});root.ColumnDefinitions.Add(new());
        var icon=new TextBlock{Text=combat?"✕":"•",FontSize=combat?23:25,VerticalAlignment=VerticalAlignment.Center,Foreground=(Brush)FindResource(combat?"Warning":"Accent")};root.Children.Add(icon);
        var lines=new StackPanel{VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(lines,1);
        lines.Children.Add(new TextBlock{Text=notice.Title,FontSize=14,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
        if(!string.IsNullOrWhiteSpace(notice.Body))lines.Children.Add(new TextBlock{Text=notice.Body,FontSize=11,Foreground=(Brush)FindResource("TextSecondary"),TextWrapping=TextWrapping.Wrap,MaxHeight=30*GlobalTypography.Scale,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,3,0,0)});
        root.Children.Add(lines);return root;
    }
    private void ShowCombatFeedback(CombatFeedback cue,bool preview=false)
    {
        if(!preview&&Volatile.Read(ref combatDead))return;
        PublishFeedback("combat",(preview?"演示 · ":"")+cue.Accolade,cue.Target+" · "+cue.StreakLabel+"\n"+cue.Detail,true);
        if(!preferences.CombatHitMarker||preferences.InformationQuiet||!IsVisible||(!preview&&!CopilotGameForeground()))return;
        var hwnd=Native.GetForegroundWindow();var r=Native.WorkArea(hwnd);
        if(!preview&&Native.GetWindowRect(hwnd,out var game))r=game;
        var dpi=VisualTreeHelper.GetDpi(this);
        combatFeedbackWindow??=new();
        combatFeedbackWindow.Present(cue,new Rect(r.Left/dpi.DpiScaleX,r.Top/dpi.DpiScaleY,(r.Right-r.Left)/dpi.DpiScaleX,(r.Bottom-r.Top)/dpi.DpiScaleY),HudMotion,preview,CombatOptions);
    }
    private void InitializeFeedbackControls(StackPanel parent)
    {
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)combatFeedbackWindow?.Hide();};
        if(!double.IsFinite(preferences.HudFeedbackSeconds))preferences.HudFeedbackSeconds=1.2;
        preferences.HudFeedbackSeconds=Math.Clamp(preferences.HudFeedbackSeconds,.4,3);
        var body=new StackPanel();body.Children.Add(new TextBlock{Text="普通通知：保留设定时长与历史。飞行／击杀即时提示：共用主 HUD，短暂停留，不加入通知历史；鼠标悬停不会延长。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,8)});
        body.Children.Add(new TextBlock{Text="即时提示停留（秒）"});
        var seconds=new Slider{Minimum=.4,Maximum=3,TickFrequency=.1,IsSnapToTickEnabled=true,Value=preferences.HudFeedbackSeconds};
        seconds.ValueChanged+=(_,_)=>{preferences.HudFeedbackSeconds=seconds.Value;preferences.Save();};body.Children.Add(seconds);
        var fx=new CheckBox{Content="确认击杀：准星附近 COD 风格标记（鼠标穿透）",IsChecked=preferences.CombatHitMarker};fx.Click+=(_,_)=>{preferences.CombatHitMarker=fx.IsChecked==true;preferences.Save();if(!preferences.CombatHitMarker)combatFeedbackWindow?.Hide();};body.Children.Add(fx);
        InitializeCombatLayerControls(body);
        body.Children.Add(new TextBlock{Text="多杀：战报时间内相邻击杀间隔 ≤8 秒；连杀遇到本人死亡重置，未知起点会明确标注。以下均为演示，不计战果。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,4)});
        var previews=new WrapPanel();foreach(var pair in new[]{("kill","预览击杀"),("double","预览双杀"),("streak5","预览五连杀")}){string kind=pair.Item1;var button=new Button{Content=pair.Item2,Margin=new Thickness(0,4,4,4)};button.Click+=(_,_)=>PreviewCombatFeedback(kind);previews.Children.Add(button);}body.Children.Add(previews);
        parent.Children.Add(new Expander{Header="即时提示与击杀反馈",Content=body,Margin=new Thickness(0,8,0,8)});
        router.Register("hud.feedback","短时 HUD 反馈，不进入通知历史",(r,ct)=>OnUi(r,()=>{PublishFeedback("external",r.String("title")??"即时提示",r.String("body")??"");return CommandResult.Ok(r,"已提交即时提示，不存入通知历史");},ct));
        router.Register("hud.combat.preview","演示透明击杀／多杀／连杀，不改变真实战果",(r,ct)=>OnUi(r,()=>{string kind=r.String("rating")??"kill";if(kind is not("kill" or "double" or "triple" or "streak5" or "streak10"))return CommandResult.Fail(r,"invalid_rating","rating 为 kill/double/triple/streak5/streak10");PreviewCombatFeedback(kind);return CommandResult.Ok(r,"演示反馈已显示");},ct));
        router.Register("hud.combat.status","读取已观察多杀／连杀及起点置信状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"击杀评价",new{combatAccolades.RapidKills,combatAccolades.ObservedStreak,combatAccolades.StreakStartKnown,primed=killFeedbackPrimed,options=CombatOptions,iconError=combatFeedbackWindow?.IconError}),ct));
    }
    private void PreviewCombatFeedback(string rating)
    {
        var cue=new CombatFeedback("演示目标","示例载具","示例武器","演示",false);
        cue=rating switch{"double"=>cue with{Accolade="DOUBLE KILL · 双杀",RapidKills=2,ObservedStreak=2},"triple"=>cue with{Accolade="TRIPLE KILL · 三杀",RapidKills=3,ObservedStreak=3},"streak5"=>cue with{Accolade="RAMPAGE · 火力全开",ObservedStreak=5,StreakStartKnown=true},"streak10"=>cue with{Accolade="UNSTOPPABLE · 势不可挡",ObservedStreak=10,StreakStartKnown=true},_=>cue};
        ShowCombatFeedback(cue,true);
    }
}

// Two independently timed layers share one non-activating transparent surface.
internal sealed class CombatFeedbackWindow:Window
{
    private readonly Grid root=new();
    private readonly Grid markerLayer=new(){HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
    private readonly Grid infoLayer=new(){VerticalAlignment=VerticalAlignment.Center};
    private long generation;
    internal string IconError {get;private set;}="";
    internal CombatFeedbackWindow()
    {
        Width=380;Height=96;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
        Topmost=true;ShowActivated=false;ShowInTaskbar=false;Focusable=false;IsHitTestVisible=false;FontFamily=new("Segoe UI Variable, Microsoft YaHei UI");
        root.Children.Add(markerLayer);root.Children.Add(infoLayer);
        root.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.Black,BlurRadius=2,ShadowDepth=1,Opacity=.9};Content=root;
        SourceInitialized+=(_,_)=>{var h=new WindowInteropHelper(this).Handle;Native.SetWindowLongPtrW(h,-20,(nint)(Native.GetWindowLongPtrW(h,-20).ToInt64()|Native.NoActivate|Native.ToolWindow|0x20));};
    }
    internal void Present(CombatFeedback cue,Rect area,bool motion,bool preview,CombatOverlayOptions options)
    {
        long version=++generation;markerLayer.BeginAnimation(OpacityProperty,null);infoLayer.BeginAnimation(OpacityProperty,null);
        markerLayer.Children.Clear();infoLayer.Children.Clear();IconError="";
        string markerError="",infoError="";
        var marker=options.ShowMarker?CombatIconRenderer.Create(options.MarkerStyle,options.MarkerImage,options.MarkerSize,out markerError):null;
        // Errors are diagnostic only; an unavailable custom image falls back to a built-in marker.
        IconError=markerError;
        if(marker!=null)markerLayer.Children.Add(marker);
        markerLayer.Width=options.MarkerSize;markerLayer.Height=options.MarkerSize;
        infoLayer.Margin=new Thickness(options.MarkerSize+12,4,8,4);
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        var icon=options.ShowInfo?CombatIconRenderer.Create(options.InfoStyle,options.InfoImage,24,out infoError):null;
        if(infoError.Length>0)IconError=string.Join("；",new[]{IconError,infoError}.Where(x=>x.Length>0));
        if(icon!=null){icon.Margin=new Thickness(0,0,8,0);row.Children.Add(icon);}
        var lines=new StackPanel{Width=280};
        void Line(string text,double size,Brush color,bool bold=false)=>lines.Children.Add(new TextBlock{Text=text,FontSize=size,Foreground=color,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis});
        var warm=new SolidColorBrush(Color.FromRgb(239,193,127));
        Line((preview?"PREVIEW · ":"")+cue.Accolade,10,warm,true);Line(cue.Target,14,Brushes.White,true);Line(cue.Detail,10,Brushes.LightGray);Line(cue.StreakLabel,11,warm,true);
        row.Children.Add(lines);infoLayer.Children.Add(row);
        bool showMarker=marker!=null,showInfo=options.ShowInfo;
        markerLayer.Opacity=showMarker?1:0;infoLayer.Opacity=showInfo?1:0;
        if(!showMarker&&!showInfo){Hide();return;}
        Width=options.MarkerSize+12+320;Height=Math.Max(96,options.MarkerSize+8);
        Left=area.Left+area.Width/2-options.MarkerSize/2;Top=area.Top+area.Height/2-Height/2;
        if(FileLog.TestDirectoryOverride!=null)Left=Top=-22000;
        Opacity=1;Show();
        double lifetime=Math.Max(showMarker?options.MarkerSeconds:0,showInfo?options.InfoSeconds:0);
        Animate(markerLayer,showMarker,options.MarkerSeconds);Animate(infoLayer,showInfo,options.InfoSeconds);
        void Animate(Grid layer,bool enabled,double seconds)
        {
            if(!enabled)return;
            var fade=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromSeconds(seconds)};
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(motion?0:1,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(Math.Min(.05,seconds*.2)))));
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(motion?seconds*.75:seconds))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds))));
            fade.Completed+=(_,_)=>{if(version==generation&&seconds==lifetime)Hide();};layer.BeginAnimation(OpacityProperty,fade);
        }
    }
}
