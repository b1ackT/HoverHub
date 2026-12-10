using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;
public partial class MainWindow
{
    private readonly AircraftAlertMonitor aircraftAlertMonitor=new();
    private readonly AircraftEngagementMonitor engagementMonitor=new();
    private IReadOnlyDictionary<string,AircraftAlertProfile> aircraftAlertProfiles=new Dictionary<string,AircraftAlertProfile>();
    private AircraftAlertState[] aircraftAlertStates=[];
    private AircraftPerformanceData[] aircraftPerformanceData=[];
    private AircraftAlertProfile ResolveAircraftProfile(string? type) => AircraftPerformanceCatalog.Resolve(type,Volatile.Read(ref aircraftAlertProfiles),Volatile.Read(ref aircraftPerformanceData));
    private int ImportAircraftData(string json)
    {
        var data=AircraftPerformanceCatalog.Parse(json);
        var previous=preferences.CopilotAircraftData;preferences.CopilotAircraftData=data;
        if(!preferences.TrySave()){preferences.CopilotAircraftData=previous;throw new IOException("无法保存机型库，请检查设置目录是否可写");}
        Volatile.Write(ref aircraftPerformanceData,data);return data.Length;
    }
    private static readonly Dictionary<string,(string Zh,string En)> AlertNames=new()
    { ["low_altitude"]=("海拔低于提醒线","Low altitude"),["sink_rate"]=("下降率过大","Sink rate"),["gear_speed"]=("起落架速度超限","Gear overspeed"),["flap_speed"]=("襟翼速度超限","Flap overspeed"),["overspeed"]=("速度超过提醒线","Speed above configured limit"),["low_speed"]=("低空速风险","Low airspeed risk"),["high_aoa"]=("大迎角风险","High angle of attack"),["stall_risk"]=("失速风险（估计）","Estimated stall risk"),["high_g"]=("过载超过提醒线","G above configured limit"),["oil_temp"]=("oil temp 超过提醒线","Oil temperature above configured limit"),["water_temp"]=("water temp 超过提醒线","Water temperature above configured limit"),["speed_drop"]=("空速快速下降","Airspeed dropping rapidly"),["missile"]=("导弹来袭确认","Confirmed missile warning"),["touchdown_quality"]=("接地质量评价","Touchdown quality") };
    private void InitializeAircraftAlerts(StackPanel parent)
    {
        preferences.CopilotAircraftProfiles??=[];
        aircraftAlertProfiles=preferences.CopilotAircraftProfiles.Where(p=>p.Key.Length is>0 and<200&&p.Value!=null&&AircraftAlertProfile.Validate(p.Value).Length==0).ToDictionary(p=>p.Key,p=>p.Value);
        if(preferences.CopilotAircraftData is {Length:>0})
            try {aircraftPerformanceData=AircraftPerformanceCatalog.Parse(AircraftPerformanceCatalog.Export(preferences.CopilotAircraftData));}
            catch(Exception ex)when(ex is JsonException or InvalidDataException){FileLog.Write("aircraft-data",ex.Message);}
        var panel=new StackPanel();
        var enabled=new CheckBox{Content="自动飞行提醒（超阈值、快速掉速、Mach 1 起每 0.1 播报）",IsChecked=preferences.CopilotAircraftAlerts};enabled.Click+=(_,_)=>{preferences.CopilotAircraftAlerts=enabled.IsChecked==true;preferences.Save();};panel.Children.Add(enabled);
        var context=new CheckBox{Content="飞行阶段情境播报（爬升／巡航／下降，异常时暂停）",IsChecked=preferences.CopilotContextVoice};context.Click+=(_,_)=>{preferences.CopilotContextVoice=context.IsChecked==true;preferences.Save();};panel.Children.Add(context);
        panel.Children.Add(new TextBlock{Text="内置六种机型 Wiki 性能参考。未保存自定义设置时，按机型匹配并提前 50 km/h IAS／0.05 Mach 提醒；最大速度与对应高度只作性能参考。手动保存（包括留空关闭）的设置优先。默认 +6／−3 G 为通用提醒线，不是机型极限。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,6)});
        string editingType="";var vehicle=new TextBlock{Text="请连接飞机后读取当前机型",TextWrapping=TextWrapping.Wrap};panel.Children.Add(vehicle);
        var fields=new Dictionary<string,TextBox>();
        foreach(var (key,title) in new[]{("maxIas","最大 IAS（km/h）"),("maxMach","最大 Mach"),("minIas","最低 IAS（km/h）"),("maxAoa","迎角幅度（°）"),("maxOil","oil temp 上限（°C）"),("maxWater","water temp 上限（°C）"),("highG","正 G 提醒"),("negativeG","负 G 提醒"),("engageG","Engaging 绝对 G 门槛"),("engageTurn","Engaging 转向幅度（°）"),("engageWindow","机动观察窗口（秒）"),("afterburner","加力参考油门阈值（不再限制 Engaging，%）"),("maneuverRate","大幅机动合角速度（°/s）"),("minAltitude","最低海拔提醒（m，非离地高度）"),("sinkRate","下降率提醒（m/s）"),("gearSpeed","起落架速度提醒（km/h）"),("flapSpeed","襟翼速度提醒（km/h）"),("dropRate","掉速速率（km/h/s）"),("dropLoss","累计掉速（km/h）"),("dropWindow","掉速观察窗口（秒）")})
        {var row=new DockPanel{Margin=new Thickness(0,2,0,2)};var box=new TextBox{Width=90,ToolTip="留空表示未设置；需要核对当前机型"};DockPanel.SetDock(box,Dock.Right);row.Children.Add(box);row.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center});fields[key]=box;panel.Children.Add(row);}
        var drop=new CheckBox{Content="快速掉速提醒（默认 4 秒、≥20 km/h/s、累计 ≥80 km/h；进近／减速板时抑制）",IsChecked=true};panel.Children.Add(drop);
        var burner=new CheckBox{Content="已核对本机型：超过所设油门阈值可估计为加力指令（非 WEP）",ToolTip="仅展示加力参考状态；Engaging 现在使用大 G＋超过 60° 的快速机体转向，不再依赖油门。"};panel.Children.Add(burner);
        var feedback=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,6)};
        var reference=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};panel.Children.Add(reference);
        void ShowReference(string type)
        {
            var data=AircraftPerformanceCatalog.Find(type,Volatile.Read(ref aircraftPerformanceData));
            reference.Text=data==null?"没有匹配的性能参考；可以导入包含该机型 8111 ID 的 JSON。":$"{data.Name} · RB 完全体参考\n最大速度：{data.MaxSpeedKmh?.ToString("0")??"未知"} km/h @ {data.AtAltitudeM?.ToString("0")??"未知"} m\nIAS 限制：{data.IasLimitKmh?.ToString("0")??"未知"} km/h；Mach 限制：{data.MachLimit?.ToString("0.##")??"未知"}\n来源：{data.Source}\n提醒提前量：{data.IasWarningMarginKmh:0} km/h／{data.MachWarningMargin:0.##} Mach（可在下方改写提醒线）。";
        }
        var libraryStatus=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=$"内置 6 架；导入 {aircraftPerformanceData.Length} 架。导入成功后替换上次导入的库，内置数据及手动提醒设置保留。"};panel.Children.Add(libraryStatus);
        var dataButtons=new WrapPanel();
        var import=new Button{Content="导入机型数据 JSON"};import.Click+=(_,_)=>
        {
            var dialog=new Microsoft.Win32.OpenFileDialog{Filter="机型数据 JSON|*.json"};if(dialog.ShowDialog()!=true)return;
            try
            {
                if(new FileInfo(dialog.FileName).Length>AircraftPerformanceCatalog.MaxFileBytes)throw new InvalidDataException("文件超过 1 MiB");
                int count=ImportAircraftData(File.ReadAllText(dialog.FileName));
                libraryStatus.Text=$"已导入 {count} 架，自动匹配已生效；手动提醒设置优先。";
                if(editingType.Length>0)ShowReference(editingType);
                editingType="";vehicle.Text="机型库已更新，请重新读取当前机型后编辑。";
                feedback.Text="导入完成。若正在编辑提醒线，请重新读取当前机型，再修改保存。";
            }
            catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException){feedback.Text="导入失败，原数据保留："+ex.Message;}
        };dataButtons.Children.Add(import);
        var export=new Button{Content="导出机型数据／示例"};export.Click+=(_,_)=>
        {
            var dialog=new Microsoft.Win32.SaveFileDialog{Filter="机型数据 JSON|*.json",FileName="hoverhub-aircraft.json"};if(dialog.ShowDialog()!=true)return;
            try {var data=Volatile.Read(ref aircraftPerformanceData);File.WriteAllText(dialog.FileName,AircraftPerformanceCatalog.Export(data.Length>0?data:AircraftPerformanceCatalog.BuiltIn));feedback.Text="已导出；可按示例编辑后导入。速度单位 km/h，高度单位 m，缺失数据写 null。";}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){feedback.Text="导出失败："+ex.Message;}
        };dataButtons.Children.Add(export);panel.Children.Add(dataButtons);
        var load=new Button{Content="读取当前机型提醒设置"};load.Click+=(_,_)=>
        {
            var board=Volatile.Read(ref behaviorSnapshot);string? type=board?.Bool("telemetry.valid")==true?board.Text("aircraft.type"):null;
            if(string.IsNullOrEmpty(type)){feedback.Text="当前没有有效飞机遥测，不会把设置写给未知机型。";return;}editingType=type;vehicle.Text="正在编辑："+type;
            var profile=ResolveAircraftProfile(type);ShowReference(type);
            void Set(string key,double? value)=>fields[key].Text=value?.ToString(CultureInfo.InvariantCulture)??"";
            Set("maxIas",profile.MaxIas);Set("maxMach",profile.MaxMach);Set("minIas",profile.MinIas);Set("maxAoa",profile.MaxAoa);Set("maxOil",profile.MaxOilC);Set("maxWater",profile.MaxWaterC);Set("highG",profile.HighG);Set("negativeG",profile.NegativeG);Set("engageG",profile.EngagementMinAbsG);Set("engageTurn",profile.EngagementTurnDegrees);Set("engageWindow",profile.EngagementWindow);Set("afterburner",profile.AfterburnerThrottle);Set("maneuverRate",profile.ManeuverRate);Set("minAltitude",profile.MinAltitudeMsl);Set("sinkRate",profile.MaxSinkRate);Set("gearSpeed",profile.MaxGearIas);Set("flapSpeed",profile.MaxFlapIas);Set("dropRate",profile.SpeedDropRate);Set("dropLoss",profile.SpeedDropLoss);Set("dropWindow",profile.SpeedDropWindow);drop.IsChecked=profile.SpeedDrop;burner.IsChecked=profile.AfterburnerThrottleVerified;feedback.Text="修改后保存；不会自动套用其他飞机的阈值。";
        };panel.Children.Add(load);
        var save=new Button{Content="保存这架飞机的提醒线"};save.Click+=(_,_)=>
        {
            if(editingType.Length==0){feedback.Text="请先读取当前机型。";return;}
            try
            {
                double? Read(string key)=>string.IsNullOrWhiteSpace(fields[key].Text)?null:double.Parse(fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture);
                var profile=new AircraftAlertProfile{MaxIas=Read("maxIas"),MaxMach=Read("maxMach"),MinIas=Read("minIas"),MaxAoa=Read("maxAoa"),MaxOilC=Read("maxOil"),MaxWaterC=Read("maxWater"),HighG=Read("highG"),NegativeG=Read("negativeG"),SpeedDrop=drop.IsChecked==true,MinAltitudeMsl=Read("minAltitude"),MaxSinkRate=Read("sinkRate"),MaxGearIas=Read("gearSpeed"),MaxFlapIas=Read("flapSpeed"),SpeedDropRate=Read("dropRate")??20,SpeedDropLoss=Read("dropLoss")??80,SpeedDropWindow=Read("dropWindow")??4,EngagementMinAbsG=Read("engageG")??4,EngagementTurnDegrees=Read("engageTurn")??60,EngagementWindow=Read("engageWindow")??8,AfterburnerThrottle=Read("afterburner")??101,ManeuverGDelta=ResolveAircraftProfile(editingType).ManeuverGDelta,ManeuverRate=Read("maneuverRate")??15,AfterburnerThrottleVerified=burner.IsChecked==true};
                var errors=AircraftAlertProfile.Validate(profile);if(errors.Length>0){feedback.Text=string.Join("；",errors);return;}
                var next=new Dictionary<string,AircraftAlertProfile>(Volatile.Read(ref aircraftAlertProfiles)){[editingType]=profile};Volatile.Write(ref aircraftAlertProfiles,next);preferences.CopilotAircraftProfiles=next;preferences.Save();feedback.Text="已保存："+editingType;
            }catch(Exception ex)when(ex is FormatException or OverflowException){feedback.Text="请输入有限数字，或留空关闭该项。";}
        };panel.Children.Add(save);
        var reset=new Button{Content="此机型改用机型库提醒线"};reset.Click+=(_,_)=>
        {
            if(editingType.Length==0){feedback.Text="请先读取当前机型。";return;}
            var previous=preferences.CopilotAircraftProfiles;
            var next=new Dictionary<string,AircraftAlertProfile>(Volatile.Read(ref aircraftAlertProfiles));next.Remove(editingType);
            preferences.CopilotAircraftProfiles=next;
            if(!preferences.TrySave()){preferences.CopilotAircraftProfiles=previous;feedback.Text="保存失败，原设置保留。";return;}
            Volatile.Write(ref aircraftAlertProfiles,next);load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };panel.Children.Add(reset);
        var states=new TextBlock{TextWrapping=TextWrapping.Wrap};var check=new Button{Content="查看当前提醒／不可用原因"};check.Click+=(_,_)=>states.Text=string.Join("\n",Volatile.Read(ref aircraftAlertStates).Select(s=>AlertNames[s.Id].Zh+"："+(s.Active==true?"已触发":s.Active==false?"未触发":"不可用")+" · "+s.Reason));panel.Children.Add(check);panel.Children.Add(states);panel.Children.Add(feedback);
        panel.Children.Add(new TextBlock{Text="导弹来袭：目前没有已验证的分类来源；RWR 方位候选不作导弹警告。接地质量：目前没有可靠的接地瞬间／载荷数据，暂不播报好坏。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,6)});
        parent.Children.Add(new Expander{Header="自动飞行提醒 · 逐机型阈值",Content=panel,Margin=new Thickness(0,6,0,6)});
        var behaviorControls=new WrapPanel();var run=new Button{Content="运行当前行为树"};run.Click+=(_,_)=>{var errors=BehaviorTreeValidator.Validate(behaviorDefinition,behaviorBoard,behaviorActions.Definitions);if(errors.Length==0&&behaviorRuntime!.Replace(behaviorDefinition,out errors)){Volatile.Write(ref behaviorEnabled,true);feedback.Text="行为树已运行："+behaviorDefinition.Name;}else feedback.Text=string.Join("\n",errors);};behaviorControls.Children.Add(run);
        var pause=new Button{Content="暂停行为树"};pause.Click+=(_,_)=>{Volatile.Write(ref behaviorEnabled,false);behaviorRuntime!.Pause();feedback.Text="行为树已暂停，核心异常监控继续。";};behaviorControls.Children.Add(pause);parent.Children.Add(behaviorControls);
        router.Register("copilot.alerts.status","当前机型提醒与不可用原因",(r,ct)=>OnUi(r,()=>{string type=Volatile.Read(ref behaviorSnapshot)?.Text("aircraft.type")??"";return CommandResult.Ok(r,"飞行提醒",new{enabled=preferences.CopilotAircraftAlerts,context=preferences.CopilotContextVoice,aircraft=type,profile=ResolveAircraftProfile(type),reference=AircraftPerformanceCatalog.Find(type,Volatile.Read(ref aircraftPerformanceData)),custom=Volatile.Read(ref aircraftAlertProfiles).ContainsKey(type),imported=Volatile.Read(ref aircraftPerformanceData).Length,states=Volatile.Read(ref aircraftAlertStates)});},ct));
    }
    private BoardSnapshot ObserveAircraftAlerts(BoardSnapshot snapshot,double monotonic)
    {
        var profile=ResolveAircraftProfile(snapshot.Text("aircraft.type"));
        var input=snapshot;
        if(!preferences.CopilotAircraftAlerts){var cells=snapshot.Values.ToDictionary(p=>p.Key,p=>p.Value);cells["telemetry.valid"]=cells["telemetry.valid"] with{Value=false};input=snapshot with{Values=cells};}
        var result=aircraftAlertMonitor.Update(input,profile,monotonic);
        var engagement=engagementMonitor.Update(snapshot,profile,monotonic);
        if(!CombatCallsAllowed){engagementMonitor.Reset();engagement=new(false,engagement.BoostRequested,engagement.AfterburnerRequested,false,0,"当前任务状态禁止 Engaging："+PolicyPhase);}
        if(engagement.Engaging!=true)copilotQueue.CancelPendingChannel("phrase:combat.engaging");
        foreach(var state in result.States){if(state.Active!=true){if(state.Id=="high_g")copilotQueue.CancelPendingChannel("aircraft:"+state.Id);else copilotQueue.CancelChannel("aircraft:"+state.Id);}if(state.Active!=false)copilotQueue.CancelChannel("aircraft-recovery:"+state.Id);}
        if(result.States.Any(s=>s.Id=="stall_risk"&&s.Active==true)){copilotQueue.CancelChannel("aircraft:low_speed");copilotQueue.CancelChannel("aircraft:high_aoa");}
        if(!preferences.CopilotAircraftAlerts)result=result with{States=result.States.Select(s=>s with{Active=null,Reason="自动飞行提醒已关闭"}).ToArray()};Volatile.Write(ref aircraftAlertStates,result.States);
        bool english=preferences.CopilotVoiceLocale=="en-US";var values=snapshot.Values.ToDictionary(p=>p.Key,p=>p.Value);
        void S(string key,object? value){values[key]=new(behaviorBoard.Definitions.Single(d=>d.Key==key),value,"状态机推断／用户机型核对",snapshot.Time,value==null?BoardValidity.Unknown:BoardValidity.Valid){Provenance=BoardSource.Estimated,Inferred=true};}
        Volatile.Write(ref latestEngagement,engagement);
        S("combat.turn_degrees",engagement.TurnDegrees);S("combat.maneuver_direction",engagement.Direction);
        S("flight.maneuvering",engagement.Maneuvering);S("aircraft.boost_requested",engagement.BoostRequested);S("aircraft.afterburner_requested",engagement.AfterburnerRequested);S("combat.engaging",engagement.Engaging);S("combat.engaging_seconds",engagement.Seconds);S("combat.engaging_reason",engagement.Reason);
        if(engagement.JustEntered&&preferences.CopilotEnabled&&preferences.CopilotAircraftAlerts)
        {
            voiceEvents.Publish("OnMissionChanged",snapshot.Time,"Engaging");
            if(voiceBank.Create("combat.engaging",preferences.CopilotVoiceLocale,snapshot.Time) is{} cue)copilotQueue.Submit(cue);
        }
        foreach(var state in result.States){string key="warnings."+state.Id;values[key]=new(behaviorBoard.Definitions.Single(d=>d.Key==key),state.Active,"阈值推断／用户机型设置",snapshot.Time,state.Active==null?BoardValidity.Unknown:BoardValidity.Valid){Provenance=BoardSource.Estimated,Inferred=true};}
        var active=result.States.Where(s=>s.Active==true).Select(s=>english?AlertNames[s.Id].En:AlertNames[s.Id].Zh).ToArray();
        string summary=!preferences.CopilotAircraftAlerts?(english?"Automatic aircraft alerts are disabled.":"自动飞行提醒已关闭。"):active.Length>0?string.Join("; ",active):english?"No configured aircraft threshold alert is active; unavailable items are not confirmed safe.":"当前未触发已配置的飞行提醒；不可用项目不代表正常。";
        values["warnings.summary"]=new(behaviorBoard.Definitions.Single(d=>d.Key=="warnings.summary"),snapshot.Bool("telemetry.valid")?summary:null,"提醒监控",snapshot.Time,snapshot.Bool("telemetry.valid")?BoardValidity.Valid:BoardValidity.Unknown){Provenance=BoardSource.State};
        foreach(var e in result.Events)
        {
            if(e.Id=="high_g"&&!e.Active)continue; // The user wants Over G only, never recovery chatter.
            if(e.Id!="mach_callout")voiceEvents.Publish(e.Active?"OnWarningRaised":"OnWarningCleared",snapshot.Time,e.Id);
            if(!preferences.CopilotEnabled)continue;
            var cue=voiceBank.Create(e.Phrase,preferences.CopilotVoiceLocale,snapshot.Time);if(cue!=null){copilotQueue.Submit(cue with{RequiresTelemetry=true,DedupKey=e.Id=="mach_callout"?e.Phrase:e.Id+":"+e.Active,Channel=(e.Active?"aircraft:":"aircraft-recovery:")+e.Id});}
            if(e.Active)
            {
                string detail=e.Id=="mach_callout"?"":e.Id=="high_g"&&snapshot.Get("flight.load")?.Value is double g?$"{g:0.0} G":e.Detail;
                string title=cue?.Text??e.Phrase;
                Dispatcher.BeginInvoke(()=>{if(!closing&&preferences.CopilotAircraftAlerts&&(e.Id=="mach_callout"||Volatile.Read(ref aircraftAlertStates).Any(s=>s.Id==e.Id&&s.Active==true)))PublishFeedback("aircraft:"+e.Id,title,detail);});
            }
        }
        return snapshot with{Values=new ReadOnlyDictionary<string,BoardValue>(values)};
    }
}
