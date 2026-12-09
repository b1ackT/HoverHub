using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using HoverHub.Core;
using Microsoft.Win32;
namespace HoverHub.App;

internal sealed class BehaviorEditorWindow : Window
{
    private readonly BlackboardRegistry board;
    private readonly IReadOnlyDictionary<string,CopilotActionDefinition> actions;
    private readonly Func<BoardSnapshot?> snapshot;
    private readonly Func<IReadOnlyDictionary<string,BehaviorTrace>> traces;
    private readonly Func<string[]> logs;
    private readonly Func<BehaviorTreeDefinition,bool,string> apply;
    private readonly Action pause;
    private readonly Action<bool,BoardSnapshot?> simulation;
    private BehaviorTreeDefinition document;
    private string graphName="主树";
    private BehaviorTreeDefinition Graph=>graphName=="主树"?document:document.Subtrees[graphName];
    private BehaviorNode? selected;
    private string? linkFrom;
    private readonly Canvas canvas=new(){Width=5000,Height=4000,Background=Brushes.Transparent,AllowDrop=true};
    private readonly ScrollViewer viewport=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    private readonly StackPanel properties=new(){Margin=new Thickness(8)};
    private readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
    private readonly DataGrid monitor=new(){IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false};
    private readonly TextBox logView=new(){IsReadOnly=true,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    private readonly TextBox simJson=new(){AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Text="{\n  \"telemetry.valid\": true,\n  \"session.active\": true,\n  \"flight.phase\": \"Cruise\",\n  \"aircraft.fuel_percent\": 15,\n  \"copilot.enabled\": true,\n  \"copilot.mode\": \"normal\"\n}"};
    private readonly CheckBox simToggle=new(){Content="模拟模式（动作仅写日志）",Margin=new Thickness(6)};
    private readonly ComboBox graphPicker=new(){Width=140,Margin=new Thickness(4)};
    private readonly ScaleTransform zoom=new(1,1);
    private readonly Dictionary<string,Border> nodeViews=[];
    private readonly Dictionary<string,TextBlock> nodeStatuses=[];
    private readonly Stack<string> undo=[],redo=[];
    private readonly DispatcherTimer debugTimer=new(){Interval=TimeSpan.FromMilliseconds(250)};
    private bool syncingGraphs;
    private string presetName="Flight Assistant";
    private readonly Dictionary<string,BehaviorTreeDefinition> presetDrafts=[];
    private readonly TextBox search=new(){ToolTip="搜索节点类型或节点名称",Margin=new Thickness(6)};
    private BoardSnapshot[] replayFrames=[];
    private int replayPosition;
    internal BehaviorEditorWindow(BlackboardRegistry board,IReadOnlyDictionary<string,CopilotActionDefinition> actions,Func<BoardSnapshot?> snapshot,Func<IReadOnlyDictionary<string,BehaviorTrace>> traces,Func<string[]> logs,BehaviorTreeDefinition document,Func<BehaviorTreeDefinition,bool,string> apply,Action pause,Action<bool,BoardSnapshot?> simulation)
    {
        this.board=board;this.actions=actions;this.snapshot=snapshot;this.traces=traces;this.logs=logs;this.document=document;this.apply=apply;this.pause=pause;this.simulation=simulation;
        Title="HoverHub · Copilot V0.3 行为树编辑器";Width=1240;Height=840;MinWidth=950;MinHeight=650;Background=(Brush)Application.Current.FindResource("Surface");Foreground=Brushes.Gainsboro;
        Resources[SystemColors.WindowBrushKey]=Resources[SystemColors.ControlBrushKey]=new SolidColorBrush(Color.FromRgb(53,55,60));Resources[SystemColors.WindowTextBrushKey]=Resources[SystemColors.ControlTextBrushKey]=Brushes.Gainsboro;
        monitor.Background=monitor.RowBackground=(Brush)Application.Current.FindResource("SurfaceSecondary");monitor.Foreground=Brushes.Gainsboro;
        monitor.ColumnHeaderStyle=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader)){Setters={new Setter(Control.BackgroundProperty,new SolidColorBrush(Color.FromRgb(53,55,60))),new Setter(Control.ForegroundProperty,Brushes.Gainsboro)}};
        var root=new DockPanel();Content=root;var toolbar=new WrapPanel{Margin=new Thickness(6)};DockPanel.SetDock(toolbar,Dock.Top);root.Children.Add(toolbar);
        void Tool(string name,Action action){var b=new Button{Content=name,Margin=new Thickness(2),Padding=new Thickness(9,5,9,5)};b.Click+=(_,_)=>Guard(action);toolbar.Children.Add(b);}
        Tool("新建",()=>{Remember();document=new(){Nodes=[new(){Type=BehaviorNodeType.Root,Name="Root",Position=new(){X=60,Y=60}}]};graphName="主树";SyncGraphs();Draw();});
        Tool("保存",()=>Save(false));Tool("加载",Import);Tool("运行／应用",()=>Save(true));Tool("暂停",()=>{pause();status.Text="已暂停；后台遥测保持运行。";});
        Tool("验证",()=>{var errors=Validate();status.Text=errors.Length==0?"验证通过":string.Join("\n",errors);});Tool("默认预设",()=>{Remember();document=CopilotPresets.Create(presetName);graphName="主树";SyncGraphs();Draw();});
        var presets=new ComboBox{ItemsSource=CopilotPresets.Names,Width=160,Margin=new Thickness(4),SelectedItem=CopilotPresets.Names.Contains(document.Name)?document.Name:presetName};toolbar.Children.Add(presets);
        presetName=presets.SelectedItem?.ToString()??presetName;
        presets.SelectionChanged+=(_,_)=>Guard(()=>{presetDrafts[presetName]=document.Copy();Remember();presetName=presets.SelectedItem?.ToString()??"Flight Assistant";
            string path=System.IO.Path.Combine(FileLog.DirectoryPath,"copilot-presets",presetName+".json");
            document=presetDrafts.TryGetValue(presetName,out var saved)?saved.Copy():File.Exists(path)?JsonSerializer.Deserialize<BehaviorTreeDefinition>(File.ReadAllText(path),BehaviorTreeDefinition.Json)??CopilotPresets.Create(presetName):CopilotPresets.Create(presetName);graphName="主树";selected=null;SyncGraphs();Draw();});
        Tool("自动布局",AutoLayout);Tool("适配视图",FitView);Tool("撤销",()=>History(undo,redo));Tool("重做",()=>History(redo,undo));Tool("导出 JSON",Export);
        Tool("载入飞行记录",()=>_=LoadReplay());Tool("回放下一帧",()=>{if(replayFrames.Length==0){status.Text="请先载入 JSONL 飞行记录";return;}pause();simulation(true,replayFrames[replayPosition]);status.Text=$"离线回放 {replayPosition+1}/{replayFrames.Length}，动作仅写日志；点击运行验证。原始时间：{replayFrames[replayPosition].Time:O}";replayPosition=(replayPosition+1)%replayFrames.Length;});
        Tool("新建子树",()=>{Remember();string name="Subtree"+(document.Subtrees.Count+1);while(document.Subtrees.ContainsKey(name))name+="_";document.Subtrees[name]=new(){Name=name,Nodes=[new(){Type=BehaviorNodeType.Root,Name="Root",Position=new(){X=50,Y=50}}]};graphName=name;SyncGraphs();Draw();});
        toolbar.Children.Add(graphPicker);graphPicker.SelectionChanged+=(_,_)=>{if(syncingGraphs)return;graphName=graphPicker.SelectedItem?.ToString()??"主树";selected=null;Draw();};
        var hz=new TextBox{Text=document.TickHz.ToString(System.Globalization.CultureInfo.InvariantCulture),Width=45,ToolTip="Tick Hz，1–20"};toolbar.Children.Add(hz);hz.LostKeyboardFocus+=(_,_)=>{if(double.TryParse(hz.Text,out var value)){Remember();document.TickHz=value;}};
        DockPanel.SetDock(status,Dock.Bottom);root.Children.Add(status);
        var grid=new Grid();root.Children.Add(grid);grid.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});grid.RowDefinitions.Add(new(){Height=new GridLength(235)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(160)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(300)});
        var library=new ListBox{ItemsSource=Enum.GetValues<BehaviorNodeType>(),Margin=new Thickness(6),Background=new SolidColorBrush(Color.FromRgb(53,55,60)),Foreground=Brushes.Gainsboro};var libraryPanel=new DockPanel();DockPanel.SetDock(search,Dock.Top);libraryPanel.Children.Add(search);libraryPanel.Children.Add(library);grid.Children.Add(libraryPanel);
        search.TextChanged+=(_,_)=>{library.ItemsSource=Enum.GetValues<BehaviorNodeType>().Where(t=>t.ToString().Contains(search.Text,StringComparison.OrdinalIgnoreCase)).ToArray();foreach(var (id,view) in nodeViews)view.Opacity=search.Text.Length==0||Graph.Nodes.Any(n=>n.Id==id&&(n.Name.Contains(search.Text,StringComparison.OrdinalIgnoreCase)||n.Type.ToString().Contains(search.Text,StringComparison.OrdinalIgnoreCase)))?1:.35;};
        var templates=new WrapPanel{Margin=new Thickness(4)};foreach(var (name,phase,seconds,phrase) in new[]{("持续爬升","Climb",60d,"flight.long_climb"),("持续下降","Descent",45d,"flight.long_descent"),("稳定巡航","Cruise",180d,"flight.steady_cruise"),("Engaging","Engaging",1d,"combat.engaging")}){var button=new Button{Content=name,ToolTip=$"添加连续 {seconds}s 的可编辑分支",Margin=new Thickness(1)};button.Click+=(_,_)=>AddSustainedTemplate(phase,seconds,phrase);templates.Children.Add(button);}DockPanel.SetDock(templates,Dock.Top);libraryPanel.Children.Insert(1,templates);
        Point dragStart=default;library.PreviewMouseLeftButtonDown+=(_,e)=>dragStart=e.GetPosition(library);
        library.MouseMove+=(_,e)=>{if(e.LeftButton==MouseButtonState.Pressed && library.SelectedItem is BehaviorNodeType type && (e.GetPosition(library)-dragStart).Length>6)DragDrop.DoDragDrop(library,new DataObject("HoverHub.BehaviorNode",type.ToString()),DragDropEffects.Copy);};
        library.MouseDoubleClick+=(_,_)=>{if(library.SelectedItem is BehaviorNodeType type)AddNode(type,new Point(viewport.HorizontalOffset/zoom.ScaleX+70,viewport.VerticalOffset/zoom.ScaleY+70));};
        viewport.Content=canvas;canvas.LayoutTransform=zoom;Grid.SetColumn(viewport,1);grid.Children.Add(viewport);
        canvas.Drop+=(_,e)=>{if(e.Data.GetData("HoverHub.BehaviorNode") is string type && Enum.TryParse<BehaviorNodeType>(type,out var value))AddNode(value,e.GetPosition(canvas));};
        viewport.PreviewMouseWheel+=(_,e)=>{if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){double z=Math.Clamp(zoom.ScaleX*(e.Delta>0?1.1:1/1.1),.3,2.5);zoom.ScaleX=zoom.ScaleY=z;e.Handled=true;}};
        Point pan=default;bool panning=false;viewport.PreviewMouseDown+=(_,e)=>{if(e.ChangedButton==MouseButton.Middle){pan=e.GetPosition(viewport);panning=true;viewport.CaptureMouse();e.Handled=true;}};
        viewport.PreviewMouseMove+=(_,e)=>{if(!panning)return;var next=e.GetPosition(viewport);viewport.ScrollToHorizontalOffset(viewport.HorizontalOffset+pan.X-next.X);viewport.ScrollToVerticalOffset(viewport.VerticalOffset+pan.Y-next.Y);pan=next;};
        viewport.PreviewMouseUp+=(_,e)=>{if(panning){panning=false;viewport.ReleaseMouseCapture();e.Handled=true;}};
        var propScroll=new ScrollViewer{Content=properties,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Grid.SetColumn(propScroll,2);grid.Children.Add(propScroll);
        var tabs=new TabControl{Background=Background,Foreground=Foreground};tabs.ItemContainerStyle=new Style(typeof(TabItem)){Setters={new Setter(Control.BackgroundProperty,new SolidColorBrush(Color.FromRgb(53,55,60))),new Setter(Control.ForegroundProperty,Brushes.Gainsboro)}};Grid.SetRow(tabs,1);Grid.SetColumnSpan(tabs,3);grid.Children.Add(tabs);tabs.Items.Add(new TabItem{Header="Blackboard 实时监视",Content=monitor});tabs.Items.Add(new TabItem{Header="执行日志",Content=logView});
        var tabBorder=new FrameworkElementFactory(typeof(Border));tabBorder.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});tabBorder.SetValue(Border.PaddingProperty,new Thickness(9,5,9,5));var tabHeader=new FrameworkElementFactory(typeof(ContentPresenter));tabHeader.SetValue(ContentPresenter.ContentSourceProperty,"Header");tabBorder.AppendChild(tabHeader);var tabTemplate=new ControlTemplate(typeof(TabItem)){VisualTree=tabBorder};tabs.ItemContainerStyle.Setters.Add(new Setter(Control.TemplateProperty,tabTemplate));tabs.ItemContainerStyle.Triggers.Add(new Trigger{Property=TabItem.IsSelectedProperty,Value=true,Setters={new Setter(Control.BackgroundProperty,new SolidColorBrush(Color.FromRgb(75,82,90)))} });
        var simPanel=new DockPanel();var simBar=new WrapPanel();DockPanel.SetDock(simBar,Dock.Top);simPanel.Children.Add(simBar);simBar.Children.Add(simToggle);var simApply=new Button{Content="应用模拟值／切回真实遥测"};simBar.Children.Add(simApply);simPanel.Children.Add(simJson);tabs.Items.Add(new TabItem{Header="离线模拟",Content=simPanel});
        simApply.Click+=(_,_)=>Guard(ApplySimulation);
        debugTimer.Tick+=(_,_)=>RefreshDebug();Loaded+=(_,_)=>{debugTimer.Start();FitView();};Closed+=(_,_)=>debugTimer.Stop();
        PreviewKeyDown+=(_,e)=>{if(e.OriginalSource is TextBox)return;if(e.Key==Key.Delete){Delete();e.Handled=true;}if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.C){Copy();e.Handled=true;}};
        SyncGraphs();Draw();status.Text="拖拽或双击创建节点；点击父节点 ○，再点子节点 ● 连线。中键平移，Ctrl+滚轮缩放。编辑不影响运行版本。";
    }
    private void Guard(Action action){try{action();}catch(Exception e){status.Text=e.Message;}}
    private void Remember(){undo.Push(JsonSerializer.Serialize(document,BehaviorTreeDefinition.Json));if(undo.Count>64){var keep=undo.Take(64).Reverse().ToArray();undo.Clear();foreach(var s in keep)undo.Push(s);}redo.Clear();}
    private void History(Stack<string> from,Stack<string> to){if(from.Count==0)return;to.Push(JsonSerializer.Serialize(document,BehaviorTreeDefinition.Json));document=JsonSerializer.Deserialize<BehaviorTreeDefinition>(from.Pop(),BehaviorTreeDefinition.Json)!;if(graphName!="主树" && !document.Subtrees.ContainsKey(graphName))graphName="主树";selected=null;SyncGraphs();Draw();}
    private void SyncGraphs(){syncingGraphs=true;graphPicker.ItemsSource=new[]{"主树"}.Concat(document.Subtrees.Keys).ToArray();graphPicker.SelectedItem=graphName;syncingGraphs=false;}
    private string[] Validate()=>BehaviorTreeValidator.Validate(document,board,actions);
    private void Save(bool run){var errors=Validate();if(errors.Length>0){status.Text=string.Join("\n",errors.Take(12));return;}string result=apply(document.Copy(),run);status.Text=result.Length>0?result:run?"运行中：已原子替换运行版本":"已保存；运行版本未改变";}
    private void Import(){var dlg=new OpenFileDialog{Filter="行为树 JSON|*.json"};if(dlg.ShowDialog()!=true)return;if(new FileInfo(dlg.FileName).Length>2*1024*1024)throw new InvalidOperationException("JSON 超过 2 MiB");var loaded=JsonSerializer.Deserialize<BehaviorTreeDefinition>(File.ReadAllText(dlg.FileName),BehaviorTreeDefinition.Json)??throw new InvalidDataException("空文档");var errors=BehaviorTreeValidator.Validate(loaded,board,actions);if(errors.Length>0)throw new InvalidDataException(string.Join("\n",errors));Remember();document=loaded;graphName="主树";SyncGraphs();Draw();}
    private void Export(){var errors=Validate();if(errors.Length>0)throw new InvalidDataException(string.Join("\n",errors));var dlg=new SaveFileDialog{Filter="行为树 JSON|*.json",FileName="copilot-v1.json"};if(dlg.ShowDialog()==true)File.WriteAllText(dlg.FileName,JsonSerializer.Serialize(document,BehaviorTreeDefinition.Json));}
    private void ApplySimulation()
    {
        if(simToggle.IsChecked!=true){simulation(false,null);status.Text="已切回真实遥测；请重新运行";return;}
        var raw=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(simJson.Text)??[];
        var values=raw.Select(x=>(x.Key,x.Value.ValueKind switch{JsonValueKind.True=>(object?)true,JsonValueKind.False=>false,JsonValueKind.Number=>x.Value.GetDouble(),JsonValueKind.String=>x.Value.GetString(),_=>null},"模拟",BoardValidity.Valid)).ToArray();
        simulation(true,board.Snapshot(DateTimeOffset.UtcNow,values));status.Text="模拟数据已应用，运行后动作只写日志；不会播放声音或改变真实 HUD。";
    }
    private async Task LoadReplay()
    {
        var dialog=new OpenFileDialog{Filter="飞行记录|*.jsonl"};if(dialog.ShowDialog()!=true)return;
        try{if(new FileInfo(dialog.FileName).Length>9*1024*1024)throw new InvalidDataException("回放文件超过 9 MiB");
            var frames=await Task.Run(()=>File.ReadLines(dialog.FileName).Where(l=>l.Contains("\"kind\":\"snapshot\"",StringComparison.Ordinal)).Take(7200).Select(l=>CopilotFlightRecorder.Replay(l,board)).ToArray());
            replayFrames=frames;replayPosition=0;status.Text=$"已载入 {frames.Length} 个历史快照，可逐帧测试；不会产生真实动作。";
        }catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or ArgumentException or KeyNotFoundException){status.Text="无法载入记录："+ex.Message;}
    }
    private void AddNode(BehaviorNodeType type,Point point)
    {
        Remember();var node=new BehaviorNode{Type=type,Name=type.ToString(),Position=new(){X=Math.Max(0,point.X),Y=Math.Max(0,point.Y)}};
        object parameters=type switch{BehaviorNodeType.Condition or BehaviorNodeType.Compare=>new{variable="telemetry.valid",@operator="IsTrue"},BehaviorNodeType.StateEquals=>new{variable="copilot.assistance",@operator="Equal",value="Normal"},BehaviorNodeType.IsValid or BehaviorNodeType.StateChanged=>new{variable="flight.phase"},BehaviorNodeType.IsAvailable=>new{variable="navigation.available"},BehaviorNodeType.HasEvent=>new{ @event="OnKillConfirmed"},BehaviorNodeType.Action=>new{action="WriteLog",text="Copilot action"},BehaviorNodeType.Delay or BehaviorNodeType.Cooldown or BehaviorNodeType.Duration or BehaviorNodeType.Timeout=>new{seconds=1},BehaviorNodeType.Parallel=>new{policy="All"},BehaviorNodeType.Subtree=>new{tree=document.Subtrees.Keys.FirstOrDefault()??""},_=>new{}};
        node.Parameters=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(JsonSerializer.Serialize(parameters))!;Graph.Nodes.Add(node);selected=node;Draw();
    }
    private void Copy(){if(selected==null)return;Remember();var n=JsonSerializer.Deserialize<BehaviorNode>(JsonSerializer.Serialize(selected,BehaviorTreeDefinition.Json),BehaviorTreeDefinition.Json)!;n.Id=Guid.NewGuid().ToString("N");n.Children=[];n.Position.X+=35;n.Position.Y+=35;Graph.Nodes.Add(n);selected=n;Draw();}
    private void AddSustainedTemplate(string phase,double seconds,string phrase)
    {
        var roots=Graph.Nodes.Where(n=>n.Type==BehaviorNodeType.Root).ToArray();if(roots.Length!=1||roots[0].Children.Count>1){status.Text="模板需要一个有效根节点；请先修复草稿。";return;}Remember();
        BehaviorNode N(BehaviorNodeType type,string name,object? p=null,params BehaviorNode[] children){var node=new BehaviorNode{Type=type,Name=name,Parameters=p==null?[]:JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(JsonSerializer.Serialize(p))!,Children=children.Select(n=>n.Id).ToList(),Position=new(){X=80,Y=80}};Graph.Nodes.Add(node);return node;}
        var condition=phase=="Engaging"?N(BehaviorNodeType.Condition,"大幅机动＋已核对加力指令",new{variable="combat.engaging",@operator="IsTrue"}):N(BehaviorNodeType.StateEquals,phase,new{variable="flight.phase",@operator="Equal",value=phase});
        var branch=N(BehaviorNodeType.Sequence,"持续 "+phase,null,N(BehaviorNodeType.Duration,"连续状态确认",new{seconds},N(BehaviorNodeType.AND,"有效遥测与阶段",null,N(BehaviorNodeType.Condition,"实时有效",new{variable="telemetry.valid",@operator="IsTrue"}),condition)),N(BehaviorNodeType.Cooldown,"再次播报间隔",new{seconds=phase=="Engaging"?60:180},N(BehaviorNodeType.Action,"情境台词",new{action="Speak",phrase})));
        var root=roots[0];var parent=root.Children.Count==1?Graph.Nodes.FirstOrDefault(n=>n.Id==root.Children[0]):null;
        if(parent?.Type==BehaviorNodeType.Parallel&&parent.Text("policy")=="Monitor")parent.Children.Add(branch.Id);
        else{var monitor=N(BehaviorNodeType.Parallel,"持续监控分支",new{policy="Monitor"});if(parent!=null)monitor.Children.Add(parent.Id);monitor.Children.Add(branch.Id);root.Children=[monitor.Id];}
        selected=branch;ArrangeNodes();status.Text="已添加连续状态分支；可修改 Duration 秒数、条件、台词和冷却，验证后运行。";
    }
    private void Delete(){if(selected==null)return;Remember();Graph.Nodes.Remove(selected);foreach(var n in Graph.Nodes)n.Children.Remove(selected.Id);selected=null;Draw();}
    private void Draw()
    {
        canvas.Children.Clear();nodeViews.Clear();nodeStatuses.Clear();DrawEdges();
        foreach(var n in Graph.Nodes.Take(512))
        {
            var border=new Border{Width=205,MinHeight=74,CornerRadius=new CornerRadius(8),Background=new SolidColorBrush(Color.FromRgb(48,51,55)),BorderBrush=selected==n?Brushes.LightBlue:Brushes.Gray,BorderThickness=new Thickness(1),Padding=new Thickness(6)};
            var body=new StackPanel();var ports=new DockPanel();var input=new Button{Content="●",Padding=new Thickness(4,0,4,0)};var output=new Button{Content="○",Padding=new Thickness(4,0,4,0),HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(output,Dock.Right);ports.Children.Add(output);ports.Children.Add(input);
            input.Click+=(_,_)=>{if(linkFrom!=null && linkFrom!=n.Id){var parent=Graph.Nodes.FirstOrDefault(x=>x.Id==linkFrom);if(parent==null){linkFrom=null;return;}Remember();if(!parent.Children.Contains(n.Id))parent.Children.Add(n.Id);linkFrom=null;Draw();}};
            output.Click+=(_,_)=>{linkFrom=n.Id;status.Text="连线起点："+n.Name+"；点击目标节点 ●";};body.Children.Add(ports);
            Point portStart=default;output.PreviewMouseLeftButtonDown+=(_,e)=>portStart=e.GetPosition(output);
            output.PreviewMouseMove+=(_,e)=>{if(e.LeftButton==MouseButtonState.Pressed&&(e.GetPosition(output)-portStart).Length>5)DragDrop.DoDragDrop(output,new DataObject("HoverHub.BehaviorLink",n.Id),DragDropEffects.Link);};
            input.AllowDrop=true;input.DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent("HoverHub.BehaviorLink")?DragDropEffects.Link:DragDropEffects.None;e.Handled=true;};
            input.Drop+=(_,e)=>{if(e.Data.GetData("HoverHub.BehaviorLink") is string parentId&&parentId!=n.Id&&Graph.Nodes.FirstOrDefault(x=>x.Id==parentId) is{} parent){Remember();if(!parent.Children.Contains(n.Id))parent.Children.Add(n.Id);linkFrom=null;Draw();}e.Handled=true;};
            var title=new TextBlock{Text=n.Type+" · "+n.Name,TextWrapping=TextWrapping.Wrap,Cursor=Cursors.SizeAll};body.Children.Add(title);var label=new TextBlock{Text="未执行",FontSize=10,TextWrapping=TextWrapping.Wrap};body.Children.Add(label);nodeStatuses[n.Id]=label;border.Child=body;
            Point origin=default;BehaviorPosition? start=null;
            title.MouseLeftButtonDown+=(_,e)=>{Remember();selected=n;ShowProperties();origin=e.GetPosition(canvas);start=new(){X=n.Position.X,Y=n.Position.Y};title.CaptureMouse();e.Handled=true;};
            title.MouseMove+=(_,e)=>{if(start==null || e.LeftButton!=MouseButtonState.Pressed)return;var p=e.GetPosition(canvas);n.Position.X=Math.Max(0,start.X+p.X-origin.X);n.Position.Y=Math.Max(0,start.Y+p.Y-origin.Y);Canvas.SetLeft(border,n.Position.X);Canvas.SetTop(border,n.Position.Y);DrawEdges();};
            title.MouseLeftButtonUp+=(_,_)=>{start=null;title.ReleaseMouseCapture();};Canvas.SetLeft(border,n.Position.X);Canvas.SetTop(border,n.Position.Y);Panel.SetZIndex(border,1);canvas.Children.Add(border);nodeViews[n.Id]=border;
        }
        ShowProperties();RefreshDebug();
    }
    private void DrawEdges()
    {
        foreach(var p in canvas.Children.OfType<System.Windows.Shapes.Path>().ToArray())canvas.Children.Remove(p);
        foreach(var n in Graph.Nodes)foreach(string id in n.Children)
        {
            var child=Graph.Nodes.FirstOrDefault(x=>x.Id==id);if(child==null)continue;var geometry=new StreamGeometry();using(var g=geometry.Open()){var a=new Point(n.Position.X+195,n.Position.Y+18);var b=new Point(child.Position.X+10,child.Position.Y+18);g.BeginFigure(a,false,false);g.BezierTo(new(a.X+70,a.Y),new(b.X-70,b.Y),b,true,false);}
            canvas.Children.Add(new System.Windows.Shapes.Path{Data=geometry,Stroke=Brushes.SlateGray,StrokeThickness=1.5,IsHitTestVisible=false});
        }
    }
    private void ShowProperties()
    {
        properties.Children.Clear();if(selected==null)return;var n=selected;var draft=n.Parameters.ToDictionary(x=>x.Key,x=>x.Value);
        properties.Children.Add(new TextBlock{Text=n.Type+" · "+n.Id,TextWrapping=TextWrapping.Wrap});var name=new TextBox{Text=n.Name};properties.Children.Add(name);
        if(n.Type is BehaviorNodeType.OnSortieStart or BehaviorNodeType.OnSortieEnd)properties.Children.Add(new TextBlock{Text="接口未提供可靠的本人出击边界：节点格式保留，当前不会自动触发。不会把载具数据短暂消失误报为出击结束。",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold});
        var raw=new TextBox{Text=JsonSerializer.Serialize(n.Parameters,BehaviorTreeDefinition.Json),AcceptsReturn=true,MinHeight=140,TextWrapping=TextWrapping.Wrap};
        if(n.Type is BehaviorNodeType.Duration or BehaviorNodeType.Delay or BehaviorNodeType.Cooldown or BehaviorNodeType.Timeout)
        {properties.Children.Add(new TextBlock{Text="时间（秒）"});var seconds=new TextBox{Text=n.Number("seconds").ToString(System.Globalization.CultureInfo.InvariantCulture)};seconds.TextChanged+=(_,_)=>{if(double.TryParse(seconds.Text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)&&double.IsFinite(value)){draft["seconds"]=JsonSerializer.SerializeToElement(value);raw.Text=JsonSerializer.Serialize(draft,BehaviorTreeDefinition.Json);}};properties.Children.Add(seconds);}
        if(BehaviorNodeKinds.IsComparison(n.Type)||n.Type is BehaviorNodeType.IsValid or BehaviorNodeType.StateChanged or BehaviorNodeType.IsAvailable)
        {
            var variable=new ComboBox{ItemsSource=board.Definitions,DisplayMemberPath="Name",SelectedValuePath="Key",SelectedValue=n.Text("variable")};properties.Children.Add(variable);
            variable.SelectionChanged+=(_,_)=>{if(variable.SelectedValue is string key){draft["variable"]=JsonSerializer.SerializeToElement(key);raw.Text=JsonSerializer.Serialize(draft,BehaviorTreeDefinition.Json);}};
            var op=new ComboBox{ItemsSource=new[]{"Equal","NotEqual","GreaterThan","LessThan","Range","IsTrue","IsFalse","IsValid","IsInvalid"},SelectedItem=n.Text("operator")};properties.Children.Add(op);op.SelectionChanged+=(_,_)=>{draft["operator"]=JsonSerializer.SerializeToElement(op.SelectedItem);raw.Text=JsonSerializer.Serialize(draft,BehaviorTreeDefinition.Json);};
        }
        if(n.Type==BehaviorNodeType.Action)
        {var picker=new ComboBox{ItemsSource=actions.Values,DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=n.Text("action")};properties.Children.Add(picker);picker.SelectionChanged+=(_,_)=>{draft["action"]=JsonSerializer.SerializeToElement(picker.SelectedValue);raw.Text=JsonSerializer.Serialize(draft,BehaviorTreeDefinition.Json);};}
        if(n.Type==BehaviorNodeType.Action)
        {var phrase=new ComboBox{ItemsSource=CopilotVoiceBank.Phrases.Where(x=>x.Available).ToArray(),DisplayMemberPath="Id",SelectedValuePath="Id",SelectedValue=n.Text("phrase"),ToolTip="中英文台词库 ID"};properties.Children.Add(phrase);phrase.SelectionChanged+=(_,_)=>{draft["phrase"]=JsonSerializer.SerializeToElement(phrase.SelectedValue);raw.Text=JsonSerializer.Serialize(draft,BehaviorTreeDefinition.Json);};}
        properties.Children.Add(new TextBlock{Text="参数 JSON：value/max 为条件值；seconds 为秒；text/path/module/mode 为动作参数；priority/cooldown 控制仲裁。",TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,8,0,6)});properties.Children.Add(raw);
        var save=new Button{Content="应用节点参数"};save.Click+=(_,_)=>Guard(()=>{var p=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(raw.Text)??[];Remember();n.Name=name.Text;n.Parameters=p;Draw();});properties.Children.Add(save);
        foreach(string childId in n.Children.ToArray())
        {var row=new WrapPanel();row.Children.Add(new TextBlock{Text=Graph.Nodes.FirstOrDefault(x=>x.Id==childId)?.Name??childId,MaxWidth=130});foreach(string direction in new[]{"↑","↓","断开"}){var b=new Button{Content=direction,Padding=new Thickness(4)};b.Click+=(_,_)=>{Remember();int i=n.Children.IndexOf(childId);if(direction=="断开")n.Children.Remove(childId);else{int j=Math.Clamp(i+(direction=="↑"?-1:1),0,n.Children.Count-1);n.Children.RemoveAt(i);n.Children.Insert(j,childId);}Draw();};row.Children.Add(b);}properties.Children.Add(row);}
        var copy=new Button{Content="复制节点"};copy.Click+=(_,_)=>Copy();properties.Children.Add(copy);var remove=new Button{Content="删除节点"};remove.Click+=(_,_)=>Delete();properties.Children.Add(remove);
    }
    private void AutoLayout()
    {Remember();ArrangeNodes();}
    private void ArrangeNodes()
    {
        var seen=new HashSet<string>();int row=0;void Visit(BehaviorNode n,int depth){if(!seen.Add(n.Id))return;n.Position=new(){X=depth*250+30,Y=row++*115+30};foreach(string id in n.Children){var child=Graph.Nodes.FirstOrDefault(x=>x.Id==id);if(child!=null)Visit(child,depth+1);}}
        foreach(var n in Graph.Nodes.OrderByDescending(x=>x.Type==BehaviorNodeType.Root))Visit(n,0);Draw();
    }
    private void FitView()
    {double width=Graph.Nodes.Select(x=>x.Position.X+230).DefaultIfEmpty(500).Max(),height=Graph.Nodes.Select(x=>x.Position.Y+100).DefaultIfEmpty(400).Max();double scale=Math.Clamp(Math.Min(Math.Max(200,viewport.ActualWidth)/width,Math.Max(150,viewport.ActualHeight)/height),.15,1);zoom.ScaleX=zoom.ScaleY=scale;viewport.ScrollToHorizontalOffset(0);viewport.ScrollToVerticalOffset(0);}
    private void RefreshDebug()
    {
        if(!IsVisible)return;var states=traces();foreach(var (id,view) in nodeViews)
        {var trace=states.Values.LastOrDefault(x=>x.Id==id || x.Id.EndsWith("/"+id,StringComparison.Ordinal));view.BorderBrush=trace?.Active==true?trace.Status switch{BehaviorStatus.Success=>Brushes.LightGreen,BehaviorStatus.Failure=>Brushes.Salmon,BehaviorStatus.Running=>Brushes.Gold,_=>Brushes.Gray}:Brushes.Gray;nodeStatuses[id].Text=trace==null?"未执行":(trace.Active?"":"上次 ")+trace.Status+" · "+trace.Time.ToString("HH:mm:ss");view.ToolTip=trace?.Reason??"未执行";}
        var current=snapshot();monitor.ItemsSource=board.Definitions.Select(d=>{var v=current?.Get(d.Key);return new{变量=d.Key,名称=d.Name,类型=d.Type.ToString(),值=v?.Value?.ToString()??"Unknown",单位=d.Unit,有效性=v?.Validity.ToString()??"Unknown",来源=v?.Source??"",来源类型=v?.Provenance.ToString()??"",推断=v?.Inferred??false,置信度=v?.Confidence?.ToString("0.00")??"未知",时间=v?.Updated.ToString("HH:mm:ss.fff")??"",描述=d.Description};}).ToArray();string text=string.Join("\n",logs());if(logView.Text!=text){logView.Text=text;logView.ScrollToEnd();}
    }
}
