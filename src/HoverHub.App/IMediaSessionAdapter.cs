using HoverHub.Core;
namespace HoverHub.App;

internal sealed record MediaState(string Id, string App, string Title, string Artist, string Playback, bool Current,
    bool CanPlay, bool CanPause, bool CanNext, bool CanPrevious, string Album, double Duration)
{
    public bool CanToggle {get;init;}
    internal byte[]? Cover {get;init;}
    internal MediaTimeline? Timeline {get;init;}
    internal MusicSessionState Music=>MusicSessionState.Create(Id,App,Title,Artist,Playback,Timeline,Cover);
}

// UI-independent seam for GSMTC or an isolated test source. It never decodes/plays audio.
internal interface IMediaSessionAdapter : IDisposable
{
    event Action? Changed;
    event Action? TimelineChanged;
    bool LyricsTracking {get;set;}
    Task InitializeAsync();
    Task<MediaState[]> ReadAsync(CancellationToken token=default);
    Task<CommandResult> ExecuteAsync(CommandRequest request,CancellationToken token);
    Task<byte[]?> ReadArtworkAsync(string id,string title,string artist,CancellationToken token);
    MediaTimeline? ReadTimeline(string id);
}
