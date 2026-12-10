using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private readonly WarThunderClient warThunder = new();
    private readonly DispatcherTimer warThunderTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer warThunderAnimation = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private CancellationTokenSource? warThunderCancellation;
    private bool warThunderEnabled, warThunderBusy;
    private long warThunderEpoch;
    private readonly Queue<DateTimeOffset> warThunderSampleTimes = [];
    private double warThunderLastReadMs;
    private double WarThunderPositionHz => warThunderSampleTimes.Count < 2 ? 0 : (warThunderSampleTimes.Count-1) / Math.Max(.001,(warThunderSampleTimes.Last()-warThunderSampleTimes.Peek()).TotalSeconds);
    private WarThunderSnapshot? warThunderSnapshot;
    private readonly WarThunderRepairTracker repairTracker=new();
    private bool warThunderTestDrive, warThunderKillPrimed;
    private string warThunderBoundMap = "", warThunderBoundVehicle = "", warThunderProfileNote = "";
    private int warThunderNearAlerts;
    private DateTimeOffset? warThunderDisconnectedSince;
    private long? warThunderRecoveryBaseline;
    private readonly Dictionary<string, WarThunderHudEvent> warThunderPendingHud = [];
    private readonly HashSet<string> warThunderSeenHud = [];
    private void InitializeWarThunder()
    {
        warThunderAnimation.Tick += (_, _) => RenderWarThunder();
        warThunderTimer.Tick += async (_, _) => await PollWarThunder();
        IsVisibleChanged += (_, _) => { if (!IsVisible && warThunderEnabled) radarWindow?.Hide(); else if (warThunderEnabled) RenderWarThunder(); };
    }
    private void EnsureRadarWindow()
    {
        if (radarWindow != null) return;
        var window = new RadarWindow(); nint tracked = 0;
        window.SourceInitialized += (_, _) => { tracked = new WindowInteropHelper(window).Handle; foreground?.Track(tracked); };
        window.Closed += (_, _) => foreground?.Untrack(tracked);
        window.PositionMoved += SaveRadarPosition;
        window.PositionEditFinished += () => SetRadarPositionEditing(false);
        radarWindow = window;
        radarWheel = new OverlayWheelHook(window, ZoomGhost);
    }
    private async Task StartWarThunder(bool testDrive = false, long? baselineDamageId = null)
    {
        StopRadarReplay(); radar.Clear(); warThunderSampleTimes.Clear(); warThunderLastReadMs = 0; warThunder.ResetSession(); warThunderKillPrimed = baselineDamageId.HasValue; warThunderRecoveryBaseline = baselineDamageId; warThunderDisconnectedSince = null; warThunderPendingHud.Clear(); warThunderSeenHud.Clear(); warThunderSnapshot = null; EnsureRadarWindow();
        ResetTeamStreakSession(); ResetPlayerStatsSession();
        ResetCopilotSession();
        ResetDogtagSession();ResetHudKillFeedback();
        warThunderUiRecords.Clear(); warThunderUiMapKey = "";
        radarWindow!.Surface.Live = null; radarWindow.Surface.Motion.Clear();
        warThunderTestDrive = testDrive; warThunderBoundMap = warThunderBoundVehicle = warThunderProfileNote = ""; warThunderNearAlerts = 0;
        warThunderEnabled = true; warThunderCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); ++warThunderEpoch;
        radarWindow!.Surface.LiveMode = true; radarWindow.Title = "HoverHub · 战雷 8111 实时自身数据";
        ApplyRadarVisuals(); WarThunderLiveButton.Content = "停止 8111 实时读取";
        ResetWarThunderChat();await PollWarThunder(); if (warThunderEnabled) warThunderTimer.Start();
    }
    private void StopWarThunder()
    {
        SuspendRunwayApproach();
        SuspendAircraftAttitude();
        StopWarThunderChat();StopAirRadar();StopRwr();
        CancelCopilotWork();
        ++warThunderEpoch; warThunderEnabled = false; warThunderTestDrive = false; warThunderTimer.Stop(); warThunderAnimation.Stop(); warThunderCancellation?.Cancel(); warThunderCancellation?.Dispose(); warThunderCancellation = null;
        FeedBehaviorTelemetry(null);SuspendMinimap();
        combatFeedbackWindow?.Hide();
        if (radarWindow != null) radarWindow.Surface.LiveMode = false;
        if (WarThunderLiveButton != null) WarThunderLiveButton.Content = "连接 8111 · 实时自身数据";
        UpdateWarThunderPanel();UpdateTacticalMaps();
    }
    private async Task PollWarThunder()
    {
        if (!warThunderEnabled || warThunderBusy || closing || warThunderCancellation == null) return;
        warThunderTimer.Interval = TimeSpan.FromMilliseconds(EffectiveLowPerformance ? 250 : 100);
        warThunderBusy = true; long epoch = warThunderEpoch; var ct = warThunderCancellation.Token;
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var snapshot = await warThunder.PollRealtimeAsync(ct);
            warThunderLastReadMs = watch.Elapsed.TotalMilliseconds;
            if (!warThunderEnabled || epoch != warThunderEpoch || closing) return;
            warThunderSampleTimes.Enqueue(DateTimeOffset.UtcNow); if (warThunderSampleTimes.Count > 32) warThunderSampleTimes.Dequeue();
            ApplyWarThunderSnapshot(snapshot);
            RecordUiCost(watch.Elapsed.TotalMilliseconds-warThunderLastReadMs);
        }
        catch (OperationCanceledException) { }
        finally { warThunderBusy = false; }
    }
    private void ApplyWarThunderSnapshot(WarThunderSnapshot snapshot)
    {
        var previous = warThunderSnapshot; warThunderSnapshot = snapshot;
        if(snapshot.Vehicle.Valid&&snapshot.Vehicle.Army is "air" or "tank")groundWheelContext=snapshot.Vehicle.Army=="tank";
        UpdateReturnNavigation(snapshot);
        UpdateRunwayApproach(snapshot);
        UpdateAircraftAttitude(snapshot);
        ProcessHudKillFeedback(snapshot);
        FeedBehaviorTelemetry(snapshot);
        bool repairCompleted=repairTracker.Observe(snapshot);
        if(repairCompleted && preferences.WarThunderRepairAlert&&!Volatile.Read(ref combatDead))
        {
            PublishFeedback("warthunder:repair","维修完成","可以继续行动。");
            if(!preferences.InformationQuiet&&(!preferences.CopilotEnabled||!preferences.CopilotGroundAlerts))System.Media.SystemSounds.Asterisk.Play();
        }
        ProcessDogtags(snapshot);
        ProcessCopilot(snapshot);
        ProcessGroundCopilot(snapshot,repairCompleted);
        ProcessTeamStreaks(snapshot); ProcessPlayerStats(snapshot);
            if (warThunderTestDrive)
            {
                bool valid = snapshot.Connected && snapshot.OwnPositionAvailable && snapshot.Vehicle.Valid && snapshot.MissionStatus == "running" && snapshot.Vehicle.Army == "tank";
                bool changed = warThunderBoundMap.Length > 0 && (snapshot.MapValid && snapshot.MapKey != warThunderBoundMap || snapshot.Vehicle.Valid && snapshot.Vehicle.Type != warThunderBoundVehicle);
                if (snapshot.MissionStatus.Length > 0 && snapshot.MissionStatus != "running") changed = true;
                if (snapshot.Connected) warThunderDisconnectedSince = null; else warThunderDisconnectedSince ??= DateTimeOffset.UtcNow;
                foreach (var record in snapshot.HudRecords.Where(x => x.Channel == "damage"))
                {
                    string key = record.Channel + ":" + record.Id + ":" + record.ServerTime;
                    if (warThunderSeenHud.Count < 10000 && warThunderSeenHud.Add(key) && warThunderKillPrimed && (!warThunderRecoveryBaseline.HasValue || record.Id > warThunderRecoveryBaseline) && warThunderPendingHud.Count < 256)
                        warThunderPendingHud.TryAdd(key,record);
                }
                if (previous?.Player is { } before && snapshot.Player is { } current && Math.Sqrt(Math.Pow(before.X-current.X,2)+Math.Pow(before.Y-current.Y,2)) > .08) changed = true;
                if (changed || warThunderDisconnectedSince is { } since && DateTimeOffset.UtcNow - since >= TimeSpan.FromSeconds(3))
                {
                    warThunderTestDrive = false; radar.Clear(); warThunderPendingHud.Clear(); warThunderProfileNote = changed ? "试驾已停用：地图、载具、任务或自身位置发生明确变化。" : "试驾已停用：8111 连续断连超过三秒。";
                }
                else if (!valid)
                {
                    if (radar.Connected)
                    {
                        radar.Apply(new(snapshot.Time,warThunderBoundMap,false,[],[]),RadarOptions);
                        radar.InvalidateStreak();
                        warThunder.ResetSession(); // Re-read after a possible server cursor reset; seen IDs prevent historical replay.
                    }
                    warThunderProfileNote = "数据暂不可用，画面已冻结；同一试驾恢复后继续，不把缺失帧当成目标消失。";
                }
                else
                {
                    bool recovering = warThunderRecoveryBaseline.HasValue && warThunderBoundMap.Length == 0;
                    warThunderProfileNote = "";
                    warThunderBoundMap = snapshot.MapKey; warThunderBoundVehicle = snapshot.Vehicle.Type;
                    var targets = WarThunderClient.ConfirmedTestDriveTargets(snapshot);
                    var kills = warThunderKillPrimed ? warThunderPendingHud.Values.Select(x => WarThunderClient.ParseConfirmedChinesePlayerKill(x,preferences.WarThunderPlayerName)).OfType<RadarKill>().ToArray() : [];
                    warThunderKillPrimed = true; warThunderPendingHud.Clear();
                    var events = radar.Apply(new(snapshot.Time,snapshot.MapKey,true,targets,kills,false,snapshot.Player!.X*2-1,snapshot.Player.Y*2-1,preferences.RadarMapRadius*2),RadarOptions);
                    ObserveRadarMovement(snapshot);
                    radarFrameTime = snapshot.Time;
                    foreach (var item in events.Where(x => x.Kind == "kill"))
                    {
                        string sound = radar.Streak >= 2 ? preferences.RadarStreakSound : preferences.RadarKillSound;
                        if (!recovering && !preferences.InformationQuiet && sound.Length > 0 && System.IO.File.Exists(sound) && snapshot.Time - radarSoundTime > TimeSpan.FromSeconds(1))
                        { radarSoundTime = snapshot.Time; radarAudio.Stop(); radarAudio.Open(new Uri(sound)); radarAudio.Volume = preferences.RadarVolume / 100; radarAudio.Play(); }
                    }
                    foreach (var item in events.Where(x => x.Kind == "near"))
                    {
                        warThunderNearAlerts++;
                        PublishInformation("radar-trial", "radar:test-drive", "试驾：已显示目标进入相对近距范围", "仅当前核对的红色地图标记 · 相对雷达半径，不是精确米数。", new("basic",3));
                    }
                }
            }
            RenderWarThunder(); UpdateWarThunderPanel();
            RadarDiagnosticText.Text = DescribeWarThunder(snapshot,warThunderTestDrive) + "\n" + (warThunderTestDrive ? "当前试驾红色地面标记已核对：内收水波／Ghost／相对近距启用；无稳定 ID，仅保守空间关联。" : warThunderProfileNote) + "\n本人击杀：" + (preferences.WarThunderPlayerName.Length > 0 ? preferences.WarThunderPlayerName + " · 中文战报完整昵称过滤" : "尚未配置确认昵称");
    }
    private void ObserveRadarMovement(WarThunderSnapshot snapshot)
    {
        if (radarWindow == null) return;
        var motion = radarWindow.Surface.Motion; var now = DateTimeOffset.UtcNow;
        double milliseconds = radarFrameTime == default ? 100 : Math.Clamp((snapshot.Time-radarFrameTime).TotalMilliseconds,50,180);
        bool animate = HudMotion;
        if (snapshot.Player is { } player) motion.Observe("$player",player.X*2-1,player.Y*2-1,now,milliseconds,animate);
        foreach (var contact in radar.Contacts) motion.Observe(contact.Key,contact.X,contact.Y,now,milliseconds,animate && contact.Lost == null);
        motion.Retain(radar.Contacts.Select(x => x.Key).Append("$player"));
    }
    private static string DescribeWarThunder(WarThunderSnapshot snapshot, bool trial = false)
    {
        string own = snapshot.Vehicle.Valid ? "自身载具：可用 · " + snapshot.Vehicle.Type.Replace("tankModels/", "") : "自身载具：当前不可用";
        return own + $"\n自身地图位置：{(snapshot.OwnPositionAvailable ? "可用" : "不可用")} · 接口对象 {snapshot.Objects.Length} 个\nstate：{(snapshot.StateValid ? "有效（独立于 indicators）" : "无效")} · 任务 {snapshot.MissionStatus}\nHUD 消息 {snapshot.HudEvents}／伤害消息 {snapshot.DamageEvents}（不等于本人击杀）" + (trial ? "\n当前试驾标记已核对；本人击杀取决于确认昵称与已验证中文事件。" : "\n敌方／可见性／稳定 ID 未验证：真实 Ghost、近距和击杀计数暂不启用。");
    }
    private void RenderWarThunder()
    {
        if (!warThunderEnabled || radarWindow == null) { warThunderAnimation.Stop(); return; }
        if (!HudMotion) radarWindow.Surface.Motion.Clear();
        radarWindow.Surface.Live = warThunderSnapshot; radarWindow.Surface.LiveMode = true;
        radarWindow.Surface.MapRadius = preferences.RadarMapRadius;
        radarWindow.Surface.TestDriveTargets = warThunderTestDrive; radarWindow.Surface.Model = radar; radarWindow.Surface.Options = RadarOptions;
        radarWindow.Surface.Now = radar.Connected ? DateTimeOffset.UtcNow : radarFrameTime; radarWindow.Surface.Animate = HudMotion;
        if (radarPositionEditing) { warThunderAnimation.Stop(); return; }
        if (!IsVisible || editingLayout || preferences.Module!="warthunder" || !preferences.RadarOwnOverlay && !visualGhostSettings.Enabled) { warThunderAnimation.Stop(); radarWindow.Hide(); return; }
        if (!radarWindow.IsVisible) radarWindow.Show();
        bool animate = warThunderTestDrive && radar.Connected && HudMotion && (radarWindow.Surface.Motion.Active(DateTimeOffset.UtcNow) || radar.Contacts.Any(x => x.Lost != null || DateTimeOffset.UtcNow - x.FirstSeen < TimeSpan.FromMilliseconds(450)));
        if (animate) warThunderAnimation.Start(); else warThunderAnimation.Stop();
        radarWindow.Surface.InvalidateVisual();
    }
    private async void WarThunderLiveClick(object sender, RoutedEventArgs e)
    {
        await ExecuteAsync("radar.live", new { value = warThunderEnabled ? "off" : "on" });
    }
    private async void WarThunderTestDriveClick(object sender, RoutedEventArgs e)
    { await ExecuteAsync("radar.live", new { value = "on", profile = "test-drive" }); }
    private void RegisterWarThunderCommands()
    {
        router.Register("radar.live", "8111 实时模式：profile own 或当前已核对的 test-drive", async (r, ct) =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 为 on/off。");
            string profile = r.String("profile") ?? "own";
            if (profile is not ("own" or "test-drive")) return CommandResult.Fail(r,"invalid_arguments","profile 为 own/test-drive。");
            long? baseline = null;
            if (r.String("baselineDamageId") is string baselineText)
            {
                if (profile != "test-drive" || !long.TryParse(baselineText,out long value) || value < 0) return CommandResult.Fail(r,"invalid_arguments","baselineDamageId 仅用于当前试驾事件恢复，应为非负整数。");
                baseline = value;
            }
            string? player = r.String("player");
            if (player != null && (player.Length > 160 || player.Any(char.IsControl))) return CommandResult.Fail(r,"invalid_arguments","player 应为不超过 160 字符的完整昵称。");
            return await Dispatcher.InvokeAsync(async () =>
            {
                bool nameChanged = player != null && player != preferences.WarThunderPlayerName;
                if (player != null) { preferences.WarThunderPlayerName = WarThunderClient.NormalizeHudText(player).Trim(); preferences.Save(); }
                if (r.String("value") == "on") { if (!warThunderEnabled || nameChanged || baseline.HasValue || warThunderTestDrive != (profile == "test-drive")) await StartWarThunder(profile == "test-drive", baseline); }
                else StopRadarReplay();
                return CommandResult.Ok(r, warThunderEnabled ? "8111 实时自身数据已启动。" : "8111 实时读取已停止。", new { enabled = warThunderEnabled, testDrive = warThunderTestDrive, snapshot = warThunderSnapshot });
            }).Task.Unwrap();
        });
    }
}
