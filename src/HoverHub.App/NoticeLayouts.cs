using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private bool NoticeBelow(HudNotice? notice)=>notice!=null&&notice.Category!="music"&&preferences.NoticeLayout is "card" or "flow";
    private HudNotice? FlowCurrent()
    {
        var now=DateTimeOffset.UtcNow;var e=information.History.LastOrDefault(e=>!e.Dismissed&&e.Level!="ignore"&&e.Category!="music"&&(e.Expires??e.Created.AddSeconds(e.Seconds))>now);
        return e==null?null:new(e.Id,e.Category,e.Source,e.Title,e.Body,e.Level=="important"?100:60,e.Expires??e.Created.AddSeconds(e.Seconds),e.Created.UtcTicks);
    }
    private HudNotice[] FlowRows(HudNotice current)
    {
        var now=DateTimeOffset.UtcNow;var rows=information.History.Where(e=>!e.Dismissed&&e.Level!="ignore"&&e.Category!="music"&&(e.Expires??e.Created.AddSeconds(e.Seconds))>now)
            .OrderByDescending(e=>e.Created).Take(Math.Clamp(preferences.NoticeFlowRows,1,5)).Select(e=>new HudNotice(e.Id,e.Category,e.Source,e.Title,e.Body,e.Level=="important"?100:60,e.Expires??e.Created.AddSeconds(e.Seconds),e.Created.UtcTicks)).ToList();
        rows.RemoveAll(n=>n.Id==current.Id);rows.Insert(0,current);return rows.Take(Math.Clamp(preferences.NoticeFlowRows,1,5)).ToArray();
    }
    private static string FlowSource(string source)=>source.StartsWith("system:",StringComparison.Ordinal)?source[7..]:source.StartsWith("bt:",StringComparison.Ordinal)?"行为树":source.StartsWith("aircraft:",StringComparison.Ordinal)||source.StartsWith("phrase:",StringComparison.Ordinal)||source is "combat" or "approach" or "return-navigation" or "mission-state"?"战雷助手":source is "external" or "manual"?"HoverHub":source;
    private FrameworkElement BuildFlowNotice(HudNotice current)
    {
        var stack=new StackPanel{Margin=new Thickness(10,6,10,6)};
        foreach(var original in FlowRows(current))
        {
            var notice=preferences.AmbientEnabled&&preferences.AmbientPrivacy&&!original.Transient?original with{Source="",Title="有新通知",Body="点击查看详情"}:original;
            var row=new StackPanel{Margin=new Thickness(0,4,0,4)};
            row.Children.Add(new TextBlock{Text=notice.Title,FontSize=13,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=(Brush)FindResource("TextPrimary")});
            row.Children.Add(new TextBlock{Text=FlowSource(notice.Source)+(notice.Body.Length>0?" · "+notice.Body.Replace('\n',' '):""),FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=(Brush)FindResource("TextSecondary")});
            if(!original.Transient){row.Cursor=System.Windows.Input.Cursors.Hand;row.MouseLeftButtonUp+=(_,e)=>{hudDetail=hudPinned=true;unifiedNotice=original;RefreshUnifiedHud();e.Handled=true;};}
            stack.Children.Add(row);
        }
        return stack;
    }
    private void InitializeNoticeLayouts()
    {
        if(preferences.NoticeLayout is not("morph" or "card" or "flow"))preferences.NoticeLayout="morph";
        var panel=new StackPanel();var choices=new[]{new{Id="morph",Label="胶囊形变（现有布局）"},new{Id="card",Label="下方通知卡（保留上部胶囊数据）"},new{Id="flow",Label="数据流（下方显示最近多条消息）"}};
        var picker=new ComboBox{ItemsSource=choices,DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=preferences.NoticeLayout};picker.SelectionChanged+=(_,_)=>{if(picker.SelectedValue is string value){preferences.NoticeLayout=value;preferences.Save();measuredHudKey=null;RefreshUnifiedHud(true,true);}};panel.Children.Add(picker);
        panel.Children.Add(new TextBlock{Text="三种布局共享主 HUD 与计时机制。普通通知仍进历史；飞行、切换机场等即时提示短暂显示，不进历史。音乐保留独立布局。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,5)});
        var count=new Slider{Minimum=1,Maximum=5,Value=Math.Clamp(preferences.NoticeFlowRows,1,5),TickFrequency=1,IsSnapToTickEnabled=true};var label=new TextBlock{Text=$"数据流最多 {count.Value:0} 条"};count.ValueChanged+=(_,_)=>{preferences.NoticeFlowRows=(int)count.Value;label.Text=$"数据流最多 {count.Value:0} 条";preferences.Save();measuredHudKey=null;RefreshUnifiedHud(true,true);};panel.Children.Add(label);panel.Children.Add(count);
        ActivityPanel.Children.Insert(0,new Expander{Header="通知布局 · 形变／下方卡片／数据流",Content=panel,Margin=new Thickness(0,5,0,8)});
        router.Register("hud.notice.layout","选择通知布局 morph/card/flow",(r,ct)=>OnUi(r,()=>{string? value=r.String("value");if(value is not("morph" or "card" or "flow"))return CommandResult.Fail(r,"invalid_layout","value 为 morph/card/flow");picker.SelectedValue=value;return CommandResult.Ok(r,"通知布局已保存");},ct));
    }
}
