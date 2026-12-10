using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;
public partial class MainWindow
{
    private readonly BattlefieldStateMachine battlefieldStates=new();
    private readonly CombatMissionStateMachine combatMissionStates=new();
    private readonly CombatSortieGate combatSortieGate=new();
    private AircraftEngagement latestEngagement=new(null,null,null,null,null,"等待遥测");
    private BattlefieldState latestBattlefield=new(BattlefieldAspect.Unknown,"等待出生机场参考");
    private CombatMissionState? latestCombatMission;
    private int combatDeathRevision,combatSortieReset,observedSortieReset;
    private bool combatDead;
    private string combatRtbReason="";
    private void OnCombatDeath()
    {
        Interlocked.Increment(ref combatDeathRevision);Volatile.Write(ref combatDead,true);
        returnNavigation.Reset();Volatile.Write(ref returnFrame,new(DateTimeOffset.UtcNow,"",ReturnStage.None,"死亡，暂停导航"));copilotQueue.Clear();copilotSpeechCancellation?.Cancel();combatFeedbackWindow?.Hide();SuspendRunwayApproach();SuspendAircraftAttitude();minimapWindow?.SetReturnRoute(Volatile.Read(ref returnFrame));if(!preferences.MinimapEnabled)minimapWindow?.Hide();
        copilotCaption="";copilotCaptionUntil=default;hudPresentation.ClearFeedback();RefreshUnifiedHud();
        voiceEvents.Clear();
    }
    private BoardSnapshot ApplyCombatSortieGate(BoardSnapshot snapshot,WarThunderSnapshot? s)
    {
        int reset=Volatile.Read(ref combatSortieReset);
        if(reset!=observedSortieReset){observedSortieReset=reset;combatSortieGate.Reset(Volatile.Read(ref combatDeathRevision));battlefieldStates.Reset();engagementMonitor.Reset();}
        bool groundAlive=snapshot.Bool("ground.valid")||GroundReading.Read(s,snapshot.Time).Valid;
        bool live=combatSortieGate.Update(s,snapshot.Bool("telemetry.valid")||groundAlive,Volatile.Read(ref combatDeathRevision));
        Volatile.Write(ref combatDead,combatSortieGate.Dead);
        if(combatSortieGate.JustResumed){fuelVoiceGate.Reset();lastFuel=null;fuelConsumption=null;battlefieldStates.Reset();engagementMonitor.Reset();voiceEvents.Clear();voiceEvents.Publish("OnSortieStart",snapshot.Time,combatSortieGate.EntryReason);voiceInteraction.Change(AssistanceState.Normal,reason:combatSortieGate.EntryReason);Volatile.Write(ref behaviorMode,"normal");Volatile.Write(ref combatManualState,null);Volatile.Write(ref combatRtbReason,"");}
        var cells=snapshot.Values.ToDictionary(p=>p.Key,p=>p.Value);
        cells["session.dead"]=new(cells["session.dead"].Definition,combatSortieGate.Dead,"本人新增死亡战报／重生门控",snapshot.Time,BoardValidity.Valid){Provenance=BoardSource.State};
        if(!live)cells["telemetry.valid"]=cells["telemetry.valid"] with{Value=false};
        if(!live){cells["session.active"]=cells["session.active"] with{Value=false};cells["ground.valid"]=cells["ground.valid"] with{Value=false};}
        return snapshot with{Values=cells};
    }
    private BoardSnapshot ObserveBattlefield(BoardSnapshot snapshot,WarThunderSnapshot? s,double clock)
    {
        var engagement=Volatile.Read(ref latestEngagement);
        if(snapshot.Bool("session.dead"))battlefieldStates.Reset();
        var battlefield=battlefieldStates.Update(s,snapshot,engagement,clock);
        if(!CombatCallsAllowed){battlefieldStates.Suspend();battlefield=battlefield with{Aspect=BattlefieldAspect.Unknown,Phrase=null,Reason="当前任务状态暂停 Hot／Cold："+PolicyPhase};}
        Volatile.Write(ref latestBattlefield,battlefield);
        var mission=combatMissionStates.Update(snapshot,engagement,battlefield,snapshot.Bool("session.dead"),clock);
        var previous=Volatile.Read(ref latestCombatMission);Volatile.Write(ref latestCombatMission,mission);
        var cells=snapshot.Values.ToDictionary(p=>p.Key,p=>p.Value);
        void S(string key,object? value,bool estimated=true)=>cells[key]=new(cells[key].Definition,value,estimated?"用户机场中点规则／实际位移／推测":"任务状态机",snapshot.Time,value==null?BoardValidity.Unknown:BoardValidity.Valid){Provenance=estimated?BoardSource.Estimated:BoardSource.State,Inferred=estimated};
        S("combat.aspect",battlefield.Aspect.ToString());S("combat.battlefield_available",battlefield.Available);S("combat.battlefield_reason",battlefield.Reason);
        S("combat.battlefield_x",battlefield.CenterX);S("combat.battlefield_y",battlefield.CenterY);S("combat.home_x",battlefield.HomeX);S("combat.home_y",battlefield.HomeY);S("combat.opposite_x",battlefield.OppositeX);S("combat.opposite_y",battlefield.OppositeY);S("combat.battlefield_distance",battlefield.Distance);S("combat.battlefield_track_error",battlefield.TrackError);
        S("mission.phase",mission.Phase.ToString(),false);S("mission.phase_reason",mission.Reason,false);
        if(previous?.Phase!=mission.Phase||previous?.Aspect!=mission.Aspect)voiceEvents.Publish("OnMissionChanged",snapshot.Time,mission.Phase+"/"+mission.Aspect);
        if(battlefield.Phrase is{} phrase&&preferences.CopilotEnabled&&preferences.CopilotAircraftAlerts&&!snapshot.Bool("session.dead")&&voiceBank.Create(phrase,preferences.CopilotVoiceLocale,snapshot.Time) is{} cue)
            copilotQueue.Submit(cue with{Channel="combat-aspect",RequiresTelemetry=true,RequiresMap=true,Expires=snapshot.Time.AddSeconds(5)});
        return snapshot with{Values=cells};
    }
    private void InitializeCombatTactics(StackPanel parent)
    {
        router.Register("copilot.session.status","驾驶证据、生命周期与进场检测原因",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"驾驶片段",new{driving=warThunderEnabled&&CopilotDrivingEvidence.Available(warThunderSnapshot,DateTimeOffset.UtcNow),lifecycle=Volatile.Read(ref behaviorSensed)?.Lifecycle,reason=Volatile.Read(ref behaviorSensed)?.Reason,entryReason=combatSortieGate.EntryReason,dead=Volatile.Read(ref combatDead)}),ct));
        var body=new StackPanel();
        body.Children.Add(new TextBlock{Text="任务状态：ENTRY／CLIMBING／ENGAGING（HOT、COLD）／RTB／APPROACHING／DEAD。连接、飞行阶段、语音静默保持独立。\nEngaging：默认 |G|≥4 持续 0.6 秒，8 秒内机体方向变化 >60°、变化速率 ≥15°/秒；左右或上下的大幅转向均可，不要求加力。\nHot／Cold：出生附近机场（12 km 内）与最远可见机场的中点作为估计战场。依实际位移判断接近／远离；需大幅机动和方向持续确认，首次飞向战场不播 Hot。机场归属和战场范围均未核实；少于两个机场时不猜。",TextWrapping=TextWrapping.Wrap});
        var readout=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,6)};body.Children.Add(readout);
        var check=new Button{Content="读取任务状态与未触发原因"};check.Click+=(_,_)=>{var m=Volatile.Read(ref latestCombatMission);var b=Volatile.Read(ref latestBattlefield);var e=Volatile.Read(ref latestEngagement);readout.Text=$"{m?.Phase.ToString()??"ENTRY"} / {b.Aspect}\n{m?.Reason}\nEngaging：{e.Reason}\n转向 {e.TurnDegrees:0.#}° · {e.Direction}\n战场：{b.Reason}";};body.Children.Add(check);
        var rtb=new Button{Content="Winchester · 确认弹药耗尽并返航",Margin=new Thickness(0,6,0,0)};rtb.Click+=(_,_)=>readout.Text=ExecuteLocalVoice("winchester",1,true);body.Children.Add(rtb);
        body.Children.Add(new TextBlock{Text="Winchester 使用用户明确确认，不根据机炮为空推断全部弹药耗尽。已确认本人死亡后暂停自动播报；等待载具恢复及新鲜地图自机位置后重置出击状态。",TextWrapping=TextWrapping.Wrap});
        parent.Children.Add(new Expander{Header="任务状态机 · Engaging / Hot / Cold",Content=body,Margin=new Thickness(0,6,0,6)});
        router.Register("copilot.tactics.status","任务状态／机场中点推测／机动未触发原因",(r,ct)=>OnUi(r,()=>{var m=Volatile.Read(ref latestCombatMission);return CommandResult.Ok(r,"战术状态机",new{phase=PolicyPhase,reason=m?.Reason,dead=Volatile.Read(ref combatDead),engagement=Volatile.Read(ref latestEngagement),battlefield=Volatile.Read(ref latestBattlefield),treeEnabled=Volatile.Read(ref behaviorEnabled)});},ct));
    }
}
