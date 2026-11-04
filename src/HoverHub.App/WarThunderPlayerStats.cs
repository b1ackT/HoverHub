using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private sealed class PlayerStatsOptions
    {
        public bool AutoLookup { get; set; }
        public bool ShowInCapsule { get; set; }=true;
        public bool Direct { get; set; }
        public string Mode { get; set; }="r";
        public int CaptionSeconds { get; set; }=60;
    }
    private readonly WarThunderKillerTracker playerStatsTracker=new();
    private PlayerStatsOptions playerStatsOptions=new();
    private ThunderSkillClient playerStatsClient=new();
    private WarThunderKiller? playerStatsKiller;
    private WarThunderPlayerStatsResult? playerStatsResult;
    private CancellationTokenSource? playerStatsRequest;
    private long playerStatsEpoch;
    private DateTimeOffset playerStatsCaptionUntil;
    private string playerStatsState="waiting_death",playerStatsTarget="",playerStatsMap="",playerStatsOwnName="";
    private readonly TextBlock playerStatsStatus=new() { TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,5,0,6) };
    private readonly TextBlock playerStatsDetails=new() { TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,4,0,6) };
    private readonly Button playerStatsQueryButton=new() { Content="一键查最近击杀者战绩",Margin=new Thickness(0,0,4,6) };
    private readonly HashSet<Window> playerStatsInputWindows=[];
    private string PlayerStatsSettingsPath=>Path.Combine(FileLog.DirectoryPath,"player-stats-settings.json");
    private string PlayerStatsCapsuleCaption
    {
        get
        {
            if(!playerStatsOptions.ShowInCapsule || DateTimeOffset.UtcNow>=playerStatsCaptionUntil) return "";
            if(playerStatsResult?.Stats is { } stats) return (playerStatsKiller!=null && playerStatsTarget==WarThunderPlayerIdentity.LookupName(playerStatsKiller.Name)?"对手":"战绩")+"存档 WR "+StatsNumber(stats.WinRate)+(stats.WinRate.HasValue?"%":"")+" · KD "+StatsNumber(stats.KillDeath);
            return playerStatsState=="loading" ? "战绩查询中" : playerStatsState is "blocked_or_private" or "not_found" or "unavailable" or "identity_mismatch" or "timeout" ? "对手战绩暂不可用" : playerStatsKiller!=null ? "击杀者已识别 · 战绩待查" : "";
        }
    }
    private string PlayerStatsCapsuleToolTip=>playerStatsDetails.Text;
    private static string StatsNumber(double? value)=>value?.ToString("0.##",CultureInfo.InvariantCulture)??"—";
    private static string PlayerStatsModeLabel(string mode)=>mode switch { "a"=>"街机", "s"=>"全真",_=>"历史" };
    private void InitializePlayerStats()
    {
        try
        {
            if(File.Exists(PlayerStatsSettingsPath) && new FileInfo(PlayerStatsSettingsPath).Length<=16384)
                playerStatsOptions=JsonSerializer.Deserialize<PlayerStatsOptions>(File.ReadAllText(PlayerStatsSettingsPath))??new();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) { }
        if(playerStatsOptions.Mode is not ("r" or "a" or "s")) playerStatsOptions.Mode="r";
        playerStatsOptions.CaptionSeconds=Math.Clamp(playerStatsOptions.CaptionSeconds,10,300);
        playerStatsClient.Dispose(); playerStatsClient=new(playerStatsOptions.Direct);
        var body=new StackPanel { Margin=new Thickness(0,8,0,0) };
        var automatic=new CheckBox { Content="本人被击毁后自动查询公开战绩（会发送击杀者昵称）",IsChecked=playerStatsOptions.AutoLookup,Margin=new Thickness(0,0,0,6) };
        automatic.Checked+=(_,_)=> { playerStatsOptions.AutoLookup=true; SavePlayerStatsOptions(); };
        automatic.Unchecked+=(_,_)=> { playerStatsOptions.AutoLookup=false; SavePlayerStatsOptions(); };
        body.Children.Add(automatic);
        var capsule=new CheckBox { Content="在胶囊数据区显示战绩摘要",IsChecked=playerStatsOptions.ShowInCapsule,Margin=new Thickness(0,0,0,6) };
        capsule.Checked+=(_,_)=> { playerStatsOptions.ShowInCapsule=true; SavePlayerStatsOptions(); RefreshPlayerStatsPresentation(); };
        capsule.Unchecked+=(_,_)=> { playerStatsOptions.ShowInCapsule=false; SavePlayerStatsOptions(); RefreshPlayerStatsPresentation(); };
        body.Children.Add(capsule);
        var direct=new CheckBox { Content="战绩接口直连（关闭则使用系统代理）",IsChecked=playerStatsOptions.Direct,Margin=new Thickness(0,0,0,6) };
        direct.Checked+=(_,_)=>SetStatsNetwork(true); direct.Unchecked+=(_,_)=>SetStatsNetwork(false); body.Children.Add(direct);
        var modes=new ComboBox { ItemsSource=new[] { "历史 RB","街机 AB","全真 SB" },SelectedIndex=playerStatsOptions.Mode switch { "a"=>1,"s"=>2,_=>0 },Margin=new Thickness(0,0,0,6) };
        modes.SelectionChanged+=(_,_)=> { playerStatsOptions.Mode=modes.SelectedIndex switch { 1=>"a",2=>"s",_=>"r" }; InvalidatePlayerStatsQuery(); SavePlayerStatsOptions(); }; body.Children.Add(modes);
        var buttons=new WrapPanel();
        playerStatsQueryButton.Click+=async (_,_)=> { if(playerStatsKiller!=null) await LookupPlayerStats(playerStatsKiller.Name); };
        buttons.Children.Add(playerStatsQueryButton);
        var manual=new Button { Content="按昵称查询",Margin=new Thickness(0,0,4,6),ToolTip="主动打开桌面输入窗口，会取得焦点" }; manual.Click+=(_,_)=>OpenPlayerStatsInput(); buttons.Children.Add(manual);
        var browser=new Button { Content="ThunderSkill 网页",Margin=new Thickness(0,0,4,6) }; browser.Click+=(_,_)=>OpenStatsBrowser(false); buttons.Children.Add(browser);
        var official=new Button { Content="官方玩家搜索",Margin=new Thickness(0,0,0,6) }; official.Click+=(_,_)=>OpenStatsBrowser(true); buttons.Children.Add(official);
        body.Children.Add(buttons); body.Children.Add(playerStatsStatus); body.Children.Add(playerStatsDetails);
        body.Children.Add(new TextBlock { Text="数据源 ThunderSkill 公开 JSON 导出；显示原站更新时间，可能长期未更新。不会触发站点 Update，不读取账号凭据。查询使用去除中队前缀后的精确昵称；返回昵称不一致则拒绝。",TextWrapping=TextWrapping.Wrap,FontSize=10,Margin=new Thickness(0,4,0,5) });
        WarThunderPanel.Children.Add(new Expander { Header="击杀者战绩 · ThunderSkill / 官方搜索",Content=body,Margin=new Thickness(0,0,0,14) });
        RefreshPlayerStatsPresentation();
    }
    private void SetStatsNetwork(bool direct)
    {
        InvalidatePlayerStatsQuery();
        playerStatsOptions.Direct=direct; playerStatsClient.Dispose(); playerStatsClient=new(direct); SavePlayerStatsOptions();
    }
    private void InvalidatePlayerStatsQuery()
    {
        playerStatsRequest?.Cancel(); playerStatsEpoch++; playerStatsResult=null;
        playerStatsState=playerStatsKiller!=null?"identified":"waiting_death"; RefreshPlayerStatsPresentation();
    }
    private void SavePlayerStatsOptions()
    {
        try { Directory.CreateDirectory(FileLog.DirectoryPath); File.WriteAllText(PlayerStatsSettingsPath,JsonSerializer.Serialize(playerStatsOptions)); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { playerStatsStatus.Text="战绩设置未能保存。"; }
    }
    private void ProcessPlayerStats(WarThunderSnapshot snapshot)
    {
        string own=WarThunderClient.NormalizeHudText(preferences.WarThunderPlayerName).Trim();
        if(playerStatsMap.Length>0 && snapshot.MapKey.Length>0 && snapshot.MapKey!=playerStatsMap || playerStatsOwnName.Length>0 && own!=playerStatsOwnName) ResetPlayerStatsSession();
        if(snapshot.MapKey.Length>0) playerStatsMap=snapshot.MapKey; playerStatsOwnName=own;
        var killer=playerStatsTracker.Apply(snapshot,preferences.WarThunderPlayerName,DateTimeOffset.UtcNow);
        if(playerStatsTracker.NoKillerDeath)
        {
            playerStatsRequest?.Cancel(); playerStatsEpoch++; playerStatsKiller=null; playerStatsResult=null; playerStatsTarget=""; playerStatsCaptionUntil=DateTimeOffset.MinValue;
            playerStatsState="own_crash"; RefreshPlayerStatsPresentation(); return;
        }
        if(killer==null) return;
        playerStatsRequest?.Cancel(); playerStatsEpoch++;
        playerStatsKiller=killer; playerStatsResult=null; playerStatsTarget=WarThunderPlayerIdentity.LookupName(killer.Name);
        playerStatsState="identified"; playerStatsCaptionUntil=DateTimeOffset.UtcNow.AddSeconds(playerStatsOptions.CaptionSeconds);
        RefreshPlayerStatsPresentation();
        if(playerStatsOptions.AutoLookup && FileLog.TestDirectoryOverride==null) _=LookupPlayerStats(killer.Name);
    }
    private void ResetPlayerStatsSession()
    {
        playerStatsRequest?.Cancel(); playerStatsEpoch++; playerStatsTracker.Reset(); playerStatsKiller=null;
        playerStatsResult=null; playerStatsTarget=playerStatsMap=playerStatsOwnName=""; playerStatsState="waiting_death"; playerStatsCaptionUntil=DateTimeOffset.MinValue;
        RefreshPlayerStatsPresentation();
    }
    private async Task LookupPlayerStats(string name)
    {
        playerStatsRequest?.Cancel(); using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); playerStatsRequest=cancel;
        long epoch=++playerStatsEpoch; playerStatsState="loading"; playerStatsTarget=WarThunderPlayerIdentity.LookupName(name);
        playerStatsResult=null; playerStatsCaptionUntil=DateTimeOffset.UtcNow.AddSeconds(playerStatsOptions.CaptionSeconds); RefreshPlayerStatsPresentation();
        try
        {
            var result=await playerStatsClient.LookupAsync(name,playerStatsOptions.Mode,cancel.Token);
            if(cancel.IsCancellationRequested || epoch!=playerStatsEpoch || closing) return;
            playerStatsResult=result; playerStatsState=result.State; RefreshPlayerStatsPresentation();
        }
        catch(OperationCanceledException) { if(epoch==playerStatsEpoch) { playerStatsState="cancelled"; RefreshPlayerStatsPresentation(); } }
        finally { if(ReferenceEquals(playerStatsRequest,cancel)) playerStatsRequest=null; }
    }
    private void RefreshPlayerStatsPresentation()
    {
        playerStatsQueryButton.IsEnabled=playerStatsKiller!=null && playerStatsState!="loading";
        playerStatsStatus.Text=playerStatsState switch
        {
            "waiting_death"=>"等待本次连接后的新增本人死亡战报；也可主动按昵称查询。",
            "own_crash"=>"已记录本人坠毁；这条战报没有击杀者，不关联旧对手。",
            "identified"=>"已识别击杀者，可一键查询。", "loading"=>"正在查询 ThunderSkill 公开记录…", "ok"=>"战绩已返回（仅为原站存档，不代表当前对局水平）。",
            "blocked_or_private"=>"站点拒绝访问或玩家资料隐藏；可尝试网页查看。", "not_found"=>"没有找到此精确昵称的公开档案。",
            "identity_mismatch"=>"返回昵称与查询不一致，已拒绝显示；请手动核对昵称。", "rate_limited"=>"站点限流，请稍后再试。",
            "mode_unavailable"=>"该模式暂无可用公开数据。", "invalid_query"=>"昵称或模式无效。", "cancelled"=>"查询已取消。",
            _=>"战绩暂不可用；可使用网页或官方玩家搜索。"
        };
        string identity=playerStatsKiller is { } killer ? "最近击杀者："+killer.Name+" · "+killer.Vehicle+"\n" : "";
        if(playerStatsResult?.Stats is { } stats)
        {
            playerStatsDetails.Text=identity+"ThunderSkill · "+stats.Nickname+" · "+PlayerStatsModeLabel(stats.Mode)+"\n胜率 "+StatsNumber(stats.WinRate)+"% · K/D "+StatsNumber(stats.KillDeath)+" · 场次 "+(stats.Battles?.ToString(CultureInfo.InvariantCulture)??"—")
                +"\n原站更新时间："+(stats.UpdatedAt.Length>0?stats.UpdatedAt:"未提供")+"（站点原值）"
                +(DateTime.TryParse(stats.UpdatedAt,CultureInfo.InvariantCulture,DateTimeStyles.None,out var updated) && DateTime.Now-updated>TimeSpan.FromDays(30)?"\n此档案超过30天未更新，请按旧存档参考。":"");
        }
        else playerStatsDetails.Text=identity+(playerStatsTarget.Length>0 ? "查询账号昵称："+playerStatsTarget : "");
        if(IsLoaded && WarThunderPanel!=null) { UpdateWarThunderCapsule(); if(miniHudActive && preferences.Module=="warthunder") UpdateWarThunderMiniHud(); }
    }
    private void OpenPlayerStatsInput()
    {
        var panel=new StackPanel { Margin=new Thickness(16) };
        panel.Children.Add(new TextBlock { Text="输入完整显示名或账号昵称；中队前缀会明确去除后查询。",TextWrapping=TextWrapping.Wrap });
        var input=new TextBox { Text=playerStatsTarget,MaxLength=160,Margin=new Thickness(0,10,0,10) }; panel.Children.Add(input);
        var submit=new Button { Content="查询公开战绩",Margin=new Thickness(0,0,0,8) }; panel.Children.Add(submit);
        panel.Children.Add(new TextBlock { Text="只向 ThunderSkill 发送查询昵称，不发送游戏截图、完整战报或 API Key。",TextWrapping=TextWrapping.Wrap,FontSize=11 });
        var window=new Window { Title="HoverHub · 玩家战绩查询",Width=430,Height=230,Content=panel,WindowStartupLocation=WindowStartupLocation.CenterScreen,Opacity=preferences.WindowOpacityPercent/100 };
        nint tracked=0;
        window.SourceInitialized+=(_,_)=> { tracked=new WindowInteropHelper(window).Handle; foreground?.Track(tracked); foreground?.AllowActivation(tracked,true); };
        window.Closed+=(_,_)=> { foreground?.Untrack(tracked); playerStatsInputWindows.Remove(window); };
        submit.Click+=async (_,_)=> { string name=input.Text.Trim(); window.Close(); await LookupPlayerStats(name); };
        playerStatsInputWindows.Add(window); window.Show(); input.Focus();
    }
    private void OpenStatsBrowser(bool official)
    {
        string name=playerStatsTarget;
        if(!WarThunderPlayerIdentity.Valid(name)) { playerStatsStatus.Text="请先识别击杀者或按昵称查询。"; return; }
        string url=official?WarThunderPlayerIdentity.OfficialSearchUrl(name):WarThunderPlayerIdentity.ProfileUrl(name);
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute=true }); }
        catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception) { playerStatsStatus.Text="浏览器未能启动。"; }
    }
    private void CleanupPlayerStats()
    { playerStatsEpoch++; playerStatsRequest?.Cancel(); playerStatsClient.Dispose(); foreach(var window in playerStatsInputWindows.ToArray()) window.Close(); }
    private void RegisterPlayerStatsCommands()
    {
        router.Register("playerstats.status","本次击杀者与公开战绩查询状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"战绩状态",new { state=playerStatsState,killer=playerStatsKiller,query=playerStatsTarget,stats=playerStatsResult?.Stats,source="ThunderSkill",capsule=PlayerStatsCapsuleCaption }),ct));
        router.Register("playerstats.lookup","按精确昵称查询公开战绩（不打开网页）",async (r,ct)=>
        {
            string name=r.String("name")??playerStatsKiller?.Name??"";
            if(!WarThunderPlayerIdentity.Valid(WarThunderPlayerIdentity.LookupName(name))) return CommandResult.Fail(r,"invalid_arguments","需要有效昵称或本次已识别的击杀者。");
            await Dispatcher.InvokeAsync(async ()=>await LookupPlayerStats(name)).Task.Unwrap();
            return await OnUi(r,()=>CommandResult.Ok(r,"战绩查询已完成；状态为"+playerStatsState,new { state=playerStatsState,stats=playerStatsResult?.Stats }),ct);
        });
    }
}
