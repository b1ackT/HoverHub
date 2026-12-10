using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;
public partial class MainWindow
{
    private readonly CopilotInteractionState voiceInteraction=new();
    private readonly CopilotVoiceBank voiceBank=new();
    private readonly MapVoiceMonitor mapVoiceMonitor=new();
    private readonly CopilotEventJournal voiceEvents=new();
    private CopilotFlightRecorder? flightRecorder;
    private CopilotCue? lastVoiceCue;
    private long assistanceRevision;
    private int confirmedVoiceKills;
    private bool confirmedVoiceKillsKnown;
    private string voiceMap="",voiceMission="";
    private readonly TelemetryVoiceGate telemetryVoiceGate=new();
    private readonly FuelVoiceGate fuelVoiceGate=new();
    private string voiceAircraft="",voiceLifecycle="";
    private bool voiceSessionEnded;
    private FlightPhase voicePhase;
    private double? lastFuel;
    private DateTimeOffset lastFuelTime;
    private double? fuelConsumption;
    private void InitializeCopilotVoice()
    {
        if(preferences.CopilotFuelPolicyVersion<1){if(preferences.CopilotFuelLowPercent==20)preferences.CopilotFuelLowPercent=10;if(preferences.CopilotFuelCriticalPercent==5)preferences.CopilotFuelCriticalPercent=3;preferences.CopilotFuelPolicyVersion=1;preferences.Save();}
        if(preferences.CopilotVoiceLocale is not("zh-CN" or "en-US"))preferences.CopilotVoiceLocale="zh-CN";
        flightRecorder=new(Path.Combine(FileLog.DirectoryPath,"flights"));
        var body=new StackPanel();
        var mapVoice=new CheckBox{Content="地图地标语音（机场／重生点／目标点，非敌情判断）",IsChecked=preferences.CopilotMapVoice};mapVoice.Click+=(_,_)=>{preferences.CopilotMapVoice=mapVoice.IsChecked==true;preferences.Save();};body.Children.Add(mapVoice);
        var notices=new CheckBox{Content="朗读新通知：应用名称；开启正文读取后读标题和内容",IsChecked=preferences.CopilotNotificationVoice};notices.Click+=(_,_)=>{preferences.CopilotNotificationVoice=notices.IsChecked==true;preferences.Save();};body.Children.Add(notices);
        if(!double.IsFinite(preferences.CopilotFuelLowPercent))preferences.CopilotFuelLowPercent=10;
        if(!double.IsFinite(preferences.CopilotFuelCriticalPercent))preferences.CopilotFuelCriticalPercent=3;
        preferences.CopilotFuelLowPercent=Math.Clamp(preferences.CopilotFuelLowPercent,0,100);preferences.CopilotFuelCriticalPercent=Math.Clamp(preferences.CopilotFuelCriticalPercent,0,preferences.CopilotFuelLowPercent);
        var language=new ComboBox{ItemsSource=new[]{"zh-CN","en-US"},SelectedItem=preferences.CopilotVoiceLocale,Margin=new Thickness(0,6,0,6)};
        language.SelectionChanged+=(_,_)=>{preferences.CopilotVoiceLocale=language.SelectedItem as string??"zh-CN";preferences.Save();};body.Children.Add(language);
        var critical=new CheckBox{Content="关键警告允许突破无线电静默",IsChecked=preferences.CopilotCriticalBreaksSilence};critical.Click+=(_,_)=>{preferences.CopilotCriticalBreaksSilence=critical.IsChecked==true;preferences.Save();};body.Children.Add(critical);
        var record=new CheckBox{Content="保存本地飞行遥测记录（不记录聊天或玩家姓名）",IsChecked=preferences.CopilotRecordFlight};record.Click+=(_,_)=>{preferences.CopilotRecordFlight=record.IsChecked==true;preferences.Save();};body.Children.Add(record);
        body.Children.Add(new TextBlock{Text="燃油提醒：相对 Mfuel0，非已确认油箱容量。默认低油 10%／告急 3%，持续 3 秒确认；低油至少间隔 180 秒，告急 60 秒。主动检查油量不受限制。",TextWrapping=TextWrapping.Wrap});
        var thresholds=new StackPanel{Orientation=Orientation.Horizontal};var lowInput=new TextBox{Text=preferences.CopilotFuelLowPercent.ToString(CultureInfo.InvariantCulture),Width=65};var criticalInput=new TextBox{Text=preferences.CopilotFuelCriticalPercent.ToString(CultureInfo.InvariantCulture),Width=65};thresholds.Children.Add(lowInput);thresholds.Children.Add(criticalInput);body.Children.Add(thresholds);
        var saveThresholds=new Button{Content="保存核心燃油阈值"};saveThresholds.Click+=(_,_)=>{if(double.TryParse(lowInput.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var low)&&double.IsFinite(low)&&double.TryParse(criticalInput.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var urgent)&&double.IsFinite(urgent)&&urgent>=0&&low>=urgent&&low<=100){preferences.CopilotFuelLowPercent=low;preferences.CopilotFuelCriticalPercent=urgent;preferences.Save();saveThresholds.Content="阈值已保存";}else saveThresholds.Content="需要 0 ≤ 告急 ≤ 低油量 ≤ 100";};body.Children.Add(saveThresholds);
        body.Children.Add(new TextBlock{Text="固定指令：Status report／状态报告、Fuel check／检查燃油、RTB／返航、Landing／降落、取消导航、无线电静默、恢复通信。按键说话 Ctrl+Alt+V，需在原语音设置中明确开启麦克风；仅使用本机识别。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,6)});
        var input=new TextBox{ToolTip="本地固定指令，不发送云端",Margin=new Thickness(0,6,0,6)};body.Children.Add(input);
        var result=new TextBlock{TextWrapping=TextWrapping.Wrap};var submit=new Button{Content="执行本地指令"};submit.Click+=(_,_)=>result.Text=ExecuteLocalVoice(input.Text,1,true);body.Children.Add(submit);body.Children.Add(result);
        var commands=new ComboBox{ItemsSource=LocalVoiceCommandRouter.Aliases.Values.Select(x=>x[0]).ToArray(),Margin=new Thickness(0,6,0,6)};commands.SelectionChanged+=(_,_)=>input.Text=commands.SelectedItem?.ToString()??"";body.Children.Add(commands);
        InitializeCommandWheel(body);
        InitializeCombatTactics(body);
        InitializeReturnNavigationControls(body);
        InitializeAircraftAlerts(body);
        InitializeFeedbackControls(body);
        InitializeCombatAudio(body);
        InitializeGroundCopilot(body);
        InitializeRecordedVoice(body);
        InitializeCopilotAuthoring(body);
        WarThunderPanel.Children.Insert(0,new Expander{Header="Copilot V0.3 · 本地指令／语音／飞行记录",Content=body,Margin=new Thickness(0,0,0,8)});
        router.Register("copilot.voice.command","执行本地固定指令，不发送云端",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,ExecuteLocalVoice(r.String("text")??"",1,true)),ct));
        router.Register("copilot.voice.state","读取独立辅助和无线电状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"本地语音状态",new{interaction=voiceInteraction.Current,locale=preferences.CopilotVoiceLocale,recording=preferences.CopilotRecordFlight,recordingError=flightRecorder?.Error,recordingDropped=flightRecorder?.Dropped}),ct));
    }
    private string ExecuteLocalVoice(string text,double confidence,bool typed=false)
    {
        var match=LocalVoiceCommandRouter.Match(text,confidence,typed);
        if(!match.Accepted){copilotState=match.Reason;return match.Reason;}
        if(!preferences.CopilotEnabled)return "请先开启本地僚机。";
        string locale=preferences.CopilotVoiceLocale;var now=DateTimeOffset.UtcNow;CopilotCue? cue=null;
        switch(match.Command)
        {
            case VoiceCommand.KillerStats:
                string query=RequestPlayerStatsFromWheel();if(query.StartsWith("暂无",StringComparison.Ordinal)){PublishFeedback("external","战绩查询",query);return query;}cue=voiceBank.Create("stats.lookup",locale,now,true);if(cue!=null)cue=cue with{Caption=query};break;
            case VoiceCommand.ToggleAutoStats:SetPlayerStatsAuto(!playerStatsOptions.AutoLookup);cue=voiceBank.Create(playerStatsOptions.AutoLookup?"stats.auto_on":"stats.auto_off",locale,now,true);break;
            case VoiceCommand.Winchester:SetNavigationAssistance(AssistanceState.RTB,"Winchester（用户确认弹药耗尽）");cue=voiceBank.Create("nav.winchester",locale,now,true);break;
            case VoiceCommand.RTB:SetNavigationAssistance(AssistanceState.RTB,"用户请求返航");cue=voiceBank.Create("navigation.rtb",locale,now,true);break;
            case VoiceCommand.Landing:SetNavigationAssistance(AssistanceState.Landing,"用户请求降落辅助，先选择返航机场");cue=voiceBank.Create("navigation.landing",locale,now,true);break;
            case VoiceCommand.CancelNavigation:SetNavigationAssistance(AssistanceState.Normal,"取消导航");cue=voiceBank.Create("navigation.cancel",locale,now,true);break;
            case VoiceCommand.Silence:voiceInteraction.Change(radio:RadioState.Silent);copilotSpeechCancellation?.Cancel();cue=voiceBank.Create("radio.silent",locale,now,true);break;
            case VoiceCommand.Resume:voiceInteraction.Change(radio:RadioState.Active);cue=voiceBank.Create("radio.active",locale,now,true);break;
            case VoiceCommand.Repeat:
                cue=lastVoiceCue is{} previous && previous.Expires>now && (!previous.RequiresTelemetry||Volatile.Read(ref behaviorSnapshot)?.Bool("telemetry.valid")==true)&&(!previous.RequiresGroundTelemetry||GroundReading.Read(warThunderSnapshot,now,Volatile.Read(ref combatDead)).Valid)?previous with{Id=Guid.NewGuid().ToString("N"),Channel="request:repeat",PlayerRequest=true,Priority=70,CooldownSeconds=0}:voiceBank.Create("data.insufficient",locale,now,true);break;
            default:
                string answer=LocalCopilotReport.Build(match.Command,Volatile.Read(ref behaviorSnapshot),locale=="en-US");
                cue=new(Guid.NewGuid().ToString("N"),"request:"+match.Command,answer,70,now.AddSeconds(15)){Locale=locale,PlayerRequest=true,RequiresGroundTelemetry=Volatile.Read(ref behaviorSnapshot)?.Bool("ground.valid")==true&&match.Command is VoiceCommand.Status or VoiceCommand.Warning or VoiceCommand.GroundCrew or VoiceCommand.GroundReady or VoiceCommand.GroundRepair,RequiresTelemetry=Volatile.Read(ref behaviorSnapshot)?.Bool("telemetry.valid")==true && match.Command is not(VoiceCommand.Sortie or VoiceCommand.Debrief or VoiceCommand.Kills or VoiceCommand.FlightTime)};break;
        }
        copilotQueue.Silent=voiceInteraction.Current.Radio==RadioState.Silent;copilotQueue.CriticalBreaksSilence=preferences.CopilotCriticalBreaksSilence;
        if(match.Command is VoiceCommand.RTB or VoiceCommand.Landing or VoiceCommand.Winchester)
        {
            if(cue!=null)cue=cue with{Caption=cue.Text+(locale=="en-US"?" Select a recorded friendly-reference airfield in the RTB submenu. Landing guidance starts only on approach.":"请在返航子轮盘选择已记录的我方参考机场；接近前仅显示地图路线。")};
        }
        if(cue==null)return "没有可用台词。";copilotQueue.Submit(cue);copilotCaption=cue.Caption??cue.Text;copilotCaptionUntil=cue.Expires;UpdateWarThunderPanel();return cue.Caption??cue.Text;
    }
    private void ObserveCopilotVoice(BoardSnapshot snapshot,CopilotSensedState sensed)
    {
        var now=snapshot.Time;var state=voiceInteraction.Current;
        if(sensed.Lifecycle=="Ended"&&voiceLifecycle!="Ended"){copilotQueue.Clear();voiceEvents.Clear();Volatile.Write(ref voiceSessionEnded,true);}
        if(sensed.Lifecycle=="Active"&&Volatile.Read(ref voiceSessionEnded)){voiceInteraction.Change(AssistanceState.Normal,reason:"已确认战局结束后的重新激活");Volatile.Write(ref behaviorMode,"normal");Volatile.Write(ref voiceSessionEnded,false);}
        voiceLifecycle=sensed.Lifecycle;
        if(snapshot.Bool("session.dead")||sensed.Lifecycle!="Active")
        {
            fuelVoiceGate.Observe(null,false,0);lastFuel=null;fuelConsumption=null;voicePhase=FlightPhase.Unknown;
            copilotQueue.CancelChannel("phrase:fuel.low");copilotQueue.CancelChannel("phrase:fuel.critical");
            return;
        }
        void Event(string name,string detail=""){voiceEvents.Publish(name,now,detail);if(preferences.CopilotRecordFlight)flightRecorder?.Mark("event:"+name,detail,now);}
        void Say(string id){if(preferences.CopilotEnabled&&voiceBank.Create(id,preferences.CopilotVoiceLocale,now) is{} cue)copilotQueue.Submit(cue);}
        if(state.Revision!=assistanceRevision){assistanceRevision=state.Revision;Event("OnAssistanceStateChanged",state.Assistance.ToString());}
        bool live=snapshot.Bool("telemetry.valid");
        if(sensed.Phase!=FlightPhase.Cruise)copilotQueue.CancelPendingChannel("phrase:flight.cruise");
        if(sensed.Phase!=FlightPhase.Climb)copilotQueue.CancelPendingChannel("phrase:flight.climb");
        if(sensed.Phase!=FlightPhase.Descent)copilotQueue.CancelPendingChannel("phrase:flight.descent");
        double monotonic=System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency;
        if(telemetryVoiceGate.Observe(live||snapshot.Bool("ground.valid"),monotonic) is bool restored){Event(restored?"OnTelemetryRestored":"OnTelemetryLost");Say(restored?"telemetry.restored":"telemetry.lost");}
        if(voicePhase!=sensed.Phase){var previousPhase=voicePhase;voicePhase=sensed.Phase;Event("OnFlightStateChanged",sensed.Phase.ToString());if(previousPhase!=FlightPhase.Unknown&&preferences.CopilotContextVoice&&Volatile.Read(ref aircraftAlertStates).All(s=>s.Active!=true)){string? phrase=sensed.Phase switch{FlightPhase.Climb=>"flight.climb",FlightPhase.Cruise=>"flight.cruise",FlightPhase.Descent=>"flight.descent",FlightPhase.Approach=>"flight.approach_state",_=>null};if(phrase!=null)Say(phrase);}}
        string map=snapshot.Text("map.id")??"";if(map.Length>0&&voiceMap!=map){if(voiceMap.Length>0){voiceEvents.Clear();Event("OnMapChanged");}voiceMap=map;lastFuel=null;fuelConsumption=null;}
        string aircraft=snapshot.Text("aircraft.type")??"";if(aircraft!=voiceAircraft){voiceAircraft=aircraft;lastFuel=null;fuelConsumption=null;}
        string mission=snapshot.Text("mission.status")??"";if(mission!=voiceMission){if(voiceMission.Length>0)Event("OnMissionChanged",mission);voiceMission=mission;}
        double? percent=snapshot.Get("aircraft.fuel_percent") is{Value:double fuelPercent,Validity:BoardValidity.Valid}?fuelPercent:null;
        if(fuelVoiceGate.Observe(percent,live,monotonic,preferences.CopilotFuelLowPercent,preferences.CopilotFuelCriticalPercent) is{} fuelPhrase){Event("OnWarningRaised",fuelPhrase);Say(fuelPhrase);}
        if(live && snapshot.Get("aircraft.fuel") is{Value:double fuel})
        {if(lastFuel is double old && now-lastFuelTime>=TimeSpan.FromSeconds(15)){double seconds=(now-lastFuelTime).TotalSeconds;double loss=old-fuel;if(loss>0&&seconds<60)fuelConsumption=loss/seconds;else fuelConsumption=null;lastFuel=fuel;lastFuelTime=now;}else if(lastFuel==null){lastFuel=fuel;lastFuelTime=now;}}
        else{lastFuel=null;fuelConsumption=null;}
        copilotQueue.Silent=state.Radio==RadioState.Silent;copilotQueue.CriticalBreaksSilence=preferences.CopilotCriticalBreaksSilence;
        flightRecorder?.Observe(snapshot,preferences.CopilotRecordFlight);
    }
}
