using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly InformationCenter information = new();
    private readonly DispatcherTimer informationTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer informationSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly Dictionary<string, string> observedMusic = [];
    private string observedMusicSelection = "";
    private bool musicPrimed, updatingInformation, informationReady;
    private string historyRenderKey = "";
    private sealed record InfoChoice(string Id, string Label);
    private string InformationHistoryPath => Path.Combine(FileLog.DirectoryPath, "information-history.json");
    private void InitializeInformation()
    {
        preferences.InformationVisible = 1;
        if (!double.IsFinite(preferences.InformationSeconds) || preferences.InformationSeconds is < 1 or > 120) preferences.InformationSeconds = 6;
        preferences.InformationRules ??= [];
        foreach (string category in new[] { "system", "music", "operation", "manual" })
            if (!preferences.InformationRules.TryGetValue(category, out var rule) || !rule.IsValid) preferences.InformationRules[category] = new(category is "music" or "manual" ? "important" : "basic", preferences.InformationSeconds);
        try { if (preferences.StoreInformationHistory && File.Exists(InformationHistoryPath) && new FileInfo(InformationHistoryPath).Length <= 24 * 1024 * 1024) information.Restore(JsonSerializer.Deserialize<InformationEntry[]>(File.ReadAllText(InformationHistoryPath)) ?? []); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        information.RemoveLegacyFeedback();
        informationTimer.Tick += (_, _) => RenderInformation();
        informationSaveTimer.Tick += (_, _) => { informationSaveTimer.Stop(); preferences.Save(); SaveInformationHistory(); };
        LocationChanged += (_, _) => { if(hudMorph?.Running!=true) RenderInformation(); };
        SizeChanged += (_, _) => { if(hudMorph?.Running!=true) RenderInformation(); };
        IsVisibleChanged += (_, _) => RenderInformation();
        informationReady = true; UpdateInformationControls();
        informationTimer.Start();
    }
    private InformationRule RuleFor(string category, string source) => preferences.InformationRules.GetValueOrDefault(source)
        ?? preferences.InformationRules.GetValueOrDefault(category) ?? new("basic", preferences.InformationSeconds);
    private InformationEntry PublishInformation(string category, string source, string title, string body, InformationRule? forced = null, bool deferPresentation = false)
    {
        var rule = forced ?? RuleFor(category, source);
        if (category is "music" or "volume" or "system-state" or "kill")
            foreach (var old in information.History.Where(x => x.Category == category)) { old.Unread = false; old.Dismissed = true; }
        var entry = information.Publish(category, source, title, body, rule, DateTimeOffset.UtcNow);
        if(preferences.CopilotEnabled&&preferences.CopilotNotificationVoice&&NotificationSpeech.Build(entry,preferences.NotificationContent,preferences.CopilotVoiceLocale,DateTimeOffset.UtcNow) is{} voice)copilotQueue.Submit(voice);
        if (category is "music" or "volume" or "system-state" or "kill") entry.Expires = DateTimeOffset.UtcNow.AddSeconds(rule.Seconds);
        if (rule.Level == "basic" && !preferences.AmbientEnabled && !preferences.InformationQuiet && !IsVisible) pendingNotificationPulse = true;
        if (rule.Level != "ignore") unreadActivity = preferences.Module != "activity" || preferences.Compact;
        informationSaveTimer.Stop(); informationSaveTimer.Start();
        if (rule.Level != "ignore") hudPresentation.Submit(entry.Id, entry.Category, entry.Source, entry.Title, entry.Body, rule.Level == "important", rule.Seconds, DateTimeOffset.UtcNow);
        UpdateInformationControls(); if(!deferPresentation) RenderInformation(); return entry;
    }
    private void ObserveMusicInformation(MediaState[] states)
    {
        SynchronizeMusicViewModels(states);
        var current = SummaryMedia();
        foreach(var notice in hudPresentation.Items.Where(x=>x.Category=="music").ToArray())
        {
            if(hudMusicBindings.TryGetValue(notice.Id,out var binding) && (current?.Id!=binding.Session || current.Title!=binding.Title || current.Artist!=binding.Artist))
            {hudPresentation.Remove(notice.Id);if(unifiedNotice?.Id==notice.Id && current?.Title.Length is not >0){unifiedNotice=null;hudDetail=false;}}
        }
        string? changedId = musicPrimed && current?.Id != observedMusicSelection && current?.Title.Length > 0 ? current.Id : null;
        foreach (var state in states)
        {
            string track = string.Join('\u001f', state.Title, state.Artist, state.Album);
            bool changed = observedMusic.TryGetValue(state.Id, out string? before) ? track != before : musicPrimed;
            observedMusic[state.Id] = track;
            if (changed && state.Title.Length > 0 && state.Id == current?.Id) changedId = state.Id;
        }
        if (changedId != null && current != null)
        {
            var entry = PublishInformation("music", "music:" + current.App, current.Title, current.Artist, deferPresentation:true);
            hudMusicBindings[entry.Id]=(current.Id,current.Title,current.Artist);
            foreach(var id in hudMusicBindings.Keys.Where(x=>!hudPresentation.Items.Any(n=>n.Id==x)).ToArray())hudMusicBindings.Remove(id);
            RefreshUnifiedHud();
            if (entry.Level != "ignore") _ = UpdateHudArtworkAsync(current, entry.Id);
        }
        foreach (string id in observedMusic.Keys.Where(id => !states.Any(x => x.Id == id)).ToArray()) observedMusic.Remove(id);
        musicPrimed = true;
        observedMusicSelection = current?.Id ?? "";
    }
    private void RenderInformation()
    {
        if (!informationReady || closing) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var old in information.History.Where(x => x.Expires <= now))
        { old.Dismissed = true; if (old.Category is "music" or "volume" or "system-state" or "kill") old.Unread = false; }
        RefreshUnifiedHud();UpdateMusicDetail();
        if (unifiedNotice is { } notice && information.History.FirstOrDefault(x => x.Id == notice.Id) is { } displayed)
        { displayed.Shown ??= now; if (displayed.Category is not ("music" or "volume" or "system-state")) displayed.Expires = notice.Until; }
        if (preferences.DisplayMode == "expanded" && preferences.Module == "activity") RenderInformationHistory();
    }
    private void RenderInformationHistory()
    {
        string level = (InformationFilter.SelectedItem as InfoChoice)?.Id ?? "all";
        var entries = information.History.Where(x => level == "all" || x.Level == level).Reverse().Take(60).ToArray();
        string key = level + string.Join('|', entries.Select(x => x.Id + ":" + x.Count + ":" + x.Dismissed + ":" + x.Unread));
        if (key == historyRenderKey) return; historyRenderKey = key; InformationHistoryList.Children.Clear();
        foreach (var entry in entries)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            panel.Children.Add(new TextBlock { Text = $"{entry.Created.ToLocalTime():MM-dd HH:mm:ss} · {(entry.Level == "important" ? "重要" : entry.Level == "ignore" ? "忽略" : "基础")} · {(entry.Category=="music"?MusicSessionState.SourceLabel(entry.Source):NotificationText.Source(entry.Source,entry.Title))}", FontSize = 10, Foreground = (Brush)FindResource("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(new TextBlock { Text = entry.Title + (entry.Count > 1 ? $" ×{entry.Count}" : ""), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            if (entry.Unread)
            {
                var read = new Button { Content = "未读 · 标为已读", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4, 8, 4) };
                read.Click += (_, _) => { entry.Unread = false; information.Dismiss(entry.Id); QueueInformationSave(); RenderInformation(); TickAmbient(); }; panel.Children.Add(read);
            }
            if (entry.Body.Length > 0) panel.Children.Add(new TextBlock { Text = entry.Body, FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("TextSecondary"), Margin = new Thickness(0, 3, 0, 0) });
            var repeat = new Button { Content = "再次显示", Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
            repeat.Click += (_, _) => PublishInformation(entry.Category, entry.Source, entry.Title, entry.Body, new("important", preferences.InformationSeconds)); panel.Children.Add(repeat);
            InformationHistoryList.Children.Add(panel);
        }
        if (entries.Length == 0) InformationHistoryList.Children.Add(new TextBlock { Text = "暂无此类信息", Foreground = (Brush)FindResource("Muted") });
    }
    private void UpdateInformationControls()
    {
        if (!informationReady) return; updatingInformation = true;
        string selected = (InformationSource.SelectedItem as InfoChoice)?.Id ?? "system";
        var choices = new[] { new InfoChoice("system", "所有系统通知（默认）"), new InfoChoice("music", "所有音乐／媒体换曲（默认）"), new InfoChoice("operation", "操作结果（默认）"), new InfoChoice("manual", "手动信息（默认）") }
            .Concat(information.History.Select(x => new InfoChoice(x.Source, x.Category=="music"?MusicSessionState.SourceLabel(x.Source):NotificationText.Source(x.Source,x.Title))).DistinctBy(x => x.Id)).DistinctBy(x => x.Id).ToArray();
        InformationSource.ItemsSource = choices; InformationSource.SelectedItem = choices.FirstOrDefault(x => x.Id == selected) ?? choices[0];
        InformationLevel.ItemsSource = new[] { new InfoChoice("basic", "基础 · HUD 摘要与流光"), new InfoChoice("important", "重要 · HUD 优先摘要"), new InfoChoice("ignore", "忽略 · 不提醒") };
        if (InformationFilter.ItemsSource == null)
        { InformationFilter.ItemsSource = new[] { new InfoChoice("all", "全部历史"), new InfoChoice("basic", "基础信息"), new InfoChoice("important", "重要信息"), new InfoChoice("ignore", "忽略信息") }; InformationFilter.SelectedIndex = 0; }
        SyncInformationRule(); InformationMaxSlider.Value = preferences.InformationVisible;
        InformationStoreButton.Content = preferences.StoreInformationHistory ? "保存本机历史：开启" : "保存本机历史：关闭";
        NotificationContentButton.Content = preferences.NotificationContent ? "读取通知标题和正文：开启" : "读取通知标题和正文：关闭（仅应用来源）";
        updatingInformation = false;
    }
    private void SyncInformationRule()
    {
        if (InformationSource.SelectedItem is not InfoChoice source) return;
        string category = information.History.LastOrDefault(x => x.Source == source.Id)?.Category ?? source.Id.Split(':')[0]; var rule = RuleFor(category, source.Id);
        InformationLevel.SelectedValue = rule.Level; InformationDurationSlider.Value = rule.Seconds;
        InformationDurationLabel.Text = $"此来源滞留 {rule.Seconds:F0} 秒";
        InformationMaxLabel.Text = "独立信息卡 · 边缘提示与数据胶囊并存";
    }
    private void QueueInformationSave() { informationSaveTimer.Stop(); informationSaveTimer.Start(); }
    private void SaveInformationHistory()
    {
        if (!preferences.StoreInformationHistory) return;
        try { Directory.CreateDirectory(FileLog.DirectoryPath); File.WriteAllText(InformationHistoryPath + ".tmp", JsonSerializer.Serialize(information.History)); File.Move(InformationHistoryPath + ".tmp", InformationHistoryPath, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    private void InformationSourceChanged(object sender, SelectionChangedEventArgs e)
    { if (!updatingInformation && informationReady) { updatingInformation = true; SyncInformationRule(); updatingInformation = false; } }
    private void InformationRuleChanged(object sender, SelectionChangedEventArgs e) => SaveInformationEditor();
    private void InformationValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => SaveInformationEditor();
    private void SaveInformationEditor()
    {
        if (updatingInformation || !informationReady || InformationSource.SelectedItem is not InfoChoice source || InformationLevel.SelectedItem is not InfoChoice level) return;
        preferences.InformationVisible = (int)InformationMaxSlider.Value;
        preferences.InformationRules[source.Id] = new(level.Id, InformationDurationSlider.Value);
        InformationDurationLabel.Text = $"此来源滞留 {InformationDurationSlider.Value:F0} 秒"; InformationMaxLabel.Text = "独立信息卡 · 边缘提示与数据胶囊并存";
        QueueInformationSave(); RenderInformation();
    }
    private void InformationFilterChanged(object sender, SelectionChangedEventArgs e) { if (informationReady) { historyRenderKey = ""; RenderInformationHistory(); } }
    private async void InformationToggleClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string command }) await ExecuteAsync(command, new { value = (command == "information.store" ? preferences.StoreInformationHistory : preferences.NotificationContent) ? "off" : "on" }); }
    private void CleanupInformation()
    { informationTimer.Stop(); informationSaveTimer.Stop(); capsuleHoverTimer.Stop(); capsuleLeaveTimer.Stop(); preferences.Save(); SaveInformationHistory();  }
}
