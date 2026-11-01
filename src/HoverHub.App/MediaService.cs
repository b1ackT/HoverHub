using HoverHub.Core;
using Windows.Media.Control;

namespace HoverHub.App;

internal sealed record MediaState(string Id, string App, string Title, string Artist, string Playback, bool Current,
    bool CanPlay, bool CanPause, bool CanNext, bool CanPrevious, string Album, double Duration);

internal sealed class MediaService : IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private readonly Dictionary<string, GlobalSystemMediaTransportControlsSession> sessions = new();
    private readonly SemaphoreSlim gate = new(1);
    internal event Action? Changed;
    internal bool LyricsTracking { get; set; }
    internal event Action? TimelineChanged;
    internal async Task InitializeAsync()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += SessionsChanged;
        manager.CurrentSessionChanged += CurrentChanged;
    }
    private void SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args) => Changed?.Invoke();
    private void CurrentChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) => Changed?.Invoke();
    private void PlaybackChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) => Changed?.Invoke();
    private void PropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) => Changed?.Invoke();
    private void SessionTimelineChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
    { if (LyricsTracking) TimelineChanged?.Invoke(); }

    internal async Task<MediaState[]> ReadAsync(CancellationToken token = default)
    {
        await gate.WaitAsync(token);
        try
        {
            if (manager == null) return [];
            var available = manager.GetSessions().ToArray();
            // Keep opaque IDs bound to the actual session, never retarget a stale ID by list position.
            foreach (var key in sessions.Where(x => !available.Contains(x.Value)).Select(x => x.Key).ToArray())
            { Unsubscribe(sessions[key]); sessions.Remove(key); }
            foreach (var session in available)
                if (!sessions.Values.Contains(session))
                {
                    sessions.Add(Guid.NewGuid().ToString("N"), session);
                    session.PlaybackInfoChanged += PlaybackChanged;
                    session.MediaPropertiesChanged += PropertiesChanged;
                    session.TimelinePropertiesChanged += SessionTimelineChanged;
                }
            var current = manager.GetCurrentSession();
            var states = new List<MediaState>();
            foreach (var (id, session) in sessions)
            {
                try
                {
                    var properties = await session.TryGetMediaPropertiesAsync().AsTask(token);
                    var info = session.GetPlaybackInfo(); var controls = info.Controls;
                    states.Add(new(id, session.SourceAppUserModelId, properties.Title, properties.Artist,
                        info.PlaybackStatus.ToString(), Equals(current, session), controls.IsPlayEnabled,
                        controls.IsPauseEnabled, controls.IsNextEnabled, controls.IsPreviousEnabled, properties.AlbumTitle,
                        LyricsTracking ? ReadTimelineCore(session)?.Duration ?? 0 : 0));
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { FileLog.Write("media.read", ex.Message); }
            }
            return states.ToArray();
        }
        finally { gate.Release(); }
    }

    internal async Task<CommandResult> ExecuteAsync(CommandRequest request, CancellationToken token)
    {
        if (manager == null) return CommandResult.Fail(request, "unavailable", "系统媒体接口未就绪。");
        await gate.WaitAsync(token);
        try
        {
            string? id = request.String("session");
            var target = id == null ? manager.GetCurrentSession() : sessions.GetValueOrDefault(id);
            if (target == null) return CommandResult.Fail(request, "no_session", "媒体会话不存在或已结束，请刷新列表。");
            if (!manager.GetSessions().Contains(target)) return CommandResult.Fail(request, "stale_session", "目标媒体会话已结束。");
            var controls = target.GetPlaybackInfo().Controls;
            bool supported = request.Command switch
            {
                "media.play" => controls.IsPlayEnabled,
                "media.pause" => controls.IsPauseEnabled,
                "media.toggle" => controls.IsPlayPauseToggleEnabled,
                "media.next" => controls.IsNextEnabled,
                "media.previous" => controls.IsPreviousEnabled,
                _ => false
            };
            if (!supported) return CommandResult.Fail(request, "unsupported", "此播放器当前不支持该操作。");
            var operation = request.Command switch
            {
                "media.play" => target.TryPlayAsync(),
                "media.pause" => target.TryPauseAsync(),
                "media.next" => target.TrySkipNextAsync(),
                "media.previous" => target.TrySkipPreviousAsync(),
                _ => target.TryTogglePlayPauseAsync()
            };
            bool accepted = await operation.AsTask(token);
            return accepted ? CommandResult.Ok(request, "播放器已接受控制请求；播放状态以会话更新为准。")
                : CommandResult.Fail(request, "rejected", "播放器未接受控制请求。");
        }
        finally { gate.Release(); }
    }

    internal async Task<byte[]?> ReadArtworkAsync(string id, string title, string artist, CancellationToken token)
    {
        GlobalSystemMediaTransportControlsSession? target;
        await gate.WaitAsync(token);
        try { target = sessions.GetValueOrDefault(id); }
        finally { gate.Release(); }
        if (target == null) return null;
        var metadata = await target.TryGetMediaPropertiesAsync().AsTask(token);
        if (metadata.Title != title || metadata.Artist != artist || metadata.Thumbnail == null) return null;
        using var stream = await metadata.Thumbnail.OpenReadAsync().AsTask(token);
        if (stream.Size is 0 or > 2 * 1024 * 1024) return null;
        using var reader = new Windows.Storage.Streams.DataReader(stream);
        uint length = (uint)stream.Size;
        if (await reader.LoadAsync(length).AsTask(token) != length) return null;
        var bytes = new byte[length]; reader.ReadBytes(bytes); return bytes;
    }

    private void Unsubscribe(GlobalSystemMediaTransportControlsSession session)
    { session.PlaybackInfoChanged -= PlaybackChanged; session.MediaPropertiesChanged -= PropertiesChanged; session.TimelinePropertiesChanged -= SessionTimelineChanged; }

    internal MediaTimeline? ReadTimeline(string id)
    {
        if (!LyricsTracking || !gate.Wait(0)) return null;
        try { return sessions.TryGetValue(id, out var session) ? ReadTimelineCore(session) : null; }
        finally { gate.Release(); }
    }
    private static MediaTimeline? ReadTimelineCore(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            var timeline = session.GetTimelineProperties();
            double duration = (timeline.EndTime - timeline.StartTime).TotalSeconds;
            if (duration <= 0) return null;
            var info = session.GetPlaybackInfo();
            return new((timeline.Position - timeline.StartTime).TotalSeconds, duration,
                info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                info.PlaybackRate ?? 1, timeline.LastUpdatedTime);
        }
        catch (Exception) { return null; } // Some players publish metadata without a usable timeline.
    }
    public void Dispose()
    {
        if (manager != null) { manager.SessionsChanged -= SessionsChanged; manager.CurrentSessionChanged -= CurrentChanged; }
        foreach (var session in sessions.Values) Unsubscribe(session);
        // Native async reads may still be unwinding while the application exits.
    }
}
