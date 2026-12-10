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
        public Dictionary<string,string> StatSharkIds { get; set; }=[];
    }
    private readonly WarThunderKillerTracker playerStatsTracker=new();
    private PlayerStatsOptions playerStatsOptions=new();
    private ThunderSkillClient playerStatsClient=new();
    private WarThunderKiller? playerStatsKiller;
    private WarThunderPlayerStatsResult? playerStatsResult;
    private CancellationTokenSource? playerStatsRequest;
    private long playerStatsEpoch;
    private DateTimeOffset playerStatsCaptionUntil;
    private readonly System.Windows.Threading.DispatcherTimer playerStatsCaptionTimer=new();
    private void SetPlayerStatsCaptionExpiry(double seconds)
    {
        playerStatsCaptionUntil=DateTimeOffset.UtcNow.AddSeconds(seconds);playerStatsCaptionTimer.Stop();
        playerStatsCaptionTimer.Interval=TimeSpan.FromSeconds(seconds);playerStatsCaptionTimer.Start();
    }
    private void ExpirePlayerStatsCaption()
    {
        var remaining=playerStatsCaptionUntil-DateTimeOffset.UtcNow;
        if(remaining>TimeSpan.Zero){playerStatsCaptionTimer.Interval=remaining;return;}
        playerStatsCaptionTimer.Stop();RefreshPlayerStatsPresentation();
    }
    private string playerStatsState="waiting_death",playerStatsTarget="",playerStatsMap="",playerStatsOwnName="";
    private readonly TextBlock playerStatsStatus=new() { TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,5,0,6) };
    private readonly TextBlock playerStatsDetails=new() { TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,4,0,6) };
    private readonly Button playerStatsQueryButton=new() { Content="一键查最近击杀者战绩",Margin=new Thickness(0,0,4,6) };
    private readonly TextBox playerStatsNameInput=new(){MaxLength=160,Margin=new Thickness(0,4,0,6),ToolTip="输入玩家完整昵称，留空使用最近击杀者"};
    private readonly TextBox playerStatsStatSharkId=new(){MaxLength=20,Margin=new Thickness(0,4,0,6),ToolTip="StatShark 玩家页地址中的数字 ID，可留空"};
    private int playerStatsProvider;
    private CheckBox? playerStatsAutoCheck;
    private bool playerStatsActiveAutomatic;
    private string PlayerStatsSettingsPath=>Path.Combine(FileLog.DirectoryPath,"player-stats-settings.json");
    private string PlayerStatsCapsuleCaption
    {
        get
        {
            if(!playerStatsOptions.ShowInCapsule || DateTimeOffset.UtcNow>=playerStatsCaptionUntil) return "";
            if(playerStatsResult?.Stats is { } stats) return (playerStatsKiller!=null && playerStatsTarget==WarThunderPlayerIdentity.LookupName(playerStatsKiller.Name)?"对手":"战绩")+"存档 WR "+StatsNumber(stats.WinRate)+(stats.WinRate.HasValue?"%":"")+" · KD "+StatsNumber(stats.KillDeath);
            return playerStatsState=="loading" ? "战绩查询中" : playerStatsResult!=null ? "战绩 · "+StatsFailureLabel(playerStatsState) : playerStatsKiller!=null ? "击杀者已识别 · 战绩待查" : "";
        }
    }
    private string PlayerStatsCapsuleToolTip=>playerStatsStatus.Text+"\n"+playerStatsDetails.Text;
    private static string StatsFailureLabel(string state)=>state switch
    {
        "not_found"=>"无公开档案","blocked_or_private"=>"站点拒绝访问","unavailable"=>"网络连接失败","timeout"=>"查询超时",
        "identity_mismatch"=>"昵称核对失败","rate_limited"=>"站点限流","mode_unavailable"=>"该模式无数据",
        "invalid_response"=>"接口格式异常","oversized"=>"响应过大","redirect"=>"站点地址已变化","invalid_query"=>"昵称无效",_=>"暂不可用"
    };
    private static string StatsNumber(double? value)=>value?.ToString("0.##",CultureInfo.InvariantCulture)??"—";
    private static string PlayerStatsModeLabel(string mode)=>mode switch { "a"=>"街机", "s"=>"全真",_=>"历史" };
    private void InitializePlayerStats()
    {
        playerStatsCaptionTimer.Tick+=(_,_)=>ExpirePlayerStatsCaption();
        Closed+=(_,_)=>playerStatsCaptionTimer.Stop();
        try
        {
            if(File.Exists(PlayerStatsSettingsPath) && new FileInfo(PlayerStatsSettingsPath).Length<=16384)
                playerStatsOptions=JsonSerializer.Deserialize<PlayerStatsOptions>(File.ReadAllText(PlayerStatsSettingsPath))??new();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) { }
        if(playerStatsOptions.Mode is not ("r" or "a" or "s")) playerStatsOptions.Mode="r";
        playerStatsOptions.CaptionSeconds=Math.Clamp(playerStatsOptions.CaptionSeconds,10,300);
        playerStatsOptions.StatSharkIds??=[];
        playerStatsClient.Dispose(); playerStatsClient=new(playerStatsOptions.Direct);
        var body=new StackPanel { Margin=new Thickness(0,8,0,0) };
        var automatic=new CheckBox { Content="本人被击毁后自动查询公开战绩（会发送击杀者昵称）",IsChecked=playerStatsOptions.AutoLookup,Margin=new Thickness(0,0,0,6) };
        playerStatsAutoCheck=automatic;
        automatic.Checked+=(_,_)=>SetPlayerStatsAuto(true);
        automatic.Unchecked+=(_,_)=>SetPlayerStatsAuto(false);
        body.Children.Add(automatic);
        var capsule=new CheckBox { Content="在胶囊数据区显示战绩摘要",IsChecked=playerStatsOptions.ShowInCapsule,Margin=new Thickness(0,0,0,6) };
        capsule.Checked+=(_,_)=> { playerStatsOptions.ShowInCapsule=true; SavePlayerStatsOptions(); RefreshPlayerStatsPresentation(); };
        capsule.Unchecked+=(_,_)=> { playerStatsOptions.ShowInCapsule=false; SavePlayerStatsOptions(); RefreshPlayerStatsPresentation(); };
        body.Children.Add(capsule);
        var direct=new CheckBox { Content="优先直连（失败自动切换；关闭则优先系统代理）",IsChecked=playerStatsOptions.Direct,Margin=new Thickness(0,0,0,6) };
        direct.Checked+=(_,_)=>SetStatsNetwork(true); direct.Unchecked+=(_,_)=>SetStatsNetwork(false); body.Children.Add(direct);
        var modes=new ComboBox { ItemsSource=new[] { "历史 RB","街机 AB","全真 SB" },SelectedIndex=playerStatsOptions.Mode switch { "a"=>1,"s"=>2,_=>0 },Margin=new Thickness(0,0,0,6) };
        modes.SelectionChanged+=(_,_)=> { playerStatsOptions.Mode=modes.SelectedIndex switch { 1=>"a",2=>"s",_=>"r" }; InvalidatePlayerStatsQuery(); SavePlayerStatsOptions(); }; body.Children.Add(modes);
        body.Children.Add(new TextBlock{Text="查询方式",FontSize=10});
        var providers=new ComboBox{ItemsSource=new[]{"ThunderSkill · HUD 统计数据","StatShark · 玩家网页","官方 · 玩家搜索"},SelectedIndex=0,Margin=new Thickness(0,4,0,6)};
        providers.SelectionChanged+=(_,_)=>{playerStatsProvider=providers.SelectedIndex;RefreshPlayerStatsPresentation();};body.Children.Add(providers);
        body.Children.Add(playerStatsNameInput);
        body.Children.Add(new TextBlock{Text="StatShark 玩家数字 ID（可选；有 ID 直接打开玩家页）",TextWrapping=TextWrapping.Wrap,FontSize=10});body.Children.Add(playerStatsStatSharkId);
        var buttons=new WrapPanel();
        playerStatsQueryButton.Click+=async (_,_)=>
        {
            string name=playerStatsNameInput.Text.Trim();if(name.Length==0)name=playerStatsKiller?.Name??playerStatsTarget;
            if(playerStatsProvider==0)await LookupPlayerStats(name);
            else {playerStatsTarget=WarThunderPlayerIdentity.LookupName(name);if(playerStatsProvider==1)OpenStatShark();else OpenStatsBrowser(true);}
        };
        buttons.Children.Add(playerStatsQueryButton);
        var manual=new Button { Content="复制查询昵称",Margin=new Thickness(0,0,4,6) }; manual.Click+=(_,_)=> {string name=WarThunderPlayerIdentity.LookupName(playerStatsNameInput.Text.Trim().Length>0?playerStatsNameInput.Text:playerStatsKiller?.Name??playerStatsTarget);if(WarThunderPlayerIdentity.Valid(name))Clipboard.SetText(name);}; buttons.Children.Add(manual);
        var browser=new Button { Content="ThunderSkill 网页",Margin=new Thickness(0,0,4,6) }; browser.Click+=(_,_)=>OpenStatsBrowser(false); buttons.Children.Add(browser);
        var official=new Button { Content="官方玩家搜索",Margin=new Thickness(0,0,0,6) }; official.Click+=(_,_)=>OpenStatsBrowser(true); buttons.Children.Add(official);
        body.Children.Add(buttons); body.Children.Add(playerStatsStatus); body.Children.Add(playerStatsDetails);
        body.Children.Add(new TextBlock { Text="数据源 ThunderSkill 公开 JSON 导出；显示原站更新时间，可能长期未更新。不会触发站点 Update，不读取账号凭据。查询使用去除中队前缀后的精确昵称；返回昵称不一致则拒绝。",TextWrapping=TextWrapping.Wrap,FontSize=10,Margin=new Thickness(0,4,0,5) });
        body.Children.Add(new TextBlock{Text="StatShark 玩家接口需要网站验证，406 代表尚未通过验证，不能据此判断玩家没资料。目前用浏览器查询；HUD 自动战绩使用 ThunderSkill，网络失败时自动尝试另一连接方式。",FontSize=10,TextWrapping=TextWrapping.Wrap});
        WarThunderPanel.Children.Add(new Expander { Header="玩家战绩 · ThunderSkill / StatShark / 官方",Content=body,Margin=new Thickness(0,0,0,14) });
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
            playerStatsCaptionTimer.Stop();
            playerStatsState="own_crash"; RefreshPlayerStatsPresentation(); return;
        }
        if(killer==null) return;
        playerStatsRequest?.Cancel(); playerStatsEpoch++;
        playerStatsKiller=killer; playerStatsResult=null; playerStatsTarget=WarThunderPlayerIdentity.LookupName(killer.Name);
        playerStatsState="identified"; SetPlayerStatsCaptionExpiry(15);
        RefreshPlayerStatsPresentation();
        if(playerStatsOptions.AutoLookup && FileLog.TestDirectoryOverride==null) _=LookupPlayerStats(killer.Name,true);
    }
    private void ResetPlayerStatsSession()
    {
        playerStatsRequest?.Cancel(); playerStatsEpoch++; playerStatsTracker.Reset(); playerStatsKiller=null;
        playerStatsCaptionTimer.Stop();
        playerStatsResult=null; playerStatsTarget=playerStatsMap=playerStatsOwnName=""; playerStatsState="waiting_death"; playerStatsCaptionUntil=DateTimeOffset.MinValue;
        RefreshPlayerStatsPresentation();
    }
    private async Task LookupPlayerStats(string name,bool automatic=false)
    {
        playerStatsActiveAutomatic=automatic;playerStatsRequest?.Cancel(); using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); playerStatsRequest=cancel;
        long epoch=++playerStatsEpoch; playerStatsState="loading"; playerStatsTarget=WarThunderPlayerIdentity.LookupName(name);
        playerStatsResult=null;if(!automatic)SetPlayerStatsCaptionExpiry(playerStatsOptions.CaptionSeconds);RefreshPlayerStatsPresentation();
        try
        {
            var result=await playerStatsClient.LookupAsync(name,playerStatsOptions.Mode,cancel.Token);
            if(cancel.IsCancellationRequested || epoch!=playerStatsEpoch || closing) return;
            playerStatsResult=result; playerStatsState=result.State; RefreshPlayerStatsPresentation();
        }
        catch(OperationCanceledException) { if(epoch==playerStatsEpoch) { playerStatsState="cancelled"; RefreshPlayerStatsPresentation(); } }
        finally { if(ReferenceEquals(playerStatsRequest,cancel)){playerStatsRequest=null;playerStatsActiveAutomatic=false;} }
    }
    private void RefreshPlayerStatsPresentation()
    {
        playerStatsQueryButton.IsEnabled=playerStatsState!="loading";
        playerStatsQueryButton.Content=playerStatsProvider==1?"打开 StatShark":playerStatsProvider==2?"打开官方搜索":"查询 HUD 战绩";
        playerStatsStatus.Text=playerStatsState switch
        {
            "waiting_death"=>"等待本次连接后的新增本人死亡战报；也可主动按昵称查询。",
            "own_crash"=>"已记录本人坠毁；这条战报没有击杀者，不关联旧对手。",
            "identified"=>"已识别击杀者，可一键查询。", "loading"=>"正在查询 ThunderSkill 公开记录…", "ok"=>"战绩已返回（仅为原站存档，不代表当前对局水平）。",
            "blocked_or_private"=>"站点拒绝访问；这不代表玩家隐藏了资料。可在网页查看。", "not_found"=>"两种连接方式均未找到此精确昵称的公开档案。",
            "identity_mismatch"=>"返回昵称与查询不一致，已拒绝显示；请手动核对昵称。", "rate_limited"=>"站点限流，请稍后再试。",
            "mode_unavailable"=>"该模式暂无可用公开数据。", "invalid_query"=>"昵称或模式无效。", "cancelled"=>"查询已取消。",
            "unavailable"=>"网络连接失败；已尝试直连和系统代理。", "timeout"=>"战绩请求超时；可重试当前玩家。",
            "invalid_response"=>"站点返回内容不是预期统计格式。", "redirect"=>"站点要求重定向，当前接口地址需核对。", "oversized"=>"站点返回内容超过统计响应大小限制。",
            _=>"战绩暂不可用；可使用网页或官方玩家搜索。"
        };
        if(playerStatsResult is {} diagnostic && diagnostic.Attempts.Length>0)playerStatsStatus.Text+="\n连接："+diagnostic.Attempts;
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
    private void OpenStatShark()
    {
        string? id=playerStatsStatSharkId.Text.Trim();
        if(id.Length==0)playerStatsOptions.StatSharkIds.TryGetValue(playerStatsTarget,out id);
        string url=WarThunderPlayerIdentity.StatSharkUrl(id);
        if(url!="https://statshark.net/" && WarThunderPlayerIdentity.Valid(playerStatsTarget)) {playerStatsOptions.StatSharkIds[playerStatsTarget]=id!;SavePlayerStatsOptions();}
        try {Process.Start(new ProcessStartInfo(url){UseShellExecute=true});playerStatsStatus.Text=url.EndsWith('/')?"已打开 StatShark，请在站内搜索昵称："+playerStatsTarget:"已打开 StatShark 玩家页；数字 ID 由你提供。";}
        catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){playerStatsStatus.Text="StatShark 浏览器未能启动。";}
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
    { playerStatsCaptionTimer.Stop();playerStatsEpoch++; playerStatsRequest?.Cancel(); playerStatsClient.Dispose(); }
    private void SetPlayerStatsAuto(bool value)
    {
        playerStatsOptions.AutoLookup=value;
        if(playerStatsAutoCheck!=null&&playerStatsAutoCheck.IsChecked!=value){playerStatsAutoCheck.IsChecked=value;return;}
        if(!value&&playerStatsActiveAutomatic)InvalidatePlayerStatsQuery();SavePlayerStatsOptions();
    }
    private string RequestPlayerStatsFromWheel()
    {
        string name=playerStatsNameInput.Text.Trim();if(name.Length==0)name=playerStatsKiller?.Name??playerStatsTarget;
        if(!WarThunderPlayerIdentity.Valid(WarThunderPlayerIdentity.LookupName(name)))return "暂无已确认的击杀者；可先在战绩面板输入昵称。";
        if(FileLog.TestDirectoryOverride!=null)return "模拟战绩查询，不访问网络。";
        if(playerStatsProvider==0)_=LookupPlayerStats(name);else{playerStatsTarget=WarThunderPlayerIdentity.LookupName(name);if(playerStatsProvider==1)OpenStatShark();else OpenStatsBrowser(true);}
        return "已按所选查询方式提交："+name;
    }
    private void RegisterPlayerStatsCommands()
    {
        router.Register("playerstats.status","本次击杀者与公开战绩查询状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"战绩状态",new { autoLookup=playerStatsOptions.AutoLookup,state=playerStatsState,killer=playerStatsKiller,query=playerStatsTarget,stats=playerStatsResult?.Stats,source="ThunderSkill",capsule=PlayerStatsCapsuleCaption,route=playerStatsResult?.NetworkRoute,attempts=playerStatsResult?.Attempts,httpStatus=playerStatsResult?.HttpStatus,reason=playerStatsStatus.Text }),ct));
        router.Register("playerstats.auto","开关本人死亡后自动查询（将发送击杀者昵称）",(r,ct)=>OnUi(r,()=>{string? v=r.String("value");if(v is not("on" or "off"))return CommandResult.Fail(r,"invalid_arguments","value 为 on/off");SetPlayerStatsAuto(v=="on");return CommandResult.Ok(r,"自动查询已"+(playerStatsOptions.AutoLookup?"开启":"关闭"));},ct));
        router.Register("playerstats.lookup","按精确昵称查询公开战绩（不打开网页）",async (r,ct)=>
        {
            string name=r.String("name")??playerStatsKiller?.Name??"";
            if(!WarThunderPlayerIdentity.Valid(WarThunderPlayerIdentity.LookupName(name))) return CommandResult.Fail(r,"invalid_arguments","需要有效昵称或本次已识别的击杀者。");
            await Dispatcher.InvokeAsync(async ()=>await LookupPlayerStats(name)).Task.Unwrap();
            return await OnUi(r,()=>CommandResult.Ok(r,"战绩查询已完成；状态为"+playerStatsState,new { state=playerStatsState,stats=playerStatsResult?.Stats }),ct);
        });
    }
}
