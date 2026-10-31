using System.IO;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class NeteaseQueueSource
{
    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetEase", "CloudMusic", "webdata", "file", "playingList");
    private readonly SemaphoreSlim gate = new(1);
    private NeteaseTrack[] tracks = [];
    private string? loadedVersion;
    internal int Reads { get; private set; }
    internal int TrackCount => tracks.Length;
    internal string Version
    {
        get
        {
            try { var file = new FileInfo(path); return file.Exists ? file.LastWriteTimeUtc.Ticks + ":" + file.Length : "missing"; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "unavailable"; }
        }
    }

    internal async Task<NeteaseTrack?> ResolveAsync(string title, string artist, string album, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            string version = Version;
            if (loadedVersion != version)
            {
                await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                tracks = await NeteaseQueue.ReadAsync(file, token).ConfigureAwait(false);
                loadedVersion = version; Reads++;
            }
            return NeteaseQueue.Match(tracks, title, artist, album);
        }
        finally { gate.Release(); }
    }
}
