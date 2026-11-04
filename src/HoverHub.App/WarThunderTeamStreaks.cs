using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly TeamStreakEngine teamStreakEngine=new();
    private TeamStreakOptions teamStreakOptions=new();
    private TeamStreakJournal? teamStreakJournal;
    private TextBlock? teamStreakSummary;
    private StackPanel? teamStreakRows;
    private Slider? teamStreakAirSlider,teamStreakNukeSlider;
    private long teamStreakRendered=-1;
    private string TeamStreakSettingsPath=>Path.Combine(FileLog.DirectoryPath,"team-streak-settings.json");
    private void InitializeTeamStreaks()
    {
        try
        {
            if(File.Exists(TeamStreakSettingsPath) && new FileInfo(TeamStreakSettingsPath).Length<8192)
                if(JsonSerializer.Deserialize<TeamStreakOptions>(File.ReadAllText(TeamStreakSettingsPath)) is { Valid:true } options) teamStreakOptions=options;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) { }
        teamStreakJournal=new(Path.Combine(FileLog.DirectoryPath,"team-streak-history.jsonl"));
        var content=new StackPanel { Margin=new Thickness(0,8,0,0) };
        CheckBox Check(string text,bool value,Action<bool> changed)
        {
            var check=new CheckBox { Content=text,IsChecked=value,Margin=new Thickness(0,4,0,4) };
            check.Checked+=(_,_)=> { changed(true); };
            check.Unchecked+=(_,_)=> { changed(false); };
            content.Children.Add(check); return check;
        }
        void Description(string text)=>content.Children.Add(new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap,FontSize=10,Margin=new Thickness(0,4,0,6) });
        Check("记录敌方／队友的连续击毁战报",teamStreakOptions.Enabled,value=> { teamStreakOptions=teamStreakOptions with { Enabled=value }; ResetTeamStreakSession(); SaveTeamStreakSettings(); });
        Check("允许可能出飞机／直升机／核弹的规则提醒",teamStreakOptions.Alerts,value=> { teamStreakOptions=teamStreakOptions with { Alerts=value }; SaveTeamStreakSettings(); });
        Check("阵营未知的高连杀也提醒（明确标注未知）",teamStreakOptions.WarnUnknownNuke,value=> { teamStreakOptions=teamStreakOptions with { WarnUnknownNuke=value }; SaveTeamStreakSettings(); });
        Check("按本人与其交战关系推测敌方（可能误判友伤）",teamStreakOptions.InferEnemyFromOwnCombat,value=> { teamStreakOptions=teamStreakOptions with { InferEnemyFromOwnCombat=value }; if(!value) teamStreakEngine.ClearInferredSides(); SaveTeamStreakSettings(); });
        Description("8111没有可靠的昵称阵营表。默认阵营未知，可在每位玩家旁明确标为敌／友；手动标记仅本次连接有效。可选交战推测默认关闭，不使用HUD enemy样式字段判敌。");
        Description("默认规则：敌方连续击毁至少4次后死亡，提示可能换出飞机／直升机；任意阵营连续击毁至少9次，提示可能具备核弹条件。只统计已观察战报，不确认实际载具、分数或出击。");
        teamStreakAirSlider=new Slider { Minimum=1,Maximum=20,Value=teamStreakOptions.AirThreshold,TickFrequency=1,IsSnapToTickEnabled=true };
        Description("敌方死亡前连续击毁阈值（默认4）"); content.Children.Add(teamStreakAirSlider);
        teamStreakAirSlider.ValueChanged+=(_,_)=> { { teamStreakOptions=teamStreakOptions with { AirThreshold=(int)teamStreakAirSlider.Value }; SaveTeamStreakSettings(); } };
        teamStreakNukeSlider=new Slider { Minimum=1,Maximum=50,Value=teamStreakOptions.NukeThreshold,TickFrequency=1,IsSnapToTickEnabled=true };
        Description("可能核弹的连续击毁阈值（默认9）"); content.Children.Add(teamStreakNukeSlider);
        teamStreakNukeSlider.ValueChanged+=(_,_)=> { { teamStreakOptions=teamStreakOptions with { NukeThreshold=(int)teamStreakNukeSlider.Value }; SaveTeamStreakSettings(); } };
        var buttons=new WrapPanel();
        var reset=new Button { Content="重建本次观察基线",Margin=new Thickness(0,0,4,6) }; reset.Click+=(_,_)=>ResetTeamStreakSession(); buttons.Children.Add(reset);
        var export=new Button { Content="导出全部连杀历史",Margin=new Thickness(0,0,0,6) }; export.Click+=(_,_)=>ExportTeamStreakHistory(); buttons.Children.Add(export); content.Children.Add(buttons);
        teamStreakSummary=new TextBlock { TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,4,0,8) }; content.Children.Add(teamStreakSummary);
        teamStreakRows=new StackPanel(); content.Children.Add(new ScrollViewer { Content=teamStreakRows,MaxHeight=320,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        WarThunderPanel.Children.Add(new Expander { Header="敌我连杀观察 · 可能出击提醒",Content=content,Margin=new Thickness(0,0,0,14) });
        UpdateTeamStreakUi();
    }
    private void SaveTeamStreakSettings()
    {
        try { Directory.CreateDirectory(FileLog.DirectoryPath); File.WriteAllText(TeamStreakSettingsPath+".tmp",JsonSerializer.Serialize(teamStreakOptions)); File.Move(TeamStreakSettingsPath+".tmp",TeamStreakSettingsPath,true); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { if(teamStreakSummary!=null) teamStreakSummary.Text="连杀设置保存失败。"; }
        teamStreakRendered=-1; UpdateTeamStreakUi();
    }
    private void ResetTeamStreakSession()
    { teamStreakEngine.Reset(); teamStreakRendered=-1; UpdateTeamStreakUi(); }
    private void ProcessTeamStreaks(WarThunderSnapshot snapshot)
    {
        if(teamStreakJournal==null) return;
        var batch=teamStreakEngine.Apply(snapshot,preferences.WarThunderPlayerName,DateTimeOffset.UtcNow,teamStreakOptions);
        if(batch.Observations.Length>0) teamStreakJournal.Append(batch.Observations);
        foreach(var group in batch.Alerts.GroupBy(x=>x.Kind))
        {
            string body=string.Join("\n",group.Take(3).Select(x=>x.Text)); int extra=group.Count()-3;
            if(extra>0) body+=$"\n另有{extra}条同类规则提醒，可查看连杀列表。";
            PublishInformation("team-streak","team-streak:"+group.Key,group.Key=="possible_nuke" ? "可能具备核弹条件 · 连杀规则提示" : "可能换出飞机／直升机 · 连杀规则提示",body,new("important",8));
        }
        if(batch.Changed) UpdateTeamStreakUi();
    }
    private void SetTeamStreakSide(string name,TeamStreakSide side)
    {
        if(name==WarThunderClient.NormalizeHudText(preferences.WarThunderPlayerName).Trim()) side=TeamStreakSide.Ally;
        teamStreakEngine.SetSide(name,side,DateTimeOffset.UtcNow); UpdateTeamStreakUi();
    }
    private void UpdateTeamStreakUi()
    {
        if(teamStreakSummary==null || teamStreakRows==null || teamStreakRendered==teamStreakEngine.Revision) return;
        teamStreakRendered=teamStreakEngine.Revision;
        var players=teamStreakEngine.Players;
        teamStreakSummary.Text=$"当前观察 {players.Length} 人 · 空中提醒阈值 {teamStreakOptions.AirThreshold} · 核弹提醒阈值 {teamStreakOptions.NukeThreshold}\n本机保留 {teamStreakJournal?.Total??0} 条击毁／死亡观察；换图和重连重新建立基线，历史文件保留。"+(teamStreakJournal?.Error is string error ? "\n"+error : "");
        teamStreakRows.Children.Clear();
        foreach(var player in players.Take(100))
        {
            string side=player.Side switch { TeamStreakSide.Ally=>"队友",TeamStreakSide.Enemy=>"敌方",_=>"阵营未知" };
            string evidence=player.SideEvidence switch { "manual"=>"手动标记","self"=>"本人","inferred_own_combat"=>"交战关系推测",_=>"未关联昵称与阵营" };
            var row=new StackPanel { Margin=new Thickness(0,3,0,9) };
            row.Children.Add(new TextBlock { Text=$"{player.Name} · {side}\n连续观察 {player.Streak} · 本次击毁 {player.Kills} · 死亡 {player.Deaths} · 最高 {player.BestStreak}\n{player.Vehicle} · {evidence}"+(player.StartedAfterKnownDeath ? " · 已观察死亡后的新计数" : " · 真实起点未知"),TextWrapping=TextWrapping.Wrap,FontSize=11 });
            var controls=new WrapPanel();
            foreach(var (label,value) in new[] { ("标为敌方",TeamStreakSide.Enemy),("标为队友",TeamStreakSide.Ally),("设为未知",TeamStreakSide.Unknown) })
            { var button=new Button { Content=label,Margin=new Thickness(0,3,4,0),Padding=new Thickness(5,2,5,2) }; string name=player.Name; var selected=value; button.Click+=(_,_)=>SetTeamStreakSide(name,selected); controls.Children.Add(button); }
            row.Children.Add(controls); teamStreakRows.Children.Add(row);
        }
        if(players.Length==0) teamStreakRows.Children.Add(new TextBlock { Text="等待新增的带昵称与载具战报。首次已有记录只作基线，不补发旧提醒。",TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=(Brush)FindResource("TextSecondary") });
    }
    private void ExportTeamStreakHistory()
    {
        if(teamStreakJournal==null || !File.Exists(teamStreakJournal.FilePath)) { if(teamStreakSummary!=null) teamStreakSummary.Text="暂无可导出的连杀历史。"; return; }
        var picker=new Microsoft.Win32.SaveFileDialog { Title="导出全部连杀观察历史",Filter="JSON Lines|*.jsonl",FileName="HoverHub-team-streaks.jsonl" };
        if(picker.ShowDialog()!=true) return;
        try { File.Copy(teamStreakJournal.FilePath,picker.FileName,true); if(teamStreakSummary!=null) teamStreakSummary.Text="连杀历史已导出。"; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { if(teamStreakSummary!=null) teamStreakSummary.Text="连杀历史导出失败。"; }
    }
    private void CleanupTeamStreaks() { }
    private void RegisterTeamStreakCommands()
    {
        router.Register("teamstreaks.status","敌我连续击毁观察与规则配置",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"连杀观察状态",new { options=teamStreakOptions,session=teamStreakEngine.Session,primed=teamStreakEngine.Primed,duplicates=teamStreakEngine.Duplicates,players=teamStreakEngine.Players,historyCount=teamStreakJournal?.Total??0,error=teamStreakJournal?.Error }),ct));
        router.Register("teamstreaks.side","仅本次连接手动标记昵称阵营",(r,ct)=>OnUi(r,()=>
        {
            string? name=r.String("name"),side=r.String("side");
            if(name is not { Length:>0 and <=160 } || side is not ("unknown" or "ally" or "enemy")) return CommandResult.Fail(r,"invalid_arguments","name为完整昵称，side为unknown/ally/enemy。");
            SetTeamStreakSide(name,side=="ally"?TeamStreakSide.Ally:side=="enemy"?TeamStreakSide.Enemy:TeamStreakSide.Unknown);
            return CommandResult.Ok(r,"本次连接的阵营标记已更新。");
        },ct));
        router.Register("teamstreaks.reset","重新建立连杀观察基线，保留历史文件",(r,ct)=>OnUi(r,()=> { ResetTeamStreakSession(); return CommandResult.Ok(r,"已重建观察基线。"); },ct));
    }
}
