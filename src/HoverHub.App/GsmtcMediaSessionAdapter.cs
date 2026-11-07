using HoverHub.Core;
using System.Collections.Concurrent;
using Windows.Media.Control;

namespace HoverHub.App;

internal sealed class GsmtcMediaSessionAdapter : IMediaSessionAdapter
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private readonly Dictionary<string, GlobalSystemMediaTransportControlsSession> sessions = new();
    private bool disposed;
    private readonly ConcurrentDictionary<string,(string Title,string Artist,string Album,byte[] Bytes)> covers=new();
    private readonly SemaphoreSlim gate = new(1);
    public event Action? Changed;
    public bool LyricsTracking { get; set; }
    public event Action? TimelineChanged;
    public async Task InitializeAsync()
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

    public async Task<MediaState[]> ReadAsync(CancellationToken token = default)
    {
        await gate.WaitAsync(token);
        try
        {
            if (manager == null || disposed) return [];
            var available = manager.GetSessions().ToArray();
            // Keep opaque IDs bound to the actual session, never retarget a stale ID by list position.
            foreach (var key in sessions.Where(x => !available.Contains(x.Value)).Select(x => x.Key).ToArray())
            { Unsubscribe(sessions[key]); sessions.Remove(key);covers.TryRemove(key,out _); }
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
                    GlobalSystemMediaTransportControlsSessionMediaProperties? properties=null;
                    try{properties=await session.TryGetMediaPropertiesAsync().AsTask(token);}
                    catch(Exception ex) when(ex is not OperationCanceledException){FileLog.Write("media.metadata",ex.GetType().Name);}

                    var info = session.GetPlaybackInfo(); if(info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed)continue;var controls = info.Controls;
                    var timeline=ReadTimelineCore(session);
                    byte[]? cover=covers.TryGetValue(id,out var art) && art.Title==properties?.Title && art.Artist==properties?.Artist && art.Album==properties?.AlbumTitle?art.Bytes:null;
                    states.Add(new MediaState(id, session.SourceAppUserModelId, MusicSessionState.Text(properties?.Title), MusicSessionState.Text(properties?.Artist),
                        info.PlaybackStatus.ToString(), Equals(current, session), controls.IsPlayEnabled,
                        controls.IsPauseEnabled, controls.IsNextEnabled, controls.IsPreviousEnabled, properties?.AlbumTitle??"",
                        timeline?.Duration ?? 0){Timeline=timeline,Cover=cover,CanToggle=controls.IsPlayPauseToggleEnabled});
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { FileLog.Write("media.read", ex.Message); }
            }
            return states.ToArray();
        }
        finally { gate.Release(); }
    }

    public async Task<CommandResult> ExecuteAsync(CommandRequest request, CancellationToken token)
    {
        if (manager == null || disposed) return CommandResult.Fail(request, "unavailable", "系统媒体接口未就绪。");
        await gate.WaitAsync(token);
        try
        {
            string? id = request.String("session");
            var target = id == null ? manager.GetCurrentSession() : sessions.GetValueOrDefault(id);
            if (target == null) return CommandResult.Fail(request, "no_session", "媒体会话不存在或已结束，请刷新列表。");
            if (!manager.GetSessions().Contains(target)) return CommandResult.Fail(request, "stale_session", "目标媒体会话已结束。");
            var playback=target.GetPlaybackInfo();
            if(playback.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed)return CommandResult.Fail(request,"stale_session","播放器已关闭。");
            var controls = playback.Controls;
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

    public async Task<byte[]?> ReadArtworkAsync(string id, string title, string artist, CancellationToken token)
    {
        GlobalSystemMediaTransportControlsSession? target;
        await gate.WaitAsync(token);
        try { target = sessions.GetValueOrDefault(id); }
        finally { gate.Release(); }
        if (target == null) return null;
        if(disposed || !manager!.GetSessions().Contains(target))return null;
        var metadata = await target.TryGetMediaPropertiesAsync().AsTask(token);
        if (MusicSessionState.Text(metadata.Title) != title || MusicSessionState.Text(metadata.Artist) != artist || metadata.Thumbnail == null) return null;
        using var stream = await metadata.Thumbnail.OpenReadAsync().AsTask(token);
        if (stream.Size is 0 or > 2 * 1024 * 1024) return null;
        using var reader = new Windows.Storage.Streams.DataReader(stream);
        uint length = (uint)stream.Size;
        if (await reader.LoadAsync(length).AsTask(token) != length) return null;
        var bytes = new byte[length]; reader.ReadBytes(bytes);
        var latest=await target.TryGetMediaPropertiesAsync().AsTask(token);
        if(disposed || !manager!.GetSessions().Contains(target) || latest.Title!=metadata.Title || latest.Artist!=metadata.Artist || latest.AlbumTitle!=metadata.AlbumTitle)return null;
        if(covers.Count>=8)covers.Clear();covers[id]=(metadata.Title,metadata.Artist,metadata.AlbumTitle,bytes);return bytes;
    }

    private void Unsubscribe(GlobalSystemMediaTransportControlsSession session)
    { session.PlaybackInfoChanged -= PlaybackChanged; session.MediaPropertiesChanged -= PropertiesChanged; session.TimelinePropertiesChanged -= SessionTimelineChanged; }

    public MediaTimeline? ReadTimeline(string id)
    {
        if (disposed || !gate.Wait(0)) return null;
        try { return sessions.TryGetValue(id, out var session) ? ReadTimelineCore(session) : null; }
        finally { gate.Release(); }
    }
    private static MediaTimeline? ReadTimelineCore(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            var timeline = session.GetTimelineProperties();
            double duration = (timeline.EndTime - timeline.StartTime).TotalSeconds;
            if (!double.IsFinite(duration) || duration is <=0 or >604800) return null;
            var info = session.GetPlaybackInfo();
            var result = new MediaTimeline((timeline.Position - timeline.StartTime).TotalSeconds, duration,
                info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                info.PlaybackRate ?? 1, timeline.LastUpdatedTime);
            return MusicSessionState.ValidTimeline(result)?result:null;
        }
        catch (Exception) { return null; } // Some players publish metadata without a usable timeline.
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;covers.Clear();
        if (manager != null) { manager.SessionsChanged -= SessionsChanged; manager.CurrentSessionChanged -= CurrentChanged; }
        foreach (var session in sessions.Values) Unsubscribe(session);
        // Native async reads may still be unwinding while the application exits.
    }
}
