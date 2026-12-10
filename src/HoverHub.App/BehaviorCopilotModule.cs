using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private readonly BlackboardRegistry behaviorBoard=BlackboardRegistry.Flight();
    private readonly CopilotActionDispatcher behaviorActions=new();
    private readonly FlightStateMachine behaviorStates=new();
    private readonly List<ICopilotExtension> behaviorExtensions=[];
    private BehaviorTreeRuntime? behaviorRuntime;
    private BehaviorTreeDefinition behaviorDefinition=CopilotPresets.Create("Flight Assistant");
    private sealed record BehaviorInput(WarThunderSnapshot? Telemetry,LandingGuidance? Guidance,bool Connected);
    private BehaviorInput behaviorInput=new(null,null,false);
    private BoardSnapshot? behaviorSnapshot,behaviorSimulation;
    private CopilotSensedState? behaviorSensed;
    private string behaviorMode="normal";
    private bool behaviorEnabled,behaviorSimulated;

    private readonly object behaviorSimulationGate=new(),behaviorLogGate=new();
    private BehaviorEditorWindow? behaviorEditor;
    private readonly Queue<string> behaviorLog=[];
    private string BehaviorTreePath=>Path.Combine(FileLog.DirectoryPath,"copilot-behavior-v1.json");
    private void BehaviorLog(string text){lock(behaviorLogGate){behaviorLog.Enqueue(DateTimeOffset.Now.ToString("HH:mm:ss ")+text);while(behaviorLog.Count>200)behaviorLog.Dequeue();}if(preferences.CopilotRecordFlight)flightRecorder?.Mark("behavior",text,DateTimeOffset.UtcNow);}
    private string[] BehaviorLogs(){lock(behaviorLogGate)return behaviorLog.ToArray();}
    private void InitializeBehaviorCopilot()
    {
        bool LiveNow(){var input=Volatile.Read(ref behaviorInput);return input.Connected && input.Telemetry is{} s && (DateTimeOffset.UtcNow-s.Time).TotalMilliseconds is>=-1000 and<1500 && WarThunderFlight.Read(s) is{Ias:>=0,Tas:>=0,Altitude:not null,Climb:not null};}
        async Task<CopilotActionResult> Ui(Action action,CancellationToken ct,bool realtime=false){await Dispatcher.InvokeAsync(()=>{ct.ThrowIfCancellationRequested();if(realtime && !LiveNow())throw new InvalidOperationException("执行前遥测已失效");action();});return new(true);}
        void Register(string id,string name,string resource,CopilotActionLifetime kind,bool realtime,Func<CopilotActionRequest,CancellationToken,Task<CopilotActionResult>> handler)
            =>behaviorActions.Register(new(id,name,resource,kind,realtime),async(r,ct)=>
            {ct.ThrowIfCancellationRequested();if(r.Board.Simulated){BehaviorLog("模拟动作 "+id+" "+r.Node.Name);return new(true,"模拟执行，无外部副作用");}var result=await handler(r,ct);BehaviorLog(id+": "+result.Success+" "+result.Reason);return result;});
        Register("ShowNotification","显示提示","notice",CopilotActionLifetime.Instant,false,(r,ct)=>Ui(()=>PublishInformation("copilot-behavior","bt:"+r.Node.Id,r.Node.Name,r.Node.Text("text","副驾驶提示"),new("important",5)),ct));
        Register("ShowFeedback","即时提示 · 不进入通知历史","feedback",CopilotActionLifetime.Instant,false,(r,ct)=>Ui(()=>PublishFeedback("bt:"+r.Node.Id,r.Node.Name,r.Node.Text("text")),ct));
        Register("WriteLog","记录日志","",CopilotActionLifetime.Instant,false,(r,ct)=>{BehaviorLog(r.Node.Text("text",r.Node.Name));return Task.FromResult(new CopilotActionResult(true));});
        Register("SetCopilotMode","切换副驾驶模式","mode",CopilotActionLifetime.Instant,false,(r,ct)=>Ui(()=>{string mode=r.Node.Text("mode","normal");if(mode is not("normal" or "rtb" or "landing"))throw new ArgumentException("未知辅助模式");if(Volatile.Read(ref combatManualState)!=null)throw new InvalidOperationException("手动任务状态优先，请先恢复自动");SetNavigationAssistance(mode=="landing"?AssistanceState.Landing:mode=="rtb"?AssistanceState.RTB:AssistanceState.Normal,"行为树请求 "+mode);},ct));
        Register("ShowHUDModule","显示 HUD 模块","hud",CopilotActionLifetime.Service,true,(r,ct)=>Ui(()=>{string module=r.Node.Text("module","warthunder");if(module is not("warthunder" or "media" or "activity"))throw new ArgumentException("module 为 warthunder/media/activity");SetModule(module);ShowWithoutActivation();},ct,true));
        Register("HideHUDModule","隐藏指定 HUD 模块","hud",CopilotActionLifetime.Instant,false,(r,ct)=>Ui(()=>{string module=r.Node.Text("module","warthunder");if(module is not("warthunder" or "media" or "activity"))throw new ArgumentException("未知 HUD 模块");if(preferences.Module==module){SetModule(module=="media"?"activity":"media");SetView("capsule");}},ct));
        Register("ShowAirportGuidance","显示锁定机场引导","navigation",CopilotActionLifetime.Service,true,async(r,ct)=>await Dispatcher.InvokeAsync(()=>{ct.ThrowIfCancellationRequested();if(!LiveNow())return new CopilotActionResult(false,"实时遥测不可用");if(voiceInteraction.Current.Assistance is AssistanceState.RTB or AssistanceState.Landing&&Volatile.Read(ref returnFrame).Stage!=ReturnStage.APPROACHING)return new CopilotActionResult(false,"RTB 阶段只显示地图路线，尚未进入 APPROACHING");if(landingPath==null && lockedAirport==null)return new CopilotActionResult(false,"请先手选目标机场／跑道");SetModule("warthunder");runwayShow.IsChecked=true;UpdateRunwayApproach(warThunderSnapshot);return new CopilotActionResult(true);}));
        Register("Speak","统一语音队列","",CopilotActionLifetime.Cancellable,false,async(r,ct)=>
        {
            if(!preferences.CopilotEnabled || preferences.InformationQuiet || preferences.CopilotMuted || copilotSpeech is SilentCopilotSpeech)return new(false,"语音关闭／不可用");
            if(CombatVoiceSelector.RatingPhrase(r.Node.Text("phrase"))&&!CombatAudio.VoiceEnabled)return new(false,"击杀语音已关闭");
            if(CombatVoiceSelector.RatingPhrase(r.Node.Text("phrase"))&&DateTimeOffset.UtcNow-lastCombatAudioDispatch<TimeSpan.FromSeconds(5))return new(true,"该击杀已由统一等级语音通道处理，避免重复");
            var cue=voiceBank.Create(r.Node.Text("phrase"),preferences.CopilotVoiceLocale,DateTimeOffset.UtcNow);
            if(cue==null && r.Node.Text("phrase").Length>0)return new(false,"台词不存在");
            if(MissionBehaviorPolicy.IsCombatCall(r.Node.Text("phrase"))&&!CombatCallsAllowed)return new(false,"当前任务状态禁止交战提示");
            var phraseDefinition=CopilotVoiceBank.Phrases.FirstOrDefault(p=>p.Id==r.Node.Text("phrase"));
            if(phraseDefinition?.Id is "fuel.low" or "fuel.critical")
            {
                if(!r.Board.Bool("telemetry.valid")||!r.Board.Bool("session.active"))return new(false,"未确认正在驾驶，不播报燃油告警");
                string limitKey=phraseDefinition.Id=="fuel.low"?"copilot.fuel_low_percent":"copilot.fuel_critical_percent";
                if(r.Board.Get("aircraft.fuel_percent") is not{Validity:BoardValidity.Valid,Value:double remaining}||r.Board.Get(limitKey) is not{Validity:BoardValidity.Valid,Value:double limit}||remaining>=limit)return new(false,"未达到当前燃油提醒阈值；旧行为树不能绕过全局设置");
            }
            if(phraseDefinition!=null&&phraseDefinition.RequiredFacts.Any(key=>r.Board.Get(key) is not{Validity:BoardValidity.Valid,Value:not null} cell||cell.Value is false))return new(false,"台词所需事实尚未确认");
            cue??=new(Guid.NewGuid().ToString("N"),"behavior:"+r.Node.Id,r.Node.Text("text",r.Node.Name),r.Priority,DateTimeOffset.UtcNow.AddSeconds(12)){RequiresTelemetry=true,MaySpeakInGame=true};
            if(r.Node.Parameters.ContainsKey("priority"))cue=cue with{Priority=cue.Critical?Math.Max(90,r.Priority):r.Priority};
            if(cue.RequiresTelemetry&&!r.Board.Bool("telemetry.valid"))return new(false,"实时遥测不可用");
            return new(await copilotQueue.SubmitTracked(cue,ct),"统一队列处理完成／取消／过期");
        });
        Register("PlaySound","播放本地音效","sound",CopilotActionLifetime.Cancellable,true,async(r,ct)=>
        {
            string path=r.Node.Text("path");if(!Path.IsPathFullyQualified(path) || !File.Exists(path))return new(false,"音效文件不可用");if(preferences.InformationQuiet)return new(false,"安静模式");
            var done=new TaskCompletionSource<CopilotActionResult>(TaskCreationOptions.RunContinuationsAsynchronously);MediaPlayer? player=null;
            await Dispatcher.InvokeAsync(()=>{ct.ThrowIfCancellationRequested();if(!LiveNow())throw new InvalidOperationException("实时遥测已失效");player=new();player.MediaEnded+=(_,_)=>done.TrySetResult(new(true));player.MediaFailed+=(_,e)=>done.TrySetResult(new(false,e.ErrorException.Message));player.Volume=preferences.CopilotVolume/100d;player.Open(new Uri(path));player.Play();});
            try{return await done.Task.WaitAsync(TimeSpan.FromMinutes(2),ct);}finally{await Dispatcher.InvokeAsync(()=>{player?.Stop();player?.Close();});}
        });
        Register("RandomPhrase","台词库变体","",CopilotActionLifetime.Cancellable,false,(r,ct)=>
        {var node=new BehaviorNode{Id=r.Node.Id,Type=BehaviorNodeType.Action,Name=r.Node.Name,Parameters=new(r.Node.Parameters)};node.Parameters["action"]=JsonSerializer.SerializeToElement("Speak");return behaviorActions.Dispatch(node,r.Board,Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency,ct);});
        Register("HideAirportGuidance","关闭机场引导","navigation",CopilotActionLifetime.Instant,false,(r,ct)=>Ui(()=>runwayShow.IsChecked=false,ct));
        foreach(string id in new[]{"ShowHUD","UpdateHUD"})Register(id,id,"hud",CopilotActionLifetime.Service,true,(r,ct)=>Ui(()=>{string module=r.Node.Text("module","warthunder");if(module is not("warthunder" or "media" or "activity"))throw new ArgumentException("未知模块");SetModule(module);ShowWithoutActivation();},ct,true));
        Register("HideHUD","收起 HUD","hud",CopilotActionLifetime.Instant,false,(r,ct)=>Ui(()=>SetView("capsule"),ct));
        Register("SaveSample","保存当前合格遥测标记","recorder",CopilotActionLifetime.Instant,true,(r,ct)=>
        {if(!preferences.CopilotRecordFlight || flightRecorder==null)return Task.FromResult(new CopilotActionResult(false,"本地记录未开启"));flightRecorder.Mark("sample","行为树标记",DateTimeOffset.UtcNow);return Task.FromResult(new CopilotActionResult(true));});
        Register("RequestReport","本地飞行报告","",CopilotActionLifetime.Cancellable,false,async(r,ct)=>
        {if(!preferences.CopilotEnabled)return new(false,"僚机未开启");var cue=new CopilotCue(Guid.NewGuid().ToString("N"),"report",LocalCopilotReport.Build(VoiceCommand.Debrief,r.Board,preferences.CopilotVoiceLocale=="en-US"),60,DateTimeOffset.UtcNow.AddSeconds(15)){Locale=preferences.CopilotVoiceLocale,MaySpeakInGame=true};return new(await copilotQueue.SubmitTracked(cue,ct));});
        foreach(var extension in behaviorExtensions)extension.Register(behaviorBoard,behaviorActions);
        Register("SpeakCustom","自定义台词／本地 WAV","",CopilotActionLifetime.Cancellable,false,async(r,ct)=>
        {
            CustomSpeech? speech;lock(authoringGate)speech=authoringPackage.Speech.FirstOrDefault(s=>s.Id==r.Node.Text("speech"));
            if(speech==null)return new(false,"自定义台词不存在");
            if(speech.RequiresTelemetry&&!r.Board.Bool("telemetry.valid"))return new(false,"实时数据不可用");
            if(!preferences.CopilotEnabled||preferences.CopilotMuted||preferences.InformationQuiet)return new(false,"语音关闭／静音");
            return new(await copilotQueue.SubmitTracked(speech.Cue(DateTimeOffset.UtcNow),ct));
        });
        behaviorRuntime=new(behaviorBoard,behaviorActions);
        if(File.Exists(BehaviorTreePath))try{var loaded=JsonSerializer.Deserialize<BehaviorTreeDefinition>(File.ReadAllText(BehaviorTreePath),BehaviorTreeDefinition.Json);if(loaded!=null && BehaviorTreeValidator.Validate(loaded,behaviorBoard,behaviorActions.Definitions).Length==0)behaviorDefinition=loaded;}catch(Exception e) when(e is IOException or JsonException){BehaviorLog("加载失败："+e.Message);}
        behaviorRuntime.Replace(behaviorDefinition,out _);
        var button=new Button{Content="Copilot V0.3 · 行为树编辑器",Margin=new Thickness(0,0,0,8)};button.Click+=(_,_)=>OpenBehaviorEditor();WarThunderPanel.Children.Insert(0,button);
        var mode=new ComboBox{ItemsSource=new[]{"normal","rtb","landing"},SelectedItem="normal",ToolTip="行为树副驾驶模式：normal / landing",Margin=new Thickness(0,0,0,8)};mode.SelectionChanged+=(_,_)=>{if(mode.SelectedItem is string value){Volatile.Write(ref behaviorMode,value);SetNavigationAssistance(value=="landing"?AssistanceState.Landing:value=="rtb"?AssistanceState.RTB:AssistanceState.Normal,"用户切换辅助模式");}};WarThunderPanel.Children.Insert(1,mode);
        router.Register("copilot.behavior.status","本地行为树状态与 Blackboard",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"行为树",new{enabled=behaviorEnabled,mode=behaviorMode,simulated=behaviorSimulated,state=behaviorSensed,board=behaviorSnapshot,traces=behaviorRuntime.Traces}),ct));
        router.Register("copilot.behavior.editor","打开本地行为树编辑器",(r,ct)=>OnUi(r,()=>{OpenBehaviorEditor();return CommandResult.Ok(r,"编辑器已打开");},ct));
        InitializeCopilotVoice();
        _=RunBehaviorLoop(lifetime.Token);
    }
    private async Task RunBehaviorLoop(CancellationToken ct)
    {
        await Task.Yield();await Task.Run(async()=>
        {
            try{while(!ct.IsCancellationRequested)
            {
                try
                {
                    var input=Volatile.Read(ref behaviorInput);var now=DateTimeOffset.UtcNow;double monotonic=Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
                    var sensed=behaviorStates.Update(input.Telemetry,input.Guidance,input.Connected,now,monotonic);if(behaviorSensed!=sensed)BehaviorLog($"状态 {sensed.Lifecycle}/{sensed.Phase}/{sensed.Data}: {sensed.Reason}");Volatile.Write(ref behaviorSensed,sensed);
                    var s=input.Telemetry;var f=WarThunderFlight.Read(sensed.Data=="Valid"?s:null);bool valid=sensed.Data=="Valid" && sensed.Lifecycle=="Active";
                    var values=new List<(string,object?,string,BoardValidity)>();void V(string key,object? value,string source="8111",BoardValidity validity=BoardValidity.Valid)=>values.Add((key,value,source,validity));
                    var ground=GroundReading.Read(s,now,Volatile.Read(ref combatDead));V("ground.valid",ground.Valid);V("ground.vehicle",ground.Vehicle);V("ground.crew",ground.Crew);V("ground.total_crew",ground.TotalCrew);V("ground.ready_ammo",ground.ReadyAmmo);V("ground.repair_seconds",ground.RepairSeconds);V("ground.repairing",ground.Repairing);
                    V("session.active",sensed.Lifecycle=="Active","状态机");V("session.lifecycle",sensed.Lifecycle,"状态机");V("telemetry.valid",valid,"状态机");V("telemetry.state",sensed.Data,"状态机");V("telemetry.age_ms",s==null?null:Math.Max(0,(now-(s.StateTime??s.Time)).TotalMilliseconds));
                    V("flight.phase",sensed.Phase.ToString(),"状态机推测",sensed.Phase==FlightPhase.Unknown?BoardValidity.Unknown:BoardValidity.Valid);V("flight.altitude",f.Altitude);V("flight.ias",f.Ias);V("flight.tas",f.Tas);V("flight.vertical_speed",f.Climb);V("flight.heading",valid?AircraftAttitudeEstimator.Pose(s!).Heading:null);V("flight.pitch",valid?AircraftAttitudeEstimator.Pose(s!).Pitch:null);V("flight.mach",f.Mach);V("flight.aoa",f.Aoa);V("flight.load",f.Load);
                    var phaseSeconds=valid?behaviorStates.PhaseDuration(monotonic):null;V("flight.phase_seconds",phaseSeconds,"状态机／计算推测");V("flight.climb_seconds",phaseSeconds==null?null:sensed.Phase==FlightPhase.Climb?phaseSeconds:0d,"状态机／计算推测");
                    V("aircraft.gear",f.Gear);V("aircraft.flaps",f.Flaps);V("aircraft.fuel",f.Fuel);V("aircraft.fuel_percent",f.Fuel is >=0 && f.FuelCapacity is >0?Math.Clamp(f.Fuel.Value/f.FuelCapacity.Value*100,0,100):null,"计算／初始燃油比例");
                    V("aircraft.airbrake",f.Airbrake);
                    V("airport.distance",valid?(Volatile.Read(ref returnFrame).Available?Volatile.Read(ref returnFrame).Distance:input.Guidance?.Runway.Distance):null);V("airport.heading_error",valid?input.Guidance?.HeadingError:null);V("airport.elevation_known",valid && input.Guidance?.Reading!=null?(object)(input.Guidance.Reading.HeightAboveRunway!=null):null,"跑道手工校准");
                    V("copilot.enabled",Volatile.Read(ref behaviorEnabled),"用户");V("copilot.mode",Volatile.Read(ref behaviorMode),"用户／动作");
                    V("copilot.fuel_low_percent",preferences.CopilotFuelLowPercent,"用户");V("copilot.fuel_critical_percent",preferences.CopilotFuelCriticalPercent,"用户");
                    var interaction=voiceInteraction.Current;
                    V("copilot.assistance",interaction.Assistance.ToString(),"状态机／用户");V("copilot.manual_phase",Volatile.Read(ref combatManualState),"用户");V("mission.combat_allowed",CombatCallsAllowed,"状态机");
                    var returnState=Volatile.Read(ref returnFrame);V("navigation.return_stage",returnState.Stage.ToString(),"状态机");V("navigation.return_reason",returnState.Reason,"状态机");V("navigation.target_airport",returnState.Target?.Name,"用户");V("navigation.target_distance",returnState.Available?returnState.Distance:null,"计算");V("copilot.rtb_reason",Volatile.Read(ref combatRtbReason),"用户");V("copilot.radio",interaction.Radio.ToString(),"状态机／用户");
                    V("map.id",s?.MapKey,"8111");V("map.x",valid?s?.Player?.X:null);V("map.y",valid?s?.Player?.Y:null);
                    V("mission.status",s?.MissionStatus);V("navigation.available",valid&&(input.Guidance!=null||Volatile.Read(ref returnFrame).Available),"计算");V("airport.available",valid&&(input.Guidance!=null||Volatile.Read(ref returnFrame).Available),"计算");
                    V("combat.confirmed_kills",Volatile.Read(ref confirmedVoiceKillsKnown)?(double)Volatile.Read(ref confirmedVoiceKills):null,"确认战报／连接起点");V("recorder.flight_seconds",flightRecorder?.ValidSeconds,"计算");
                    var stats=flightRecorder?.Stats;V("recorder.altitude_min",stats?.MinAltitude,"计算");V("recorder.altitude_max",stats?.MaxAltitude,"计算");V("recorder.ias_min",stats?.MinIas,"计算");V("recorder.ias_max",stats?.MaxIas,"计算");V("recorder.fuel_used",stats is{Samples:>0}?stats.FuelUsed:null,"计算");V("aircraft.type",valid&&s?.Vehicle.Valid==true&&!string.IsNullOrWhiteSpace(s.Vehicle.Type)?s.Vehicle.Type:null);
                    double? Raw(string key)=>valid&&s?.StateValues?.TryGetValue(key,out var raw)==true&&double.TryParse(raw,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:null;
                    V("engine.rpm",Raw("RPM 1"));V("engine.oil_temperature",Raw("oil temp 1, C"));V("engine.water_temperature",Raw("water temp 1, C"));
                    var wx=Raw("Wx, deg/s");var wy=Raw("Wy, deg/s");var wz=Raw("Wz, deg/s");V("flight.angular_rate",wx is>=-10000 and<=10000&&wy is>=-10000 and<=10000&&wz is>=-10000 and<=10000?Math.Sqrt(wx.Value*wx.Value+wy.Value*wy.Value+wz.Value*wz.Value):null,"计算／8111 角速度分量");
                    var throttles=Enumerable.Range(1,4).Select(i=>Raw("throttle "+i+", %")).Where(v=>v is>=0 and<=150).Select(v=>v!.Value).ToArray();V("aircraft.max_throttle",throttles.Length>0?throttles.Max():null,"计算／已返回发动机");
                    double? EngineMax(string stem){var temperatures=Enumerable.Range(1,4).Select(i=>Raw(stem+" "+i+", C")).Where(v=>v!=null).Select(v=>v!.Value).ToArray();return temperatures.Length>0?temperatures.Max():null;}
                    V("engine.max_oil_temperature",EngineMax("oil temp"),"计算／已返回发动机");V("engine.max_water_temperature",EngineMax("water temp"),"计算／已返回发动机");
                    V("fuel.endurance_minutes",valid&&voiceMap==s?.MapKey&&voiceAircraft==s?.Vehicle.Type&&fuelConsumption is >0&&f.Fuel is>=0?f.Fuel.Value/fuelConsumption.Value/60:null,"计算推测");
                    foreach(var extension in behaviorExtensions)values.AddRange(extension.Observe(s,now));
                    lock(authoringGate)
                    {
                    var snapshot=behaviorBoard.Snapshot(now,values.ToArray());if(s!=null)snapshot=snapshot with{Values=new System.Collections.ObjectModel.ReadOnlyDictionary<string,BoardValue>(snapshot.Values.ToDictionary(x=>x.Key,x=>x.Value.Source=="8111"?x.Value with{Updated=s.StateTime??s.Time}:x.Value))};lock(behaviorSimulationGate){if(behaviorSimulated && behaviorSimulation!=null)snapshot=behaviorSimulation with{Time=now};}
                    if(!snapshot.Simulated){snapshot=ApplyCombatSortieGate(snapshot,input.Telemetry);snapshot=ObserveAircraftAlerts(snapshot,monotonic);snapshot=ObserveBattlefield(snapshot,input.Telemetry,monotonic);ObserveCopilotVoice(snapshot,sensed);foreach(var poi in mapVoiceMonitor.Observe(input.Telemetry,now,monotonic))if(!snapshot.Bool("session.dead")&&preferences.CopilotEnabled&&preferences.CopilotMapVoice&&voiceBank.Create(poi.Phrase,preferences.CopilotVoiceLocale,now) is{} mapCue)copilotQueue.Submit(mapCue with{Channel="map-landmark",RequiresMap=true,RequiresTelemetry=false,Caption=mapCue.Text+$" · {poi.Distance:0} m（地图水平距离，归属未核实）"});var mapCells=snapshot.Values.ToDictionary(p=>p.Key,p=>p.Value);bool en=preferences.CopilotVoiceLocale=="en-US";string nearby=string.Join("; ",mapVoiceMonitor.Nearby.Select(p=>(p.Kind=="airfield"?(en?"Airfield":"机场"):p.Kind=="spawn"?(en?"Spawn point":"重生点"):(en?"Objective":"目标点"))+$" {p.Distance:0} m"));mapCells["map.nearby_summary"]=new(behaviorBoard.Definitions.Single(d=>d.Key=="map.nearby_summary"),input.Telemetry?.RunwayBounds?.Valid==true?(nearby.Length>0?nearby:en?"No mapped landmarks in range.":"范围内没有已识别地图地标。"):null,"计算／地图可见标记",now,input.Telemetry?.RunwayBounds?.Valid==true?BoardValidity.Valid:BoardValidity.Unknown);snapshot=snapshot with{Events=voiceEvents.Snapshot(now),Values=mapCells};}
                    snapshot=customStates.Observe(snapshot,monotonic);
                    Volatile.Write(ref behaviorSnapshot,snapshot);if(Volatile.Read(ref behaviorEnabled))behaviorRuntime!.Tick(snapshot,monotonic);
                    }
                }
                catch(Exception e){Volatile.Write(ref behaviorEnabled,false);behaviorRuntime?.Pause();BehaviorLog("决策错误，已暂停："+e.Message);}
                await Task.Delay(TimeSpan.FromSeconds(1/behaviorRuntime!.TickHz),ct);
            }}catch(OperationCanceledException) when(ct.IsCancellationRequested){}finally{behaviorRuntime?.Dispose();}
        },ct);
    }
    private void FeedBehaviorTelemetry(WarThunderSnapshot? snapshot)=>Volatile.Write(ref behaviorInput,new(snapshot,landingGuidance,warThunderEnabled));
    private void OpenBehaviorEditor()
    {
        if(behaviorEditor!=null){behaviorEditor.Show();behaviorEditor.Activate();return;}
        behaviorEditor=new(behaviorBoard,behaviorActions.Definitions,()=>Volatile.Read(ref behaviorSnapshot),()=>behaviorRuntime!.DebugTraces,BehaviorLogs,behaviorDefinition.Copy(),
            (document,run)=>
            {
                lock(authoringGate)
                {
                var errors=BehaviorTreeValidator.Validate(document,behaviorBoard,behaviorActions.Definitions);if(errors.Length>0)return string.Join("\n",errors);
                errors=ValidateAuthoring(authoringPackage with{Tree=document});if(errors.Length>0)return string.Join("\n",errors);
                Directory.CreateDirectory(FileLog.DirectoryPath);string temp=BehaviorTreePath+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(document,BehaviorTreeDefinition.Json));File.Move(temp,BehaviorTreePath,true);
                if(CopilotPresets.Names.Contains(document.Name)){string folder=Path.Combine(FileLog.DirectoryPath,"copilot-presets");Directory.CreateDirectory(folder);string target=Path.Combine(folder,document.Name+".json");File.WriteAllText(target+".tmp",JsonSerializer.Serialize(document,BehaviorTreeDefinition.Json));File.Move(target+".tmp",target,true);}
                if(File.Exists(AuthoringPath)){var next=authoringPackage with{Tree=document.Copy()};File.WriteAllText(AuthoringPath+".tmp",CopilotAuthoring.Serialize(next));File.Move(AuthoringPath+".tmp",AuthoringPath,true);authoringPackage=next;}
                if(run){if(!behaviorRuntime!.Replace(document,out errors))return string.Join("\n",errors);behaviorDefinition=document.Copy();Volatile.Write(ref behaviorEnabled,true);}else behaviorDefinition=document.Copy();return "";
                }
            },()=>{Volatile.Write(ref behaviorEnabled,false);behaviorRuntime!.Pause();},
            (simulate,values)=>{Volatile.Write(ref behaviorEnabled,false);behaviorRuntime!.Pause();lock(behaviorSimulationGate){behaviorSimulation=values==null?null:values with{Simulated=true};Volatile.Write(ref behaviorSimulated,simulate);}});
        if(FileLog.TestDirectoryOverride!=null){behaviorEditor.ShowActivated=false;behaviorEditor.Left=-20000;behaviorEditor.Top=-20000;}
        behaviorEditor.Closed+=(_,_)=>behaviorEditor=null;behaviorEditor.Show();
    }
}
