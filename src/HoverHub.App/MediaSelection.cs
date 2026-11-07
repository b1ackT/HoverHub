using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private const string LocalMediaApp = "hoverhub:local";
    private string? preferredMediaSession;
    private bool updatingMediaChoices, updatingCapsuleChoices;
    private IReadOnlyList<MediaChoice> musicSessionChoices=[];
    private string musicChoiceKey="";
    private System.Windows.Input.ICommand? selectMusicSession;
    private void ConfigureMusicSessionPicker(MusicCardView card)
    {
        selectMusicSession??=new MediaSessionSelectionCommand(async id=>
        {
            if(id=="")await ExecuteAsync("media.priority",new{app=""});
            else await ExecuteAsync("media.priority",new{session=id});
        });
        card.SessionChoices=musicSessionChoices;card.SelectedSessionId=preferredMediaSession??"";card.SelectSessionCommand=selectMusicSession;
    }
    private sealed record MediaChoice(string Id, string App, string Label);
    private sealed record CapsuleChoice(string Id, string Label);
    private bool CapsuleUsesHud => UseModularCapsule || preferences.CapsuleContent is "hud" or "combined";
    private bool UseLocalVideoSummary => videoPath != null && (preferences.PreferredMediaApp == LocalMediaApp ||
        preferences.PreferredMediaApp.Length == 0 && (videoReady && !paused || SummaryMedia() == null));
    private bool CapsuleShowsLyrics => preferences.ShowLyrics && (UseModularCapsule ? Widgets.Any(x => x.Kind == "lyrics") : preferences.CapsuleContent is "lyrics" or "combined") &&
        !UseLocalVideoSummary && SummaryMedia()?.Id == lyricsSession;

    private void InitializeMediaSelection()
    {
        if (preferences.CapsuleContent is not ("lyrics" or "media" or "hud" or "combined")) preferences.CapsuleContent = "lyrics";
        preferences.ShowMetrics = CapsuleUsesHud;
        updatingCapsuleChoices = true;
        CapsuleContentSelector.ItemsSource = new[] { new CapsuleChoice("lyrics", "滚动歌词（无歌词时显示歌曲）"), new CapsuleChoice("media", "媒体标题"), new CapsuleChoice("hud", "系统 HUD"), new CapsuleChoice("combined", "歌词／媒体 + 系统 HUD") };
        CapsuleContentSelector.SelectedValue = preferences.CapsuleContent; updatingCapsuleChoices = false;
        UpdateMediaChoices();
    }
    private void UpdateMediaChoices()
    {
        updatingMediaChoices = true;
        var choices = new List<MediaChoice> { new("", "", "自动 · 正在播放优先") };
        choices.AddRange(mediaStates.Select(x => new MediaChoice(x.Id, x.App, $"{PlaybackLabel(x.Playback)} · {x.Music.DisplayTitle} · {x.Music.Source}")));
        if (videoPath != null) choices.Add(new(LocalMediaApp, LocalMediaApp, "HoverHub 本地视频"));
        if (preferences.PreferredMediaApp.Length > 0 && !choices.Any(x => x.App == preferences.PreferredMediaApp))
            choices.Add(new("unavailable", preferences.PreferredMediaApp, "暂未连接 · " + MusicSessionState.SourceLabel(preferences.PreferredMediaApp)));
        string key=(preferredMediaSession??"")+"|"+preferences.PreferredMediaApp+"|"+string.Join('|',choices.Select(x=>x.Id+":"+x.Label));
        if(key==musicChoiceKey){updatingMediaChoices=false;return;}
        musicChoiceKey=key;musicSessionChoices=choices;
        MediaPrioritySelector.ItemsSource = choices;
        MediaPrioritySelector.SelectedItem = choices.FirstOrDefault(x => x.Id == preferredMediaSession)
            ?? choices.FirstOrDefault(x => x.App == preferences.PreferredMediaApp) ?? choices[0];
        updatingMediaChoices = false;
        foreach(var card in mediaSessionCards.Values)ConfigureMusicSessionPicker(card);
        foreach(var card in UnifiedHudHost.Children.OfType<MusicCardView>())ConfigureMusicSessionPicker(card);
    }
    private void RegisterMediaSelectionCommands()
    {
        router.Register("media.priority", "选择优先媒体会话或播放器；空 app 恢复自动", (r, ct) => OnUi(r, () =>
        {
            if (r.String("session") is string id)
            {
                var state = mediaStates.FirstOrDefault(x => x.Id == id);
                if (state == null) return CommandResult.Fail(r, "stale_session", "会话已结束，请刷新后选择。");
                preferredMediaSession = id; preferences.PreferredMediaApp = state.App;
            }
            else if (r.String("app") is string app && app.Length <= 1024)
            { preferences.PreferredMediaApp = app; preferredMediaSession = null; }
            else return CommandResult.Fail(r, "invalid_arguments", "请提供 session 或 app。");
            preferences.Save(); UpdateMediaChoices(); ObserveMusicInformation(mediaStates); UpdateLyricsForMedia(); UpdateSummary();
            return CommandResult.Ok(r, "媒体优先级已保存；暂停或退出后自动回退到正在播放的媒体。");
        }, ct));
        router.Register("ui.capsule.content", "选择 lyrics、media、hud、combined 胶囊内容", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("lyrics" or "media" or "hud" or "combined")) return CommandResult.Fail(r, "invalid_arguments", "未知胶囊内容。");
            preferences.CapsuleContent = r.String("value")!; preferences.ShowMetrics = CapsuleUsesHud;
            preferences.Save(); InitializeMediaSelection(); UpdateSummary(); UpdatePreferenceLabels();
            return CommandResult.Ok(r, "胶囊内容已保存。");
        }, ct));
    }
    private async void MediaPriorityChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updatingMediaChoices || MediaPrioritySelector.SelectedItem is not MediaChoice item) return;
        if (mediaStates.Any(x => x.Id == item.Id)) await ExecuteAsync("media.priority", new { session = item.Id });
        else await ExecuteAsync("media.priority", new { app = item.App });
    }
    private async void CapsuleContentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updatingCapsuleChoices && CapsuleContentSelector.SelectedItem is CapsuleChoice item)
            await ExecuteAsync("ui.capsule.content", new { value = item.Id });
    }
}

internal sealed class MediaSessionSelectionCommand(Func<string,Task> execute) : System.Windows.Input.ICommand
{
    public event EventHandler? CanExecuteChanged {add{} remove{}}
    public bool CanExecute(object? parameter)=>parameter is string;
    public async void Execute(object? parameter){if(parameter is string id)await execute(id);}
}
