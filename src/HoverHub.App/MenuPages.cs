using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace HoverHub.App;

internal sealed class MenuPages : StackPanel
{
    internal string Selected { get; private set; }="";
    internal IReadOnlyDictionary<string,StackPanel> Pages=>pages;
    private readonly Dictionary<string,StackPanel> pages=[];
    private readonly Dictionary<string,Button> buttons=[];
    private readonly Action changed;
    internal MenuPages(IEnumerable<string> names,Action changed)
    {
        this.changed=changed;var bar=new WrapPanel{Margin=new Thickness(0,0,0,10)};Children.Add(bar);var host=new Grid();Children.Add(host);
        foreach(string name in names)
        {
            var page=new StackPanel{Visibility=Visibility.Collapsed};pages[name]=page;host.Children.Add(page);
            var button=new Button{Content=name,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,4,4)};buttons[name]=button;bar.Children.Add(button);button.Click+=(_,_)=>Select(name);
        }
        if(pages.Count>0)Select(pages.Keys.First());
    }
    internal void Select(string name)
    {
        if(!pages.ContainsKey(name))return;Selected=name;foreach(var (key,page) in pages){page.Visibility=key==name?Visibility.Visible:Visibility.Collapsed;buttons[key].Background=(Brush)Application.Current.FindResource(key==name?"SurfaceSecondary":"Surface");buttons[key].Foreground=(Brush)Application.Current.FindResource(key==name?"Accent":"TextSecondary");}changed();
    }
}
public partial class MainWindow
{
    private MenuPages? settingsPages,warThunderPages;
    private void SelectEditorSection(bool settings,bool resize=true)
    {MainTileEditorBody.Visibility=settings?Visibility.Collapsed:Visibility.Visible;MainHudSettings.Visibility=settings?Visibility.Visible:Visibility.Collapsed;if(settings){SettingsPanel.Visibility=Visibility.Visible;MainHudSettings.IsExpanded=true;}if(resize)ResizeAppearance(true);}
    private void InitializeMenuPages()
    {
        HashSet<string> Names(DependencyObject root)
        {
            var result=new HashSet<string>();void Walk(DependencyObject d){if(d is FrameworkElement f && f.Name.Length>0)result.Add(f.Name);foreach(object child in LogicalTreeHelper.GetChildren(d))if(child is DependencyObject c)Walk(c);}Walk(root);return result;
        }
        var settingChildren=SettingsPanel.Children.Cast<UIElement>().ToArray();SettingsPanel.Children.Clear();
        settingsPages=new(new[]{"外观","布局","通知","网络","音乐","工具"},()=>{if(IsLoaded)ResizeAppearance(true);});SettingsPanel.Children.Add(settingsPages);
        string Group(UIElement element)
        {
            var names=Names(element);string text=element switch{Expander e=>e.Header?.ToString()??"",TextBlock t=>t.Text,Button b=>b.Content?.ToString()??"",_=>""};
            if(names.Any(n=>n.Contains("Notification")||n.Contains("Information")||n.Contains("Pulse")) || text.Contains("环境交互") || text.Contains("信息分层"))return "通知";
            if(names.Any(n=>n.Contains("Process")||n.Contains("FileLock")) || text.Contains("War Thunder"))return "工具";
            if(names.Any(n=>n.Contains("Lyrics")) || text.Contains("网易云"))return "音乐";
            if(names.Any(n=>n.Contains("Clash")||n=="NetworkButton") || text.Contains("节点"))return "网络";
            if(names.Any(n=>n.Contains("CapsuleWidget")||n is "ScrollButton" or "AutoWidthButton" or "MetricsButton" or "CpuButton" or "MemoryButton") || text.Contains("布局") || text.Contains("组件") || element is System.Windows.Controls.Primitives.UniformGrid || element is Grid)return "布局";
            return "外观";
        }
        foreach(var child in settingChildren)settingsPages.Pages[Group(child)].Children.Add(child);
        var hover=new StackPanel{Margin=new Thickness(0,0,0,12)};var reveal=new CheckBox{Content="鼠标悬停时显形（仅背景，文字不变）",IsChecked=preferences.HoverSurfaceReveal};hover.Children.Add(reveal);
        var label=new TextBlock{Text=$"显形后背景不透明度：{preferences.HoverSurfacePercent:0}%"};hover.Children.Add(label);
        var slider=new Slider{Minimum=0,Maximum=100,Value=preferences.HoverSurfacePercent,TickFrequency=1,IsSnapToTickEnabled=true,ToolTip="显形时至少保持基础背景不透明度"};hover.Children.Add(slider);
        reveal.Click+=(_,_)=>{preferences.HoverSurfaceReveal=reveal.IsChecked==true;preferences.Save();ApplyWindowVisuals();};slider.ValueChanged+=(_,_)=>{preferences.HoverSurfacePercent=slider.Value;label.Text=$"显形后背景不透明度：{slider.Value:0}%";visualSaveTimer.Stop();visualSaveTimer.Start();ApplyWindowVisuals();};settingsPages.Pages["外观"].Children.Insert(0,hover);
        var children=WarThunderPanel.Children.Cast<UIElement>().ToArray();WarThunderPanel.Children.Clear();
        foreach(var common in children.Where(x=>x is Grid || x is FrameworkElement{Name:"WarThunderConnectionText"}))WarThunderPanel.Children.Add(common);
        warThunderPages=new(new[]{"仪表","导航","姿态","地图","战绩","副驾驶","实验"},()=>{if(IsLoaded)ResizeAppearance(true);});WarThunderPanel.Children.Add(warThunderPages);
        foreach(var child in children.Where(x=>!WarThunderPanel.Children.Contains(x)))
        {
            string title=child switch{Expander e=>e.Header?.ToString()??"",Button b=>b.Content?.ToString()??"",_=>""};var names=Names(child);string page="仪表";
            if(title.Contains("姿态"))page="姿态";
            else if(title.Contains("Copilot") || names.Any(x=>x.Contains("Copilot")) || child is ComboBox)page="副驾驶";
            else if(title.Contains("降落") || title.Contains("进近"))page="导航";
            else if(title.Contains("狗牌") || title.Contains("战绩") || title.Contains("连杀") || title.Contains("战报"))page="战绩";
            else if(title.Contains("截图") || title.Contains("RWR") || title.Contains("高级") || title.Contains("Ghost"))page="实验";
            else if(title.Contains("地图") || title.Contains("Minimap") || title.Contains("3D"))page="地图";
            warThunderPages.Pages[page].Children.Add(child);
        }
        var sections=new WrapPanel{Margin=new Thickness(0,0,0,8)};foreach(var (name,isSettings) in new[]{("组件库",false),("偏好分类",true)}){var button=new Button{Content=name,Margin=new Thickness(0,0,6,0)};button.Click+=(_,_)=>SelectEditorSection(isSettings);sections.Children.Add(button);}MainTileEditorHost.Children.Insert(1,sections);
        SelectEditorSection(false,false);
    }
}
