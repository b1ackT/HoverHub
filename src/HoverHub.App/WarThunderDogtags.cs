using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private WarThunderDogtagJournal? dogtagJournal;
    private readonly HashSet<string> dogtagSeen=[];
    private bool dogtagPrimed, syncingDogtags;
    private string dogtagSession="", dogtagMap="";
    private readonly HashSet<string> killFeedbackSeen=[];
    private bool killFeedbackPrimed;
    private string killFeedbackMap="",killFeedbackPlayer="";
    private readonly CombatAccoladeTracker combatAccolades=new();
    private long killFeedbackLastId=-1;
    private void ResetHudKillFeedback(){killFeedbackSeen.Clear();killFeedbackPrimed=false;killFeedbackMap=killFeedbackPlayer="";killFeedbackLastId=-1;combatAccolades.Reset();}
    private void ProcessHudKillFeedback(WarThunderSnapshot snapshot)
    {
        if(!snapshot.Endpoints.Any(x=>x.Name=="hudmsg" && x.State=="available"))return;
        long latest=snapshot.HudRecords.Where(x=>x.Channel=="damage").Select(x=>x.Id).DefaultIfEmpty(-1).Max();
        if(killFeedbackPlayer!=preferences.WarThunderPlayerName || snapshot.MapKey.Length>0 && killFeedbackMap.Length>0 && snapshot.MapKey!=killFeedbackMap || latest>=0&&killFeedbackLastId>=0&&latest<killFeedbackLastId)ResetHudKillFeedback();
        killFeedbackPlayer=preferences.WarThunderPlayerName;if(snapshot.MapKey.Length>0)killFeedbackMap=snapshot.MapKey;
        foreach(var record in snapshot.HudRecords.Where(x=>x.Channel=="damage").OrderBy(x=>x.Id))
        {
            string key=$"{record.Id}:{record.ServerTime}:{record.Message}";
            if(!killFeedbackSeen.Add(key) || !killFeedbackPrimed)continue;
            var own=WarThunderClient.NormalizeHudText(preferences.WarThunderPlayerName).Trim();
            if(own.Length>0&&(WarThunderCombatParser.Parse(record)?.Victim==own||WarThunderCombatParser.ParseStandaloneDeath(record)?.Player==own))OnCombatDeath();
            var cue=combatAccolades.Observe(record,preferences.WarThunderPlayerName);if(cue!=null)ShowCombatFeedback(cue.ActorVehicle is{Length:>0}?cue:cue with{ActorVehicle=snapshot.Vehicle.Valid?snapshot.Vehicle.Type:null});
        }
        killFeedbackPrimed=true;
        killFeedbackLastId=Math.Max(killFeedbackLastId,latest);
        if(killFeedbackSeen.Count>10000)ResetHudKillFeedback();
    }
    private void InitializeDogtags()
    {
        dogtagJournal=new(Path.Combine(FileLog.DirectoryPath,"war-thunder-dogtags.jsonl"));
        syncingDogtags=true; DogtagsEnabledCheck.IsChecked=preferences.DogtagsEnabled; DogtagPlayerInput.Text=preferences.WarThunderPlayerName; syncingDogtags=false;
        ResetDogtagSession(); UpdateDogtagHistory();
    }
    private void ResetDogtagSession()
    { dogtagSession=Guid.NewGuid().ToString("N"); dogtagPrimed=false; dogtagSeen.Clear(); dogtagMap=""; }
    private void ProcessDogtags(WarThunderSnapshot snapshot)
    {
        if(dogtagJournal==null || !preferences.DogtagsEnabled || preferences.WarThunderPlayerName.Length==0)
        { dogtagPrimed=false; return; }
        if(!snapshot.Endpoints.Any(x=>x.Name=="hudmsg" && x.State=="available")) return;
        if(snapshot.MapKey.Length>0 && dogtagMap.Length>0 && snapshot.MapKey!=dogtagMap) ResetDogtagSession();
        if(snapshot.MapKey.Length>0) dogtagMap=snapshot.MapKey;
        bool changed=false;
        foreach(var record in snapshot.HudRecords.Where(x=>x.Channel=="damage"))
        {
            string key=record.Channel+":"+record.Id+":"+record.ServerTime+":"+record.Message;
            if(dogtagSeen.Contains(key)) continue;
            if(dogtagSeen.Count>=10000) { dogtagPrimed=false; dogtagSeen.Clear(); }
            dogtagSeen.Add(key);
            if(!dogtagPrimed) continue;
            var tag=WarThunderDogtagParser.Parse(record,preferences.WarThunderPlayerName,dogtagSession,DateTimeOffset.Now);
            if(tag!=null) { changed|=dogtagJournal.Add(tag); if(dogtagJournal.Error!=null) changed=true; }
        }
        dogtagPrimed=true; if(changed) UpdateDogtagHistory();
    }
    private void UpdateDogtagHistory()
    {
        if(dogtagJournal==null || DogtagHistoryList==null) return;
        string filter=DogtagFilterInput.Text.Trim();
        var records=dogtagJournal.Recent.Where(x=>filter.Length==0 || x.Victim.Contains(filter,StringComparison.OrdinalIgnoreCase)).Reverse().Take(100).ToArray();
        DogtagSummaryText.Text=$"累计 {dogtagJournal.Total} 枚 · 本机保留全部记录，界面最多显示最近100条"
            +(preferences.WarThunderPlayerName.Length==0 ? "\n请先保存本人完整游戏名。" : "")
            +(dogtagJournal.Error is string error ? "\n"+error : "");
        DogtagHistoryList.Children.Clear();
        foreach(var tag in records)
        {
            int repeat=dogtagJournal.Recent.Count(x=>x.Victim==tag.Victim);
            var text=new TextBlock { Text=tag.Victim+(repeat>1 ? $" · 最近记录 ×{repeat}" : "")+"\n"+tag.PlayerVehicle+" → "+tag.VictimVehicle+" · "+tag.Kind+"\n本机记录 "+tag.RecordedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,4,0,7),ToolTip="8111 战报确认的玩家记录；记录时间为本机采集时间，非服务器绝对时间。" };
            DogtagHistoryList.Children.Add(text);
        }
        if(records.Length==0) DogtagHistoryList.Children.Add(new TextBlock { Text=filter.Length>0 ? "没有匹配的玩家。" : "暂无狗牌；从连接后的新增玩家击毁／击落战报开始记录。",TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=(Brush)FindResource("TextSecondary") });
    }
    private void DogtagFilterChanged(object sender,TextChangedEventArgs e) => UpdateDogtagHistory();
    private void DogtagsEnabledChanged(object sender,RoutedEventArgs e)
    {
        if(syncingDogtags || !IsLoaded) return;
        preferences.DogtagsEnabled=DogtagsEnabledCheck.IsChecked==true; ResetDogtagSession(); preferences.Save(); UpdateDogtagHistory();
    }
    private void DogtagPlayerSaveClick(object sender,RoutedEventArgs e)
    {
        string player=WarThunderClient.NormalizeHudText(DogtagPlayerInput.Text).Trim();
        if(player.Length is <1 or >160) { DogtagSummaryText.Text="完整游戏名应为1–160个字符。"; return; }
        preferences.WarThunderPlayerName=player; preferences.Save(); ResetDogtagSession(); ResetCopilotSession(); UpdateDogtagHistory();
    }
    private void DogtagExportClick(object sender,RoutedEventArgs e)
    {
        if(dogtagJournal==null || !File.Exists(dogtagJournal.FilePath)) { DogtagSummaryText.Text="暂无可导出的狗牌记录。"; return; }
        var picker=new Microsoft.Win32.SaveFileDialog { Title="导出全部狗牌记录",Filter="JSON Lines|*.jsonl",FileName="HoverHub-dogtags.jsonl" };
        if(picker.ShowDialog()!=true) return;
        try { File.Copy(dogtagJournal.FilePath,picker.FileName,true); DogtagSummaryText.Text="全部狗牌记录已导出。"; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { DogtagSummaryText.Text="导出失败："+ex.Message; }
    }
    private void RegisterDogtagCommands()
    {
        router.Register("dogtags.status","本地玩家狗牌状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"狗牌状态",new { enabled=preferences.DogtagsEnabled,total=dogtagJournal?.Total??0,primed=dogtagPrimed,recent=dogtagJournal?.Recent.TakeLast(100).Reverse().ToArray(),error=dogtagJournal?.Error }),ct));
    }
}
