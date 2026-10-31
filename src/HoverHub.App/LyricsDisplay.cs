using System.Windows;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly DispatcherTimer lyricsTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private NeteaseLyricsClient? lyricsClient;
    private readonly NeteaseNativeTimeline neteaseNative = new();
    private string lyricsTimelineSource = "none";
    private readonly NeteaseQueueSource neteaseQueue = new();
    private string? lyricsSourceKey;
    private CancellationTokenSource? lyricsRequest;
    private NeteaseTrack? lyricsTrack;
    private LyricsDocument lyricsDocument = new("off", []);
    private MediaTimeline? lyricsTimeline;
    private string? lyricsSession;
    private int lyricIndex = int.MinValue;
    private string lyricSummary = "";
    private long lyricTicks;

    private void InitializeLyrics()
    {
        media.LyricsTracking = preferences.ShowLyrics;
        media.TimelineChanged += LyricsTimelineChanged;
        lyricsTimer.Tick += (_, _) => { lyricTicks++; RenderLyricLine(); };
        LyricsPanel.Visibility = preferences.ShowLyrics ? Visibility.Visible : Visibility.Collapsed;
        LyricsHint.Text = "等待网易云音乐播放歌曲";
    }

    private void RegisterLyricsCommands()
    {
        router.Register("ui.lyrics", "开启或关闭网易云歌词（读取本地播放队列，按歌曲 ID 获取歌词）", (r, ct) => OnUi(r, () =>
        {
            string? value = r.String("value");
            if (value is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 on 或 off。");
            preferences.ShowLyrics = value == "on";
            media.LyricsTracking = preferences.ShowLyrics;
            preferences.Save(); UpdatePreferenceLabels(); UpdateLyricsForMedia();
            UpdateSummary(); ResizeAppearance(false);
            return CommandResult.Ok(r, preferences.ShowLyrics ? "网易云歌词已开启；使用客户端播放队列中的歌曲 ID。" : "歌词已关闭，歌词读取、请求和刷新已停止。");
        }, ct));
        router.Register("lyrics.status", "读取歌词来源、状态及资源计数", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "歌词状态", new
        {
            enabled = preferences.ShowLyrics, state = lyricsDocument.State, provider = "网易云音乐", session = lyricsSession,
            songId = lyricsTrack?.Id, track = lyricsTrack?.Title, lineCount = lyricsDocument.Lines.Length,
            queueReads = neteaseQueue.Reads, queueTracks = neteaseQueue.TrackCount,
            timelineSource = lyricsTimelineSource, nativeSync = preferences.NeteaseNativeSync, nativeState = neteaseNative.State,
            synchronized = lyricsTimeline != null && lyricsDocument.State == "synced",
            positionSeconds = lyricsTimeline?.At(DateTimeOffset.UtcNow), durationSeconds = lyricsTimeline?.Duration,
            timerActive = lyricsTimer.IsEnabled, refreshIntervalMs = 250, ticks = lyricTicks,
            requests = lyricsClient?.Requests ?? 0, responseBytes = lyricsClient?.ResponseBytes ?? 0, cacheEntries = lyricsClient?.CacheEntries ?? 0
        }), ct));
        router.Register("ui.lyrics.native", "开关网易云本地只读进度适配", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 on 或 off。");
            preferences.NeteaseNativeSync = r.String("value") == "on"; preferences.Save();
            if (!preferences.NeteaseNativeSync) neteaseNative.Dispose();
            UpdateLyricsForMedia(); ResizeAppearance(false); UpdatePreferenceLabels(); return CommandResult.Ok(r, "网易云进度偏好已保存。");
        }, ct));
    }

    private MediaState? LyricsMedia()
    {
        var candidates = mediaStates.Where(x => (x.App.Equals("cloudmusic.exe", StringComparison.OrdinalIgnoreCase) ||
            x.App.EndsWith("\\cloudmusic.exe", StringComparison.OrdinalIgnoreCase)) &&
            !string.IsNullOrWhiteSpace(x.Title) && !string.IsNullOrWhiteSpace(x.Artist)).ToArray();
        return candidates.FirstOrDefault(x => x.Current) ?? candidates.FirstOrDefault(x => x.Playback == "Playing") ?? candidates.FirstOrDefault();
    }
    private MediaState? SummaryMedia()
    {
        string? id = MediaPriority.Select(mediaStates.Select(x => new MediaCandidate(x.Id, x.App, x.Playback == "Playing", x.Current)), preferences.PreferredMediaApp, preferredMediaSession);
        return mediaStates.FirstOrDefault(x => x.Id == id);
    }
    private bool LyricsVisible => preferences.ShowLyrics && IsVisible && !editingLayout &&
        (preferences.DisplayMode == "expanded" && preferences.Module == "media" ||
         preferences.DisplayMode == "capsule" && CapsuleShowsLyrics);

    private void UpdateLyricsForMedia()
    {
        LyricsPanel.Visibility = preferences.ShowLyrics ? Visibility.Visible : Visibility.Collapsed;
        var current = preferences.ShowLyrics ? LyricsMedia() : null;
        if (current == null)
        {
            lyricsRequest?.Cancel(); lyricsRequest?.Dispose(); lyricsRequest = null;
            lyricsTrack = null; lyricsSession = null; lyricsTimeline = null; lyricSummary = ""; lyricsSourceKey = null;
            neteaseNative.Dispose(); lyricsTimelineSource = "none";
            lyricsDocument = new(preferences.ShowLyrics ? "waiting" : "off", []);
            RenderLyricsDocument(); return;
        }
        lyricsSession = current.Id;
        lyricsTimeline = ReadLyricsTimeline(current);
        string sourceKey = string.Join("\u001f", current.Id, current.Title, current.Artist, current.Album, neteaseQueue.Version);
        if (sourceKey == lyricsSourceKey) { RenderLyricsDocument(); return; }
        lyricsRequest?.Cancel(); lyricsRequest?.Dispose();
        lyricsRequest = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        lyricsSourceKey = sourceKey; lyricsTrack = null; lyricSummary = ""; lyricsDocument = new("resolving", []);
        RenderLyricsDocument();
        lyricsClient ??= new NeteaseLyricsClient();
        _ = LoadLyricsAsync(current, sourceKey, lyricsRequest.Token);
    }

    private async Task LoadLyricsAsync(MediaState current, string sourceKey, CancellationToken token)
    {
        try
        {
            var track = await Task.Run(() => neteaseQueue.ResolveAsync(current.Title, current.Artist, current.Album, token), token);
            if (token.IsCancellationRequested || closing || !preferences.ShowLyrics || sourceKey != lyricsSourceKey) return;
            if (track == null) { lyricsDocument = new("unresolved", []); RenderLyricsDocument(); ResizeAppearance(false); return; }
            lyricsTrack = track; lyricsDocument = new("loading", []); RenderLyricsDocument();
            lyricsTimeline = ReadLyricsTimeline(current);
            var result = await lyricsClient!.GetAsync(track.Id, token);
            if (token.IsCancellationRequested || closing || !preferences.ShowLyrics || sourceKey != lyricsSourceKey) return;
            lyricsDocument = result; RenderLyricsDocument(); UpdateSummary(); ResizeAppearance(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            FileLog.Write("lyrics", ex.GetType().Name); // Do not write song history or lyric text to logs.
            if (!token.IsCancellationRequested && !closing && sourceKey == lyricsSourceKey)
            { lyricsDocument = new(lyricsTrack == null ? "queue_unavailable" : "unavailable", []); RenderLyricsDocument(); ResizeAppearance(false); }
        }
    }

    private void LyricsTimelineChanged() => Dispatcher.BeginInvoke(UpdateLyricsTimeline);
    private void UpdateLyricsTimeline()
    {
        if (!LyricsVisible || lyricsSession == null || closing) return;
        var current = LyricsMedia();
        var timeline = current == null ? null : ReadLyricsTimeline(current);
        if (timeline != lyricsTimeline)
        {
            bool changedAvailability = (timeline == null) != (lyricsTimeline == null);
            lyricsTimeline = timeline;
            if (changedAvailability) { RenderLyricsDocument(); ResizeAppearance(false); }
            else RenderLyricLine();
        }
        UpdateLyricsActivity();
    }

    private void RenderLyricsDocument()
    {
        string hint = lyricsDocument.State switch
        {
            "off" => "歌词已关闭", "waiting" => "等待网易云音乐播放歌曲",
            "resolving" => "正在读取网易云播放队列…", "loading" => "正在按歌曲 ID 获取网易云歌词…",
            "synced" when lyricsTimeline != null => lyricsTimelineSource == "netease-native" ? "同步歌词 · 网易云本地进度" : "同步歌词 · 系统媒体进度",
            "synced" => "网易云未提供播放进度，显示完整歌词", "plain" => "文本歌词（无时间轴）· 网易云音乐",
            "instrumental" => "暂无歌词／纯音乐 · 网易云音乐", "not_found" => "网易云暂未提供该歌曲歌词",
            "unresolved" => "无法在网易云队列中唯一确定歌曲，暂不显示歌词",
            "queue_unavailable" => "无法读取网易云播放队列，请确认客户端已启动",
            "rate_limited" => "歌词源繁忙，请稍后关闭再开启歌词", "timeout" => "歌词查询超时，可稍后关闭再开启重试",
            _ => "歌词源暂不可用，音乐控制不受影响"
        };
        LyricsHint.Text = lyricsTrack == null ? hint : lyricsTrack.Title + "\n" + hint;
        bool timed = lyricsDocument.State == "synced" && lyricsTimeline != null;
        bool plain = lyricsDocument.State == "plain" || lyricsDocument.State == "synced" && !timed;
        SyncedLyricsPanel.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
        PlainLyricsScroll.Visibility = plain ? Visibility.Visible : Visibility.Collapsed;
        PlainLyricsText.Text = plain ? (lyricsDocument.PlainText.Length > 0 ? lyricsDocument.PlainText :
            string.Join("\n", lyricsDocument.Lines.Select(x => x.Text))) : "";
        lyricIndex = int.MinValue;
        if (!timed) lyricSummary = "";
        RenderLyricLine(); UpdateLyricsActivity();
    }

    private void RenderLyricLine()
    {
        if (lyricsTimeline == null || lyricsDocument.State != "synced") return;
        int index = Lrc.FindLine(lyricsDocument.Lines, lyricsTimeline.At(DateTimeOffset.UtcNow));
        if (index == lyricIndex) return;
        lyricIndex = index;
        string At(int i) => i >= 0 && i < lyricsDocument.Lines.Length ? lyricsDocument.Lines[i].Text : "";
        PreviousLyric.Text = At(index - 1);
        lyricSummary = index < 0 ? "♪ 前奏" : string.IsNullOrWhiteSpace(At(index)) ? "♪ 间奏" : At(index);
        CurrentLyric.Text = lyricSummary; CurrentLyric.ToolTip = lyricSummary;
        NextLyric.Text = At(index + 1);
        UpdateSummary();
    }

    private void UpdateLyricsActivity()
    {
        bool run = LyricsVisible && lyricsTimeline is { Playing: true } && lyricsDocument.State == "synced";
        if (run && !lyricsTimer.IsEnabled) lyricsTimer.Start();
        else if (!run) lyricsTimer.Stop();
    }
    private async void LyricsClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.lyrics", new { value = preferences.ShowLyrics ? "off" : "on" });
    private async void NativeLyricsClick(object sender, RoutedEventArgs e) => await ExecuteAsync("ui.lyrics.native", new { value = preferences.NeteaseNativeSync ? "off" : "on" });
    private MediaTimeline? ReadLyricsTimeline(MediaState current)
    {
        var timeline = media.ReadTimeline(current.Id); lyricsTimelineSource = timeline != null ? "smtc" : "none";
        if (timeline == null && preferences.NeteaseNativeSync && lyricsTrack is { } track)
        {
            timeline = neteaseNative.Read(track.Id, current.Playback == "Playing");
            if (timeline != null) lyricsTimelineSource = "netease-native";
        }
        return timeline;
    }
    private void CleanupLyrics()
    {
        lyricsTimer.Stop(); lyricsRequest?.Cancel(); lyricsRequest?.Dispose();
        media.TimelineChanged -= LyricsTimelineChanged; lyricsClient?.Dispose(); neteaseNative.Dispose();
    }
}
