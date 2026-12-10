using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly CopilotEvents copilotEvents=new();
    private readonly CopilotQueue copilotQueue=new();
    private readonly CopilotBudget copilotBudget=new();
    private readonly DispatcherTimer copilotTimer=new() { Interval=TimeSpan.FromMilliseconds(200) };
    private ICopilotSecrets copilotSecrets=new MemoryCopilotSecrets();
    private ICopilotSpeech copilotSpeech=new SilentCopilotSpeech();
    private ILLMProvider? copilotProviderOverride = null;
    private CancellationTokenSource? copilotCloudCancellation,copilotSpeechCancellation,copilotMicRelease;
    private Task? copilotSpeechTask;
    private CopilotCue? copilotSpeaking;
    private CopilotSettingsWindow? copilotSettings;
    private bool copilotListening,copilotWasGame;
    private string copilotState="local",copilotCaption="";
    private string copilotSpeechError="";
    private DateTimeOffset copilotCaptionUntil,copilotPendingReviewUntil;
    private long copilotEpoch;
    private double copilotLatencyMs,copilotTtsWaitMs;
    private void InitializeCopilot()
    {
        if(preferences.CopilotProvider?.Valid!=true) preferences.CopilotProvider=new();
        if(preferences.CopilotTier is not ("local" or "commentary" or "chat")) preferences.CopilotTier="local";
        if(preferences.CopilotActivity is not ("quiet" or "natural" or "active")) preferences.CopilotActivity="natural";
        if(preferences.CopilotResetRule is not ("session" or "death" or "window" or "manual")) preferences.CopilotResetRule="session";
        preferences.CopilotVolume=Math.Clamp(preferences.CopilotVolume,0,100);
        preferences.CopilotWindowSeconds=Math.Clamp(preferences.CopilotWindowSeconds,10,300);
        if(FileLog.TestDirectoryOverride==null) { copilotSecrets=new CopilotSecrets(); copilotSpeech=new CopilotSpeech(); }
        copilotBudget.Restore(preferences.CopilotBudgetDay,preferences.CopilotReservedTokens);
        copilotTimer.Tick+=(_,_)=>TickCopilot();
        if(preferences.CopilotEnabled) copilotTimer.Start();
        UpdateCopilotControls();
    }
    private void ResetCopilotSession()
    { Interlocked.Increment(ref combatSortieReset);CancelCopilotWork(); copilotEvents.Reset();Volatile.Write(ref confirmedVoiceKills,0);Volatile.Write(ref confirmedVoiceKillsKnown,false); UpdateCopilotControls(); }
    private void CancelCopilotWork()
    {
        copilotEpoch++; copilotCloudCancellation?.Cancel(); copilotSpeechCancellation?.Cancel(); copilotMicRelease?.Cancel();
        copilotQueue.Clear(); copilotPendingReviewUntil=DateTimeOffset.MinValue; copilotCaption=""; copilotCaptionUntil=DateTimeOffset.MinValue;
        groundCopilot.Reset();
    }
    private void ProcessCopilot(WarThunderSnapshot snapshot)
    {
        copilotEvents.ResetRule=preferences.CopilotResetRule; copilotEvents.WindowSeconds=preferences.CopilotWindowSeconds;
        var cue=copilotEvents.Apply(snapshot,preferences.WarThunderPlayerName,DateTimeOffset.UtcNow);
        Volatile.Write(ref confirmedVoiceKills,copilotEvents.Count);
        Volatile.Write(ref confirmedVoiceKillsKnown,copilotEvents.CountKnown);
        if(cue!=null&&!Volatile.Read(ref combatDead))
        {
            voiceEvents.Publish("OnKillConfirmed",DateTimeOffset.UtcNow);
            if(!preferences.CopilotEnabled)return;
            QueueCombatAudio(combatAccolades.LastFeedback, "kill-event:"+copilotEvents.Revision);
            if(preferences.CopilotTier!="local" && copilotEvents.Count%3==0) copilotPendingReviewUntil=DateTimeOffset.UtcNow.AddSeconds(12);
        }
        if(cue!=null||UiDue("copilot-controls",250,500))UpdateCopilotControls();
    }
    private bool CopilotGameForeground()
    {
        try { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out uint pid); using var p=Process.GetProcessById((int)pid); return p.ProcessName.Equals("aces",StringComparison.OrdinalIgnoreCase); }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return true; }
    }
    private void TickCopilot()
    {
        if(closing || !preferences.CopilotEnabled) return;
        var now=DateTimeOffset.UtcNow; bool game=CopilotGameForeground();
        bool driving=warThunderEnabled&&CopilotDrivingEvidence.Available(warThunderSnapshot,now);
        if(!driving){copilotPendingReviewUntil=default;copilotQueue.CancelAutomaticPending();if(copilotSpeaking is{PlayerRequest:false} automatic&&!automatic.Channel.StartsWith("notification:",StringComparison.Ordinal))copilotSpeechCancellation?.Cancel();}
        if(!CombatCallsAllowed)SuppressCombatCalls();
        bool live=driving&&!Volatile.Read(ref combatDead)&&behaviorSnapshot?.Bool("telemetry.valid")==true && now-behaviorSnapshot.Time<TimeSpan.FromSeconds(2);
        var mapInput=Volatile.Read(ref behaviorInput);bool mapValid=!Volatile.Read(ref combatDead)&&mapInput.Connected&&mapInput.Telemetry is{OwnPositionAvailable:true,RunwayBounds.Valid:true} ms&&now-ms.Time<TimeSpan.FromSeconds(1.5);bool engaging=CombatCallsAllowed&&behaviorSnapshot?.Bool("combat.engaging")==true;bool groundLive=GroundReading.Read(warThunderSnapshot,now,Volatile.Read(ref combatDead)).Valid;copilotQueue.Prune(now,live,engaging,mapValid,groundLive);
        if(copilotSpeaking is{RequiresGroundTelemetry:true}&&!groundLive)copilotSpeechCancellation?.Cancel();
        if(!preferences.CopilotGroundAlerts||!groundLive)
        {CancelGroundCalls();if(copilotSpeaking?.Channel.StartsWith("ground:",StringComparison.Ordinal)==true)copilotSpeechCancellation?.Cancel();}
        if(engaging&&copilotSpeaking is{Contextual:true})copilotSpeechCancellation?.Cancel();
        if(Volatile.Read(ref behaviorSensed)?.Phase==FlightPhase.Ground&&copilotSpeaking is{Contextual:true})copilotSpeechCancellation?.Cancel();
        if(Volatile.Read(ref voiceSessionEnded)&&copilotSpeaking is{PlayerRequest:false})copilotSpeechCancellation?.Cancel();
        if(copilotSpeaking is{} playing && (playing.Expires<=now || copilotQueue.IsCancelled(playing.Id) || playing.RequiresTelemetry&&!live || playing.RequiresMap&&!mapValid || !playing.PlayerRequest&&voiceInteraction.Current.Radio==RadioState.Silent&&!(playing.Critical&&preferences.CopilotCriticalBreaksSilence) || copilotQueue.HighestPriority is int priority&&CopilotQueue.ShouldPreempt(playing,priority)))copilotSpeechCancellation?.Cancel();
        if(Volatile.Read(ref combatDead)&&copilotSpeaking is{PlayerRequest:false})copilotSpeechCancellation?.Cancel();
        bool ptt=preferences.CopilotMicEnabled && game && (CopilotKeyDown(0x11)&0x8000)!=0 && (CopilotKeyDown(0x12)&0x8000)!=0 && (CopilotKeyDown(0x56)&0x8000)!=0;
        if(ptt && !copilotListening) _=BeginCopilotPtt();
        if(!ptt && copilotGlobalPtt) copilotMicRelease?.Cancel();
        bool passive=!game || availableUntil>now;
        if(copilotWasGame && !game && copilotSettings?.IsVisible!=true) { copilotCloudCancellation?.Cancel(); }
        copilotWasGame=game;
        if(copilotCaption.Length>0 && now>=copilotCaptionUntil) { copilotCaption=""; UpdateWarThunderPanel(); }
        if(preferences.CopilotMuted || preferences.InformationQuiet || copilotListening)
        { copilotSpeechCancellation?.Cancel(); return; }
        if(copilotSpeechTask is not { IsCompleted: false })
        {
            var cue=copilotQueue.Take(now,passive,copilotListening,preferences.CopilotActivity,Volatile.Read(ref combatDead));
            if(cue!=null) copilotSpeechTask=SpeakCopilot(cue);
        }
        if(passive && copilotQueue.Count==0 && copilotSpeechTask is not { IsCompleted:false } && copilotPendingReviewUntil>now)
        { copilotPendingReviewUntil=DateTimeOffset.MinValue; _=AskCopilot("点评刚才的表现",true); }
    }
    private async Task SpeakCopilot(CopilotCue cue)
    {
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        copilotSpeechCancellation=cancel; copilotSpeaking=cue;
        copilotTtsWaitMs=Math.Max(0,(DateTimeOffset.UtcNow-(cue.Expires-TimeSpan.FromSeconds(cue.Priority==100 ? 8 : 12))).TotalMilliseconds);
        copilotCaption=cue.Caption??cue.Text; copilotCaptionUntil=cue.PlayerRequest?cue.Expires:DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(preferences.HudFeedbackSeconds,.4,3)); CopilotSubtitleText.Text=copilotCaption;
        if(!cue.PlayerRequest&&!cue.Channel.StartsWith("notification:",StringComparison.Ordinal)&&!cue.Channel.StartsWith("aircraft",StringComparison.Ordinal)&&cue.Channel!="kill")PublishFeedback(cue.Channel,cue.Text);
        UpdateWarThunderPanel();
        bool completed=false;
        try
        {
            if(cue.EffectPath!=null)
            {
                try{await PlayRecordedCue(cue with{AudioPath=cue.EffectPath,EffectPath=null,AudioVolume=CombatAudio.EffectVolume},cancel.Token);}
                catch(Exception ex)when(ex is System.IO.IOException or System.IO.InvalidDataException or ArgumentException or TimeoutException or NotSupportedException){combatAudioError=ex.Message;FileLog.Write("combat-audio",ex.Message);}
            }
            if(cue.SuppressSpeech){completed=true;return;}
            bool recorded;
            try{recorded=await PlayRecordedCue(cue,cancel.Token);}
            catch(Exception ex)when((preferences.CopilotAudioMode=="recordings-first"||cue.AllowSystemFallback)&&ex is System.IO.IOException or System.IO.InvalidDataException or TimeoutException or NotSupportedException or System.Runtime.InteropServices.COMException)
            {copilotRecordingError=ex.Message;FileLog.Write("copilot-recording",ex.Message);recorded=false;}
            if(!recorded)
            {
                if(preferences.CopilotAudioMode=="recordings-only"&&FileLog.TestDirectoryOverride==null&&!cue.AllowSystemFallback){copilotState="recording_unavailable";copilotSpeechError="当前文本没有匹配录音，严格录音模式仅显示文字。";return;}
                copilotPlaybackBackend="windows-tts";if(copilotSpeech is ICopilotVoiceOptions options)options.Configure(preferences.CopilotSystemVoice,cue.Priority>=80?Math.Max(1,preferences.CopilotSpeechRate):preferences.CopilotSpeechRate);
                if(copilotSpeech is ILocalCommandSpeech localized)await localized.SpeakLocalizedAsync(cue.Text,cue.Locale,preferences.CopilotVolume,cancel.Token);else await copilotSpeech.SpeakAsync(cue.Text,preferences.CopilotVolume,cancel.Token);
            }
            completed=!cancel.IsCancellationRequested;if(completed){lastVoiceCue=cue;if(preferences.CopilotRecordFlight)flightRecorder?.Mark("voice",cue.Channel,DateTimeOffset.UtcNow);}
        }
        catch(OperationCanceledException) { }
        catch(Exception ex) when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException or PlatformNotSupportedException or ArgumentException or NotSupportedException or System.IO.IOException or TimeoutException)
        { copilotState="tts_unavailable";copilotSpeechError=ex.GetType().Name+": "+ex.Message;FileLog.Write("copilot-tts",copilotSpeechError); }
        finally
        {
            copilotQueue.Complete(cue.Id,completed);
            if(completed){copilotSpeechError="";copilotState="voice_ready";}
            if(ReferenceEquals(copilotSpeechCancellation,cancel)) { copilotSpeechCancellation=null; copilotSpeaking=null; }
            UpdateCopilotControls();
        }
    }
    private string CopilotLocalAnswer(string request)
    {
        var context=copilotEvents.Context(DateTimeOffset.UtcNow);
        if(request.Contains("连杀")) return context.Streak is int streak ? $"当前已确认连杀数为{streak}。" : "连杀起点未确认；可以手动重置起点。";
        return context.Facts.First(x=>x.Id=="recent_kills").Text+context.Facts.First(x=>x.Id=="connection_kills").Text;
    }
    private string SanitizeCopilotQuestion(string request)
    {
        request=new string(request.Where(c=>!char.IsControl(c)).Take(300).ToArray());
        foreach(string name in (dogtagJournal?.Recent.Select(x=>x.Victim)??[]).Append(preferences.WarThunderPlayerName).Where(x=>x.Length>0).Distinct()) request=request.Replace(name,"玩家",StringComparison.Ordinal);
        string? secret=copilotSecrets.Read(); if(!string.IsNullOrEmpty(secret)) request=request.Replace(secret,"[已移除]",StringComparison.Ordinal);
        return request;
    }
    private async Task AskCopilot(string request,bool passive=false)
    {
        if(!preferences.CopilotEnabled) { copilotState="disabled"; UpdateCopilotControls(); return; }
        string sanitized=SanitizeCopilotQuestion(request);
        string fallback=CopilotLocalAnswer(sanitized);
        void Local(string reason)
        {
            copilotState=reason; copilotCaption=fallback; copilotCaptionUntil=DateTimeOffset.UtcNow.AddSeconds(12); CopilotSubtitleText.Text=fallback; UpdateWarThunderPanel();
            if(!preferences.CopilotMuted && !preferences.InformationQuiet) copilotQueue.Submit(new("answer:"+Guid.NewGuid(),"answer",fallback,passive?50:70,copilotCaptionUntil){PlayerRequest=!passive}); UpdateCopilotControls();
        }
        if(preferences.CopilotTier=="local" || !preferences.CopilotCloudConsent) { Local("local"); return; }
        if(!passive && preferences.CopilotTier!="chat" && !sanitized.Contains("总结") && !sanitized.Contains("点评") && !sanitized.Contains("发生")) { Local("chat_disabled"); return; }
        if(copilotSecrets.Read()==null && copilotProviderOverride==null) { Local("missing_key"); return; }
        var options=preferences.CopilotProvider; var context=copilotEvents.Context(DateTimeOffset.UtcNow,sanitized);
        int reservation=Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(context,Wire.Json))+options.MaxTokens+4096;
        if(!copilotBudget.Reserve(DateTimeOffset.UtcNow,reservation,options)) { Local("budget_or_rate_limit"); return; }
        preferences.CopilotBudgetDay=copilotBudget.Day; preferences.CopilotReservedTokens=copilotBudget.ReservedTokens; QueueInformationSave();
        copilotCloudCancellation?.Cancel(); using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); copilotCloudCancellation=cancel;
        long revision=copilotEvents.Revision,epoch=copilotEpoch;
        copilotState="requesting"; UpdateCopilotControls();
        try
        {
            using var provider=new DeepSeekCopilotProvider(options,()=>copilotSecrets.Read());
            ILLMProvider active=copilotProviderOverride??provider;
            var result=await Task.Run(()=>active.CompleteAsync(context,cancel.Token),cancel.Token);
            if(cancel.IsCancellationRequested || epoch!=copilotEpoch || !preferences.CopilotEnabled) return;
            copilotLatencyMs=result.LatencyMs;
            if(revision!=copilotEvents.Revision) { copilotState="stale_discarded"; return; }
            if(result.Reply==null) { Local(result.State); return; }
            var checkedReply=DeepSeekCopilotProvider.ParseReply(JsonSerializer.Serialize(new { intent=result.Reply.Intent,text=result.Reply.Text,mood=result.Reply.Mood,needs_speech=result.Reply.NeedsSpeech,fact_ids=result.Reply.FactIds }),context);
            if(checkedReply==null) { Local("rejected_response"); return; }
            if(checkedReply.FactIds.Length==0 && (sanitized.Contains("总结") || sanitized.Contains("发生") || sanitized.Contains("点评"))) checkedReply=checkedReply with { FactIds=["recent_kills"] };
            copilotState="ok";
            string text=DeepSeekCopilotProvider.Render(checkedReply,context);
            copilotCaption=text; copilotCaptionUntil=DateTimeOffset.UtcNow.AddSeconds(12); CopilotSubtitleText.Text=text; UpdateWarThunderPanel();
            if(checkedReply.NeedsSpeech) copilotQueue.Submit(new("model:"+Guid.NewGuid(),passive?"review":"answer",text,passive?50:70,copilotCaptionUntil){PlayerRequest=!passive});
        }
        catch(OperationCanceledException) { copilotState="cancelled"; }
        catch(Exception ex) when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { Local("unavailable"); }
        finally { if(ReferenceEquals(copilotCloudCancellation,cancel)) copilotCloudCancellation=null; UpdateCopilotControls(); }
    }
    private string CopilotStateLabel=>copilotState switch
    {
        "local"=>"本地模板", "disabled"=>"已关闭", "requesting"=>"云端处理中", "ok"=>"回复已校验",
        "missing_key"=>"未配置Key，使用本地总结", "invalid_key"=>"Key无效，使用本地总结", "insufficient_balance"=>"余额不足，使用本地总结",
        "rate_limited"=>"服务限流，使用本地总结", "budget_or_rate_limit"=>"达到预算或频率上限，使用本地总结",
        "rejected_response"=>"回复超出事实范围，使用本地总结", "stale_discarded"=>"战况已更新，旧回复已丢弃",
        "tts_unavailable"=>"语音播放失败："+copilotSpeechError,"voice_ready"=>"播报正常","recording_unavailable"=>"严格录音模式：当前内容仅显示字幕", "recognition_unavailable"=>"本地语音识别不可用，请用文本问答",
        "listening_local"=>"正在本地听写，松开快捷键提交", "chat_disabled"=>"问答模式未开启，使用本地总结",
        "timeout" or "unavailable" or "http_error" or "access_denied"=>"云端暂不可用，使用本地总结", "cancelled"=>"请求已取消", _=>copilotState
    };
    private void UpdateCopilotControls()
    {
        if(CopilotStatusText==null) return;
        CopilotEnableButton.Content=preferences.CopilotEnabled ? "关闭僚机" : "开启本地僚机";
        CopilotMuteButton.Content=preferences.CopilotMuted ? "取消静音" : "一键静音";
        CopilotStatusText.Text=(preferences.CopilotEnabled ? "已开启" : "已关闭")+$" · 本次连接记录 {copilotEvents.Count} · 连杀 "+(copilotEvents.StreakKnown?copilotEvents.Streak.ToString():"起点未确认")+"\n"+CopilotStateLabel+$" · 云端 {copilotLatencyMs:F0}ms · 今日预留 {copilotBudget.ReservedTokens}/{preferences.CopilotProvider.DailyTokenLimit} tokens";
        copilotSettings?.RefreshStatus(CopilotStatusText.Text);
    }
    private void CopilotEnableClick(object sender,RoutedEventArgs e)
    {
        preferences.CopilotEnabled=!preferences.CopilotEnabled; ResetCopilotSession();
        if(preferences.CopilotEnabled) copilotTimer.Start(); else{copilotTimer.Stop();Volatile.Write(ref behaviorEnabled,false);behaviorRuntime?.Pause();} preferences.Save();RefreshCommandWheelInput(); UpdateWarThunderPanel(); UpdateCopilotControls();
    }
    private void CopilotMuteClick(object sender,RoutedEventArgs e)
    { preferences.CopilotMuted=!preferences.CopilotMuted; CancelCopilotWork(); preferences.Save(); UpdateCopilotControls(); UpdateWarThunderPanel(); }
    private void CopilotSummaryClick(object sender,RoutedEventArgs e)=>_=AskCopilot("最近60秒总结");
    private void CopilotResetClick(object sender,RoutedEventArgs e) { copilotEvents.ResetStreak(); UpdateCopilotControls(); }
    private void CopilotReplayClick(object sender,RoutedEventArgs e)
    {
        if(!preferences.CopilotEnabled) { copilotState="请先开启本地僚机"; UpdateCopilotControls(); return; }
        var replay=new CopilotEvents(); var now=DateTimeOffset.UtcNow;
        WarThunderSnapshot Frame(WarThunderHudEvent[] events)=>new(now,new(true,"simulation","tank",0,0,0,0,0),null,[],"simulation",true,false,"running",0,0,[new("hudmsg","available",[])],events);
        replay.Apply(Frame([]),"模拟玩家",now); CopilotCue? latest=null;
        for(int i=1;i<=10;i++) latest=replay.Apply(Frame([new("damage",i,i,"模拟玩家 (模拟载具) 击毁了 模拟靶车")]),"模拟玩家",now);
        if(latest!=null) copilotQueue.Submit(latest with { Id="simulation:"+Guid.NewGuid(),Channel="simulation",Text="模拟播报。"+latest.Text,Priority=80,Expires=now.AddSeconds(12) });
    }
    private void CopilotSpeechTestClick(object sender,RoutedEventArgs e)
    { QueueCopilotSpeechTest(); }
    private void QueueCopilotSpeechTest()
    {if(!preferences.CopilotEnabled)return;var cue=voiceBank.Create("session.ready",preferences.CopilotVoiceLocale,DateTimeOffset.UtcNow,true)!;copilotQueue.Submit(cue with{Channel="speech-test",RequiresTelemetry=false,Caption="语音测试 · "+cue.Text});}
    private bool copilotGlobalPtt;
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetAsyncKeyState")] private static extern short CopilotKeyDown(int key);
    private async Task BeginCopilotPtt(bool global=true)
    {
        if(!preferences.CopilotEnabled || !preferences.CopilotMicEnabled || copilotListening || FileLog.TestDirectoryOverride!=null) return;
        if(copilotSpeaking is{Critical:true,Interruptible:false})return;
        copilotListening=true; copilotGlobalPtt=global; copilotSpeechCancellation?.Cancel();
        using var release=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); release.CancelAfter(TimeSpan.FromSeconds(30)); copilotMicRelease=release;
        long epoch=copilotEpoch;
        copilotState="listening_local"; UpdateCopilotControls();
        try
        {
            if(copilotSpeechTask is{IsCompleted:false})await copilotSpeechTask.WaitAsync(lifetime.Token);
            if(copilotSpeech is not ILocalCommandSpeech local){copilotState="当前语音服务不支持本地指令置信度，请用文本指令";return;}
            var transcript=await local.ListenCommandAsync(preferences.CopilotVoiceLocale,release.Token);
            if(!closing && epoch==copilotEpoch && preferences.CopilotEnabled && transcript.Text.Length>0)ExecuteLocalVoice(transcript.Text,transcript.Confidence);
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException or OperationCanceledException or NotSupportedException) { copilotState="recognition_unavailable"; }
        finally { copilotListening=false; copilotGlobalPtt=false; if(ReferenceEquals(copilotMicRelease,release)) copilotMicRelease=null; UpdateCopilotControls(); }
    }
    private void CopilotSettingsClick(object sender,RoutedEventArgs e)
    {
        if(copilotSettings!=null) { copilotSettings.Activate(); return; }
        var window=new CopilotSettingsWindow(preferences,copilotSecrets,changed=>
        {
            if(changed) { ResetCopilotSession(); ResetDogtagSession(); DogtagPlayerInput.Text=preferences.WarThunderPlayerName; }
            CancelCopilotWork(); preferences.Save(); UpdateCopilotControls();
        },text=>AskCopilot(text));
        copilotSettings=window; nint tracked=0;
        window.Opacity=1;
        window.SourceInitialized+=(_,_)=> { tracked=new System.Windows.Interop.WindowInteropHelper(window).Handle; foreground?.Track(tracked); foreground?.AllowActivation(tracked,true); };
        window.Closed+=(_,_)=> { foreground?.Untrack(tracked); copilotSettings=null; };
        window.Show();
    }
    private void CleanupCopilot()
    { DisposeCommandWheel();copilotTimer.Stop(); CancelCopilotWork();combatFeedbackWindow?.Close(); copilotSettings?.Close();if(flightRecorder!=null)_=flightRecorder.DisposeAsync(); }
    private void RegisterCopilotCommands()
    {
        router.Register("copilot.voice.test","测试当前语言的本地语音",(r,ct)=>OnUi(r,()=>{QueueCopilotSpeechTest();return CommandResult.Ok(r,"语音测试已提交");},ct));
        router.Register("copilot.status","僚机诊断（不包含密钥或问题文本）",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"僚机状态",new { enabled=preferences.CopilotEnabled,muted=preferences.CopilotMuted,volume=preferences.CopilotVolume,quiet=preferences.InformationQuiet,locale=preferences.CopilotVoiceLocale,ttsError=copilotSpeechError,tier=preferences.CopilotTier,state=copilotState,count=copilotEvents.Count,streakKnown=copilotEvents.StreakKnown,queued=copilotQueue.Count,dropped=copilotQueue.Dropped,duplicates=copilotEvents.Duplicates,latencyMs=copilotLatencyMs,ttsWaitMs=copilotTtsWaitMs,budget=copilotBudget.ReservedTokens,listening=copilotListening }),ct));
    }
}
