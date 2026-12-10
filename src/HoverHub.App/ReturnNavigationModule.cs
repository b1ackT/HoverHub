using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private readonly ReturnNavigation returnNavigation=new();
    private ReturnFrame returnFrame=new(DateTimeOffset.MinValue,"",ReturnStage.None,"等待出生地图");
    private string? combatManualState;
    private bool ReturnMapActive=>Volatile.Read(ref returnFrame) is{Available:true,Target:not null,Stage:ReturnStage.RTB or ReturnStage.APPROACHING} frame&&DateTimeOffset.UtcNow-frame.Time<TimeSpan.FromSeconds(1.5);
    private bool CombatCallsAllowed=>MissionBehaviorPolicy.CombatAllowed(Volatile.Read(ref combatDead),voiceInteraction.Current.Assistance.ToString(),Volatile.Read(ref combatManualState));
    private string PolicyPhase=>Volatile.Read(ref combatDead)?"DEAD":voiceInteraction.Current.Assistance is AssistanceState.RTB or AssistanceState.Landing?Volatile.Read(ref returnFrame).Stage==ReturnStage.APPROACHING||Volatile.Read(ref combatManualState)=="APPROACHING"?"APPROACHING":"RTB":Volatile.Read(ref combatManualState)??Volatile.Read(ref latestCombatMission)?.Phase.ToString()??"ENTRY";
    private ReturnOptions ReturnOptions=>preferences.ReturnNavigation is{} p&&p.Valid?p with{ApproachKm=preferences.LandingGuideDistanceKm}:new(){ApproachKm=preferences.LandingGuideDistanceKm};
    private void SuppressCombatCalls()
    {
        foreach(string channel in new[]{"phrase:combat.engaging","phrase:combat.going_hot","phrase:combat.going_cold","combat-aspect"})copilotQueue.CancelChannel(channel);
        if(copilotSpeaking is{} playing&&MissionBehaviorPolicy.IsCombatCall(playing.PhraseId))copilotSpeechCancellation?.Cancel();
        if(unifiedNotice is{} n&&(n.Source=="combat-aspect"||n.Source=="phrase:combat.engaging"||n.Title.StartsWith("Engaging",StringComparison.OrdinalIgnoreCase)))hudPresentation.Remove(n.Id);
    }
    private void SetNavigationAssistance(AssistanceState mode,string reason="用户请求返航")
    {
        combatRtbReason=mode==AssistanceState.Normal?"":reason;voiceInteraction.Change(mode,reason:reason);behaviorMode=mode==AssistanceState.Normal?"normal":mode==AssistanceState.Landing?"landing":"rtb";
        Volatile.Write(ref combatManualState,null);returnNavigation.Request(mode!=AssistanceState.Normal);
        if(mode!=AssistanceState.Normal)SuppressCombatCalls();else{runwayShow.IsChecked=false;SuspendRunwayApproach();}
        UpdateReturnNavigation(warThunderSnapshot);UpdateRunwayApproach(warThunderSnapshot);RefreshUnifiedHud();
    }
    private bool SelectReturnAirport(string id,VoiceCommand command=VoiceCommand.RTB)
    {
        if(Volatile.Read(ref combatDead))return false;
        if(!returnNavigation.Select(id,warThunderSnapshot))return false;
        var phase=Volatile.Read(ref combatManualState);
        voiceInteraction.Change(AssistanceState.RTB,reason:command==VoiceCommand.Winchester?"Winchester（用户确认弹药耗尽）":"用户选择返航机场");behaviorMode="rtb";
        combatRtbReason=command==VoiceCommand.Winchester?"Winchester（用户确认弹药耗尽）":"用户选择返航机场";
        if(phase is not("RTB" or "APPROACHING"))Volatile.Write(ref combatManualState,null);
        SuppressCombatCalls();UpdateReturnNavigation(warThunderSnapshot);UpdateRunwayApproach(warThunderSnapshot);
        SetModule("warthunder");UpdateMinimap();
        PublishFeedback("return-navigation","RTB · "+Volatile.Read(ref returnFrame).Target?.Name,"地图已显示路线；到达设定范围后启用进近引导。");return true;
    }
    private void SetManualMissionState(CombatMissionPhase? phase)
    {
        if(phase==null){Volatile.Write(ref combatManualState,null);UpdateReturnNavigation(warThunderSnapshot);return;}
        if(phase==CombatMissionPhase.DEAD){Volatile.Write(ref combatManualState,"DEAD");OnCombatDeath();return;}
        if(Volatile.Read(ref combatDead)){Interlocked.Increment(ref combatSortieReset);Volatile.Write(ref combatDead,false);}
        if(phase is CombatMissionPhase.RTB or CombatMissionPhase.APPROACHING){SetNavigationAssistance(AssistanceState.RTB,"用户手动选择 "+phase);Volatile.Write(ref combatManualState,phase.Value.ToString());}
        else{SetNavigationAssistance(AssistanceState.Normal,"用户手动选择 "+phase);Volatile.Write(ref combatManualState,phase.Value.ToString());}
        if(!CombatCallsAllowed)SuppressCombatCalls();UpdateReturnNavigation(warThunderSnapshot);UpdateRunwayApproach(warThunderSnapshot);
        PublishFeedback("mission-state",phase.Value.ToString(),"手动状态已选择；数据有效性仍单独检查。");
    }
    private void UpdateReturnNavigation(WarThunderSnapshot? snapshot)
    {
        if(Volatile.Read(ref combatDead)){returnNavigation.Reset();Volatile.Write(ref returnFrame,new(DateTimeOffset.UtcNow,"",ReturnStage.None,"本人死亡，暂停导航"));return;}
        var prior=Volatile.Read(ref returnFrame);double? elevation=prior.Target?.Runway is{} r&&runwayElevations.TryGetValue(r.Key,out var h)?h:null;
        var frame=returnNavigation.Update(snapshot,DateTimeOffset.UtcNow,Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency,ReturnOptions,elevation,Volatile.Read(ref combatManualState)=="APPROACHING");
        Volatile.Write(ref returnFrame,frame);
        if(frame.Alerts.Contains("approach.go_around"))Volatile.Write(ref combatManualState,null);
        if(frame.SessionChanged){voiceInteraction.Change(AssistanceState.Normal,reason:"新地图／载具，重新记录出生机场");behaviorMode="normal";Volatile.Write(ref combatManualState,null);}
        if(frame.Stage is ReturnStage.RTB or ReturnStage.APPROACHING)SuppressCombatCalls();
        if(frame.Stage==ReturnStage.APPROACHING&&prior.Stage!=ReturnStage.APPROACHING)PublishFeedback("return-navigation","APPROACHING · "+frame.Target?.Name,"进入设定距离，启用降落引导与进近检查。");
        if(preferences.CopilotEnabled&&preferences.CopilotAircraftAlerts)
        foreach(string id in frame.Alerts)if(voiceBank.Create(id,preferences.CopilotVoiceLocale,frame.Time) is{} cue){copilotQueue.Submit(cue with{Channel="approach:"+id,RequiresTelemetry=true,RequiresMap=true,Expires=frame.Time.AddSeconds(5)});PublishFeedback("approach",cue.Text);}
        foreach(string id in new[]{"approach.gear","approach.speed","approach.sink"})if(frame.Stage!=ReturnStage.APPROACHING||!frame.Available)copilotQueue.CancelChannel("approach:"+id);else if(!frame.ActiveChecks.Contains(id))copilotQueue.CancelPendingChannel("approach:"+id);
        if(minimapWindow!=null){minimapWindow.SetReturnRoute(frame);minimapWindow.Surface.InvalidateVisual();}
        if(prior.Target?.Id!=frame.Target?.Id||prior.Stage!=frame.Stage)UpdateMinimap();
    }
    private void InitializeReturnNavigationControls(StackPanel parent)
    {
        preferences.ReturnNavigation=preferences.ReturnNavigation is{} p&&p.Valid?p:new();
        var body=new StackPanel();body.Children.Add(new TextBlock{Text="首次有效位置后 8 秒内记录范围中的机场，本局保留为我方参考机场（用户规则推定，非已验证阵营）。RTB 必须选择目标；远处只画地图路线。到达降落框启用距离后，持续确认进入 APPROACHING。",TextWrapping=TextWrapping.Wrap});
        void Setting(string title,double value,double min,double max,Action<double> save){var label=new TextBlock{Text=title+"："+value.ToString("0.#")};body.Children.Add(label);var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=1,IsSnapToTickEnabled=true};slider.ValueChanged+=(_,_)=>{label.Text=title+"："+slider.Value.ToString("0.#");save(slider.Value);preferences.Save();};body.Children.Add(slider);}
        Setting("出生机场记录范围（km）",ReturnOptions.FriendlyRadiusKm,2,30,v=>preferences.ReturnNavigation=ReturnOptions with{FriendlyRadiusKm=v});
        Setting("进近起落架提醒距离（km）",ReturnOptions.GearWarnKm,1,10,v=>preferences.ReturnNavigation=ReturnOptions with{GearWarnKm=v});
        Setting("进近 IAS 提醒线（km/h，通用自定值，非机型认证限制）",ReturnOptions.MaxIas,100,1000,v=>preferences.ReturnNavigation=ReturnOptions with{MaxIas=v});
        Setting("进近下降率提醒线（m/s）",ReturnOptions.MaxSink,3,60,v=>preferences.ReturnNavigation=ReturnOptions with{MaxSink=v});
        body.Children.Add(new TextBlock{Text="接近阶段距离使用降落引导的距离设置。缺少起落架／速度／垂速不猜；复飞提醒需已接入跑道、越过远端并仍有空中迹象。无跑道端点时仅保留机场方向，不伪造跑道错过判断。",TextWrapping=TextWrapping.Wrap});
        parent.Children.Add(new Expander{Header="RTB／APPROACHING · 机场与进近检查",Content=body});
        router.Register("copilot.return.status","出生侧机场／返航路线／进近阶段",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"返航导航",Volatile.Read(ref returnFrame)),ct));
        router.Register("copilot.return.select","选择本次出击记录的我方参考机场",(r,ct)=>OnUi(r,()=>SelectReturnAirport(r.String("id")??"")?CommandResult.Ok(r,"返航机场已锁定"):CommandResult.Fail(r,"unavailable_airport","机场不在本局出生范围记录中，或缺少地图"),ct));
        router.Register("copilot.mission.state","手动任务状态或 auto",(r,ct)=>OnUi(r,()=>{string value=r.String("value")??"";if(value=="auto"){SetManualMissionState(null);return CommandResult.Ok(r,"已恢复自动任务状态");}if(!Enum.TryParse<CombatMissionPhase>(value,false,out var phase)||!Enum.IsDefined(phase))return CommandResult.Fail(r,"invalid_state","value 为 auto/ENTRY/CLIMBING/ENGAGING/RTB/APPROACHING/DEAD");SetManualMissionState(phase);return CommandResult.Ok(r,"任务状态已选择");},ct));
    }
}
