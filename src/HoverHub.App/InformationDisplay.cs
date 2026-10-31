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
    private InformationOverlayWindow? informationWindow;
    private readonly DispatcherTimer informationTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer informationSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly Dictionary<string, string> observedMusic = [];
    private bool musicPrimed, updatingInformation, informationReady;
    private string historyRenderKey = "";
    private sealed record InfoChoice(string Id, string Label);
    private string InformationHistoryPath => Path.Combine(FileLog.DirectoryPath, "information-history.json");
    private void InitializeInformation()
    {
        preferences.InformationVisible = Math.Clamp(preferences.InformationVisible, 1, 5);
        if (!double.IsFinite(preferences.InformationSeconds) || preferences.InformationSeconds is < 1 or > 120) preferences.InformationSeconds = 6;
        preferences.InformationRules ??= [];
        foreach (string category in new[] { "system", "music", "operation", "manual" })
            if (!preferences.InformationRules.TryGetValue(category, out var rule) || !rule.IsValid) preferences.InformationRules[category] = new(category is "music" or "manual" ? "important" : "basic", preferences.InformationSeconds);
        try { if (preferences.StoreInformationHistory && File.Exists(InformationHistoryPath) && new FileInfo(InformationHistoryPath).Length <= 2 * 1024 * 1024) information.Restore(JsonSerializer.Deserialize<InformationEntry[]>(File.ReadAllText(InformationHistoryPath)) ?? []); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        informationTimer.Tick += (_, _) => RenderInformation();
        informationSaveTimer.Tick += (_, _) => { informationSaveTimer.Stop(); preferences.Save(); SaveInformationHistory(); };
        LocationChanged += (_, _) => RenderInformation(); SizeChanged += (_, _) => RenderInformation();
        IsVisibleChanged += (_, _) => RenderInformation();
        informationReady = true; UpdateInformationControls();
        informationTimer.Start();
    }
    private InformationRule RuleFor(string category, string source) => preferences.InformationRules.GetValueOrDefault(source)
        ?? preferences.InformationRules.GetValueOrDefault(category) ?? new("basic", preferences.InformationSeconds);
    private InformationEntry PublishInformation(string category, string source, string title, string body, InformationRule? forced = null)
    {
        var rule = forced ?? RuleFor(category, source);
        var entry = information.Publish(category, source, title, body, rule, DateTimeOffset.UtcNow);
        if (rule.Level == "basic") { if (IsVisible) PulseEdge(); else pendingNotificationPulse = true; }
        if (rule.Level != "ignore") unreadActivity = preferences.Module != "activity" || preferences.Compact;
        informationSaveTimer.Stop(); informationSaveTimer.Start();
        UpdateInformationControls(); RenderInformation(); return entry;
    }
    private void ObserveMusicInformation(MediaState[] states)
    {
        foreach (var state in states)
        {
            string track = string.Join('\u001f', state.Title, state.Artist, state.Album);
            bool changed = observedMusic.TryGetValue(state.Id, out string? before) ? track != before : musicPrimed;
            observedMusic[state.Id] = track;
            if (changed && state.Title.Length > 0 && (state.Playback == "Playing" || state.Id == SummaryMedia()?.Id))
                PublishInformation("music", "music:" + state.App, state.Title, state.Artist.Length > 0 ? state.Artist : "媒体曲目已更新");
        }
        foreach (string id in observedMusic.Keys.Where(id => !states.Any(x => x.Id == id)).ToArray()) observedMusic.Remove(id);
        musicPrimed = true;
    }
    private void RenderInformation()
    {
        if (!informationReady || closing) return;
        var entries = information.Active(DateTimeOffset.UtcNow, preferences.InformationVisible, IsVisible && !editingLayout);
        if (!IsVisible || editingLayout || entries.Length == 0) informationWindow?.Hide();
        else
        {
            if (informationWindow == null)
            {
                var window = new InformationOverlayWindow(id => { information.Dismiss(id); RenderInformation(); QueueInformationSave(); });
                nint tracked = 0;
                window.SourceInitialized += (_, _) => { tracked = new System.Windows.Interop.WindowInteropHelper(window).Handle; foreground?.Track(tracked); };
                window.Closed += (_, _) => foreground?.Untrack(tracked);
                informationWindow = window;
            }
            informationWindow.Present(this, entries, preferences.WindowOpacityPercent, preferences.CornerPercent);
        }
        if (preferences.DisplayMode == "expanded" && preferences.Module == "activity") RenderInformationHistory();
    }
    private void RenderInformationHistory()
    {
        string level = (InformationFilter.SelectedItem as InfoChoice)?.Id ?? "all";
        var entries = information.History.Where(x => level == "all" || x.Level == level).Reverse().Take(60).ToArray();
        string key = level + string.Join('|', entries.Select(x => x.Id + ":" + x.Count + ":" + x.Dismissed));
        if (key == historyRenderKey) return; historyRenderKey = key; InformationHistoryList.Children.Clear();
        foreach (var entry in entries)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            panel.Children.Add(new TextBlock { Text = $"{entry.Created.ToLocalTime():MM-dd HH:mm:ss} · {(entry.Level == "important" ? "重要" : entry.Level == "ignore" ? "忽略" : "基础")} · {entry.Source}", FontSize = 10, Foreground = (Brush)FindResource("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(new TextBlock { Text = entry.Title + (entry.Count > 1 ? $" ×{entry.Count}" : ""), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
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
            .Concat(information.History.Select(x => new InfoChoice(x.Source, x.Source)).DistinctBy(x => x.Id)).DistinctBy(x => x.Id).ToArray();
        InformationSource.ItemsSource = choices; InformationSource.SelectedItem = choices.FirstOrDefault(x => x.Id == selected) ?? choices[0];
        InformationLevel.ItemsSource = new[] { new InfoChoice("basic", "基础 · 流光"), new InfoChoice("important", "重要 · 小胶囊"), new InfoChoice("ignore", "忽略 · 不提醒") };
        if (InformationFilter.ItemsSource == null)
        { InformationFilter.ItemsSource = new[] { new InfoChoice("all", "全部历史"), new InfoChoice("basic", "基础信息"), new InfoChoice("important", "重要信息"), new InfoChoice("ignore", "忽略信息") }; InformationFilter.SelectedIndex = 0; }
        SyncInformationRule(); InformationMaxSlider.Value = preferences.InformationVisible;
        InformationStoreButton.Content = preferences.StoreInformationHistory ? "保存本机历史：开启" : "保存本机历史：关闭";
        NotificationContentButton.Content = preferences.NotificationContent ? "通知正文与本机历史：开启" : "通知正文读取：关闭（仅显示来源）";
        updatingInformation = false;
    }
    private void SyncInformationRule()
    {
        if (InformationSource.SelectedItem is not InfoChoice source) return;
        string category = information.History.LastOrDefault(x => x.Source == source.Id)?.Category ?? source.Id.Split(':')[0]; var rule = RuleFor(category, source.Id);
        InformationLevel.SelectedValue = rule.Level; InformationDurationSlider.Value = rule.Seconds;
        InformationDurationLabel.Text = $"此来源滞留 {rule.Seconds:F0} 秒";
        InformationMaxLabel.Text = $"同时显示 {preferences.InformationVisible} 条（更多排队）";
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
        InformationDurationLabel.Text = $"此来源滞留 {InformationDurationSlider.Value:F0} 秒"; InformationMaxLabel.Text = $"同时显示 {preferences.InformationVisible} 条（更多排队）";
        QueueInformationSave(); RenderInformation();
    }
    private void InformationFilterChanged(object sender, SelectionChangedEventArgs e) { if (informationReady) { historyRenderKey = ""; RenderInformationHistory(); } }
    private async void InformationToggleClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string command }) await ExecuteAsync(command, new { value = (command == "information.store" ? preferences.StoreInformationHistory : preferences.NotificationContent) ? "off" : "on" }); }
    private void CleanupInformation()
    { informationTimer.Stop(); informationSaveTimer.Stop(); preferences.Save(); SaveInformationHistory(); informationWindow?.Close(); }
}
