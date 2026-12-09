using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class WarThunderDisplayField
{
    public string Id { get; set; }=Guid.NewGuid().ToString("N");
    public string Key { get; set; }="rpm";
    public string Label { get; set; }="";
    public bool Capsule { get; set; }=true;
    public bool Detail { get; set; }=true;
    public double FontScale { get; set; }=1;
}

public partial class MainWindow
{
    private TileGalleryEditor? mainTileEditor;
    private bool tileEditorAir;
    private bool mainTileEditorReady;
    private readonly Dictionary<string,TextBlock> wtMetricViews=[];
    private string wtMetricLayout="";
    private static readonly (string Key,string Label,string Group)[] wtCatalog=
    [
        ("indicator:repair_time","维修剩余时间","地面 · 秒／维修时返回"),("indicator:is_repairing","维修状态","地面 · 条件字段"),
        ("rpm","发动机转速","地面"),("ammo","待发弹药","地面"),("crew","乘员","地面"),("speed","速度原值","地面 · 单位未校准"),
        ("ias","指示空速 IAS","飞机 · km/h"),("tas","真空速 TAS","飞机 · km/h"),("altitude","高度","飞机 · m"),
        ("mach","马赫数","飞机"),("load","过载","飞机 · G"),("climb","垂直速度","飞机 · m/s"),
        ("aoa","迎角","飞机 · °"),("fuel","剩余燃油","飞机 · kg"),("gear","起落架","飞机 · %"),
        ("flaps","襟翼","飞机 · %"),("airbrake","减速板","飞机 · %"),
        ("position","地图坐标","地图"),("direction","方向向量","地图 · 原值"),("blue","蓝方载具","地图"),("red","红方载具","地图 · 历史不提供敌人"),
        ("mission","任务状态","系统"),("refresh","轮询刷新率","系统 · Hz，不代表每个接口均返回新数据"),("kills","本次连接击毁","已核对试驾")
    ];
    private List<WarThunderDisplayField> WtDisplayFields(bool air)=>air
        ? preferences.WarThunderAirFields??=[new(){Key="ias"},new(){Key="altitude"},new(){Key="mach"},new(){Key="load"}]
        : preferences.WarThunderGroundFields??=[new(){Key="rpm"},new(){Key="ammo"},new(){Key="crew"}];
    private void InitializeWarThunderDisplay()
    {
        preferences.WarThunderObservedFields=(preferences.WarThunderObservedFields??[]).Where(ValidObservedField).Distinct().Take(512).ToList();
        ModuleContent.Children.Remove(SettingsPanel);MainHudSettings.Content=SettingsPanel;mainTileEditorReady=true;
        preferences.WarThunderGroundFields??=[new(){Key="rpm"},new(){Key="ammo"},new(){Key="crew"}];
        preferences.WarThunderAirFields??=[new(){Key="ias"},new(){Key="altitude"},new(){Key="mach"},new(){Key="load"}];
        foreach(var fields in new[]{preferences.WarThunderGroundFields,preferences.WarThunderAirFields})
        {
            fields.RemoveAll(x=>x==null || string.IsNullOrWhiteSpace(x.Key) || x.Key.Length>200);if(fields.Count>32)fields.RemoveRange(32,fields.Count-32);
            var ids=new HashSet<string>();foreach(var f in fields){if(string.IsNullOrWhiteSpace(f.Id)||!ids.Add(f.Id))f.Id=Guid.NewGuid().ToString("N");f.FontScale=double.IsFinite(f.FontScale)?Math.Clamp(f.FontScale,.75,2):1;}
        }
        var button=new Button { Content="＋ 编辑 8111 组件",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8) };
        button.Click+=(_,_)=>OpenMainTileEditor();WarThunderDataEditor.Children.Add(button);
        var repairAlert=new CheckBox {Content="维修完成时提醒（胶囊＋提示音）",IsChecked=preferences.WarThunderRepairAlert,Margin=new Thickness(0,0,0,8)};
        repairAlert.Checked+=(_,_)=>{preferences.WarThunderRepairAlert=true;preferences.Save();};
        repairAlert.Unchecked+=(_,_)=>{preferences.WarThunderRepairAlert=false;preferences.Save();};
        WarThunderDataEditor.Children.Add(repairAlert);
        router.Register("radar.widgets.status","读取地面／飞机的独立组件配置",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"8111 组件",new{ground=preferences.WarThunderGroundFields,air=preferences.WarThunderAirFields}),ct));
        if(preferences.Module=="settings")OpenMainTileEditor();
    }
    private static bool ValidObservedField(string key)=>key is {Length:>0 and <=200} && !key.Any(char.IsControl)
        && (key.StartsWith("indicator:",StringComparison.Ordinal) || key.StartsWith("state:",StringComparison.Ordinal) || key.StartsWith("map:",StringComparison.Ordinal))
        && key.Split(':',2)[1] is {Length:>0} and not "valid";
    private void RememberWarThunderFields(WarThunderSnapshot? snapshot)
    {
        if(snapshot==null)return;
        bool changed=false;
        foreach(var (prefix,values) in new[]{("indicator:",snapshot.IndicatorValues),("state:",snapshot.StateValues),("map:",snapshot.MapValues)})
            if(values!=null)foreach(string field in values.Keys)
            {
                string key=prefix+field;
                if(preferences.WarThunderObservedFields.Count<512 && ValidObservedField(key) && !preferences.WarThunderObservedFields.Contains(key))
                {preferences.WarThunderObservedFields.Add(key);changed=true;}
            }
        if(changed)preferences.Save();
    }
    private string WtFieldLabel(WarThunderDisplayField f)
    {
        if(!string.IsNullOrWhiteSpace(f.Label))return f.Label;
        if(f.Key.Contains(':')){var parts=f.Key.Split(':',2);return WarThunderFieldCatalog.Describe(parts[0],parts[1]).Label;}
        return wtCatalog.FirstOrDefault(x=>x.Key==f.Key).Label??f.Key;
    }
    private string WtFieldTooltip(WarThunderDisplayField field)
    {
        if(!field.Key.Contains(':'))return WtFieldLabel(field);
        var parts=field.Key.Split(':',2);return WarThunderFieldCatalog.Describe(parts[0],parts[1]).Tooltip(parts[0],parts[1]);
    }
    private GalleryChoice[] WtChoices()
    {
        var result=wtCatalog.Select(x=>new GalleryChoice(x.Key,x.Label,x.Group,
            x.Key.Contains(':')?WarThunderFieldCatalog.Describe(x.Key.Split(':',2)[0],x.Key.Split(':',2)[1]).Tooltip(x.Key.Split(':',2)[0],x.Key.Split(':',2)[1]):null)).ToList();
        RememberWarThunderFields(warThunderSnapshot);
        var current=new[]{("indicator:",warThunderSnapshot?.IndicatorValues),("state:",warThunderSnapshot?.StateValues),("map:",warThunderSnapshot?.MapValues)}
            .SelectMany(x=>x.Item2?.Keys.Select(k=>x.Item1+k)??[]);
        var keys=preferences.WarThunderObservedFields.Concat(current).Concat(WtDisplayFields(false).Concat(WtDisplayFields(true)).Select(x=>x.Key)).Where(ValidObservedField).Distinct();
        foreach(string key in keys)
        {
            if(result.Any(x=>x.Key==key))continue;
            var parts=key.Split(':',2);string endpoint=parts[0],field=parts[1];
            var values=endpoint switch{"indicator"=>warThunderSnapshot?.IndicatorValues,"state"=>warThunderSnapshot?.StateValues,"map"=>warThunderSnapshot?.MapValues,_=>null};
            string? raw=values?.GetValueOrDefault(field);
            var info=WarThunderFieldCatalog.Describe(endpoint,field);
            string group=endpoint switch{"indicator"=>"仪表原始字段","state"=>"state · 接口标注单位",_=>"地图参数原值"};
            result.Add(new(key,info.Label,group,info.Tooltip(endpoint,field,raw)+(raw==null?"\n当前未返回；保留已发现字段，不删除组件。":"")));
        }
        return result.ToArray();
    }
    private int WtCompactFieldLimit {get{double width=preferences.AutoCapsuleWidth?WidgetAutomaticWidth():preferences.CapsuleWidth;return width<260?1:width<340?2:3;}}
    private IEnumerable<WarThunderDisplayField> WtCapsuleFields()=>WtDisplayFields(WtAir).Where(x=>x.Capsule && (!x.Key.Contains(':') || x.Key is "indicator:repair_time" or "indicator:is_repairing") && x.Key is not("direction" or "speed")).Take(3);
    private string WtFieldValue(string key)
    {
        var s=warThunderEnabled?warThunderSnapshot:null;var v=WarThunderValuesReady?s?.Vehicle:null;var f=WtFlight;
        if(key.Contains(':'))
        {
            var parts=key.Split(':',2);var values=parts[0] switch {"indicator" when v!=null=>s?.IndicatorValues,"state" when s?.StateValid==true=>s.StateValues,"map" when s?.MapValid==true=>s.MapValues,_=>null};
            return values?.TryGetValue(parts[1],out var raw)==true?WarThunderFieldCatalog.Format(parts[0],parts[1],raw,values):"暂无数据";
        }
        double? Nonnegative(double? number)=>number is >=0?number:null;
        var p=s?.OwnPositionAvailable==true?s.Player:null;
        return key switch
        {
            "rpm"=>WtUnit(v?.Rpm is >=0?v.Rpm:null,"RPM"),"ammo"=>WtUnit(v?.ReadyAmmo is >=0?v.ReadyAmmo:null,"发"),"crew"=>WtCrew,"speed"=>WtNumber(v?.RawSpeed),
            "ias"=>WtUnit(Nonnegative(f.Ias),"km/h"),"tas"=>WtUnit(Nonnegative(f.Tas),"km/h"),"altitude"=>WtUnit(f.Altitude,"m"),"mach"=>WtMach(Nonnegative(f.Mach)),
            "load"=>WtUnit(f.Load,"G"),"climb"=>WtUnit(f.Climb,"m/s"),"aoa"=>WtUnit(f.Aoa,"°"),"fuel"=>WtUnit(Nonnegative(f.Fuel),"kg"),
            "gear"=>WtUnit(Nonnegative(f.Gear),"%"),"flaps"=>WtUnit(Nonnegative(f.Flaps),"%"),"airbrake"=>WtUnit(Nonnegative(f.Airbrake),"%"),
            "position"=>p==null?"—":$"{p.X:F3}, {p.Y:F3}","direction"=>p==null?"—":$"{p.Dx:F2}, {p.Dy:F2}",
            "blue"=>s?.MapValid==true?WarThunderMapMarkers.Read(s).Count(x=>x.Side==WarThunderMarkerSide.Blue).ToString():"—",
            "red"=>s?.MapValid==true?WarThunderMapMarkers.Read(s).Count(x=>x.Side==WarThunderMarkerSide.Red).ToString():"—",
            "mission"=>s?.MissionStatus switch{"running"=>"进行中","waiting"=>"等待中","success"=>"已完成","fail"=>"已结束",_=>"未知"},"refresh"=>warThunderEnabled?$"{WarThunderPositionHz:F1} Hz":"—","kills"=>WtKills,_=>"—"
        };
    }
    private string WtFieldCaption(WarThunderDisplayField field,bool compact=false)
    {
        string value=WtFieldValue(field.Key);
        if(compact && value.StartsWith("—",StringComparison.Ordinal))return WtFieldLabel(field)+" 未知";
        if(!compact || !string.IsNullOrWhiteSpace(field.Label))return WtFieldLabel(field)+" "+value;
        return field.Key switch {"rpm"=>WtNumber(WarThunderValuesReady && warThunderSnapshot?.Vehicle.Rpm is >=0?warThunderSnapshot.Vehicle.Rpm:null)+"转","ammo"=>value,"crew"=>"乘员 "+value,"ias"=>"IAS "+WtNumber(WtFlight.Ias),"altitude"=>value,"mach"=>"M "+value,"load"=>value,_=>WtFieldLabel(field)+" "+value};
    }
    private string WtSelectedSummary(bool two,bool compact=false)
    {
        var fields=WtCapsuleFields().Take(compact?WtCompactFieldLimit:3).Select(x=>WtFieldCaption(x,compact)).ToArray();
        if(fields.Length==0)return "WT · 未添加胶囊组件";
        int split=(fields.Length+1)/2;
        return two && fields.Length>1?string.Join(" · ",fields.Take(split))+"\n"+string.Join(" · ",fields.Skip(split)):string.Join(" · ",fields);
    }
    private void UpdateWtSelectedMetrics()
    {
        WarThunderGroundMetrics.Visibility=WarThunderAirMetrics.Visibility=Visibility.Collapsed;
        var fields=WtDisplayFields(WtAir).Where(x=>x.Detail).ToArray();
        string layout=string.Join('|',fields.Select(x=>$"{x.Id}:{WtFieldLabel(x)}:{x.FontScale}"));
        if(layout!=wtMetricLayout)
        {
            wtMetricLayout=layout;WarThunderCustomMetrics.Children.Clear();wtMetricViews.Clear();
            foreach(var f in fields)
            {
                var panel=new StackPanel {Margin=new Thickness(0,0,8,12),ToolTip=WtFieldTooltip(f)};
                panel.Children.Add(new TextBlock {Text=WtFieldLabel(f),FontSize=10,Foreground=(Brush)FindResource("TextSecondary"),TextWrapping=TextWrapping.Wrap});
                var text=new TextBlock {FontSize=16*f.FontScale,TextWrapping=TextWrapping.Wrap};panel.Children.Add(text);wtMetricViews[f.Id]=text;WarThunderCustomMetrics.Children.Add(panel);
            }
        }
        foreach(var field in fields)if(wtMetricViews.TryGetValue(field.Id,out var text))text.Text=WtFieldValue(field.Key);
        if(MainTileEditorHost.Visibility==Visibility.Visible)mainTileEditor?.UpdateValues();
    }
    private void OpenMainTileEditor()
    {
        SelectEditorSection(false,false);
        SetMiniHud(false);SetView("expanded");MainTileEditorHost.Visibility=Visibility.Visible;
        tileEditorAir=WtAir;
        foreach(var panel in new FrameworkElement[]{MediaPanel,VideoPanel,ActivityPanel,WarThunderPanel,SettingsPanel})panel.Visibility=Visibility.Collapsed;
        SettingsPanel.Visibility=Visibility.Visible;
        BuildMainTileEditor();ResizeAppearance(true);
    }
    private void MainTileEditorClick(object sender,RoutedEventArgs e)=>OpenMainTileEditor();
    private void CloseMainTileEditor(object sender,RoutedEventArgs e)
    { MainTileEditorHost.Visibility=Visibility.Collapsed;SetModule(preferences.Module=="settings"?"media":preferences.Module); }
    private void MainHudSettingsChanged(object sender,RoutedEventArgs e)=>ResizeAppearance(true);
    private void BuildMainTileEditor()
    {
        MainTileEditorBody.Children.Clear();bool wt=preferences.Module=="warthunder";
        if(!wt)
        {
            var warEditor=new Button {Content="编辑战雷 8111 组件（含维修剩余时间）",Margin=new Thickness(0,0,0,8)};
            warEditor.Click+=(_,_)=>{SetModule("warthunder");OpenMainTileEditor();};MainTileEditorBody.Children.Add(warEditor);
        }
        if(wt)MainTileEditorBody.Children.Add(new TextBlock{Text="胶囊按顺序显示前 3 个可读状态；原始字段仅供详情／诊断查看。",FontSize=11,Foreground=(Brush)FindResource("TextSecondary"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)});
        if(wt)
        {
            var profile=new ComboBox {ItemsSource=new[]{"地面载具组件","飞机组件"},SelectedIndex=tileEditorAir?1:0,Margin=new Thickness(0,0,0,6)};
            profile.SelectionChanged+=(_,_)=> {tileEditorAir=profile.SelectedIndex==1;BuildMainTileEditor();};MainTileEditorBody.Children.Add(profile);
        }
        List<WarThunderDisplayField> Fields()=>WtDisplayFields(tileEditorAir);
        void Changed(){preferences.Save();wtMetricLayout="";UpdateWarThunderPanel();mainTileEditor?.Refresh();}
        mainTileEditor=new TileGalleryEditor(
            ()=>wt?Fields().Select(x=>new GalleryTile(x.Id,WtFieldLabel(x),WtFieldValue(x.Key))).ToArray():Widgets.Select(x=>new GalleryTile(x.Id,CapsuleWidgets.Catalog.First(c=>c.Kind==x.Kind).Label,x.Kind=="mailCode"?"验证码":WidgetValue(x.Kind))).ToArray(),
            ()=>wt?WtChoices():CapsuleWidgets.Catalog.Select(x=>new GalleryChoice(x.Kind,x.Label,"HUD 组件")).ToArray(),
            key=> {if(wt){if(Fields().Count<32)Fields().Add(new(){Key=key});Changed();}else{if(Widgets.Count>=32)return;var item=new CapsuleWidget{Kind=key};Widgets.Add(item);EnsureWidgetProvider(key);ApplyWidgetChanges(item.Id);}},
            (id,index)=>{if(wt){var f=Fields().First(x=>x.Id==id);Fields().Remove(f);Fields().Insert(index,f);Changed();}else{var f=Widgets.First(x=>x.Id==id);Widgets.Remove(f);Widgets.Insert(index,f);ApplyWidgetChanges(id);}},
            id=>
            {
                var panel=new StackPanel {Margin=new Thickness(0,8,0,0)};
                void Slider(string label,double current,double min,double max,Action<double> set)
                {panel.Children.Add(new TextBlock{Text=label,FontSize=10});var slider=new Slider{Minimum=min,Maximum=max,Value=current,TickFrequency=.05};slider.ValueChanged+=(_,_)=>{set(slider.Value);if(wt){preferences.Save();wtMetricLayout="";UpdateWarThunderPanel();}else{preferences.Save();widgetLayoutKey="";RenderCapsuleWidgets();}};panel.Children.Add(slider);}
                void Check(string title,bool value,Action<bool> set)
                {var check=new CheckBox{Content=title,IsChecked=value,Margin=new Thickness(0,4,0,4)};check.Click+=(_,_)=>{set(check.IsChecked==true);if(wt){preferences.Save();wtMetricLayout="";UpdateWarThunderPanel();}else{preferences.Save();widgetLayoutKey="";RenderCapsuleWidgets();}};panel.Children.Add(check);}
                if(wt)
                {
                    var f=Fields().First(x=>x.Id==id);var label=new TextBox{Text=WtFieldLabel(f),ToolTip="自定义组件名称",MaxLength=80};
                    label.LostKeyboardFocus+=(_,_)=>{f.Label=label.Text;Changed();};panel.Children.Add(label);
                    if(!f.Key.Contains(':') && f.Key is not("direction" or "speed"))Check("显示在胶囊（前 3 项）",f.Capsule,b=>f.Capsule=b);Check("显示在详情",f.Detail,b=>f.Detail=b);Slider("字号倍率",f.FontScale,.75,2,n=>f.FontScale=n);
                }
                else {var f=Widgets.First(x=>x.Id==id);Check("显示名称",f.ShowLabel,b=>f.ShowLabel=b);Slider("字号倍率",f.FontScale,.75,2,n=>f.FontScale=n);Slider("占用列数",f.Span,1,6,n=>f.Span=(int)Math.Round(n));}
                var remove=new Button{Content="移除此组件",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,6,0,0)};
                remove.Click+=(_,_)=>{if(wt){Fields().RemoveAll(x=>x.Id==id);Changed();}else{Widgets.RemoveAll(x=>x.Id==id);ApplyWidgetChanges();mainTileEditor?.Refresh();}};panel.Children.Add(remove);return panel;
            });
        mainTileEditor.LayoutChanged+=()=>ResizeAppearance(true);
        MainTileEditorBody.Children.Add(mainTileEditor);ResizeAppearance(true);
    }
}
