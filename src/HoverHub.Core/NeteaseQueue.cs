using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HoverHub.Core;

public static class NeteaseQueue
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    // Stream into a narrow schema: ignore covers, privileges and all account-related fields.
    public static async Task<NeteaseTrack[]> ReadAsync(Stream stream, CancellationToken token)
    {
        if (stream.CanSeek && stream.Length > 32 * 1024 * 1024) throw new InvalidDataException("网易云播放队列超过支持的大小。");
        var root = await JsonSerializer.DeserializeAsync<QueueRoot>(stream, Json, token).ConfigureAwait(false);
        return (root?.List ?? []).Where(x => x.ResourceType == "track" && x.Track is { Id: > 0 })
            .Take(20000).Select(x => new NeteaseTrack(x.Track!.Id, x.Track.Name,
                string.Join(" / ", (x.Track.Artists ?? []).Select(a => a.Name)), x.Track.Album?.Name ?? "", x.Track.Duration / 1000d))
            .DistinctBy(x => x.Id).ToArray();
    }

    public static NeteaseTrack? Match(IEnumerable<NeteaseTrack> tracks, string title, string artist, string album)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist)) return null;
        var matches = tracks.Where(x => Normalize(x.Title) == Normalize(title) && ArtistMatches(x.Artist, artist)).ToArray();
        if (matches.Length > 1 && !string.IsNullOrWhiteSpace(album))
            matches = matches.Where(x => Normalize(x.Album) == Normalize(album)).ToArray();
        return matches.Length == 1 ? matches[0] : null; // Never guess between alternate versions.
    }
    private static string Normalize(string value) => string.Join(" ", value.Normalize(NormalizationForm.FormKC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    private static bool ArtistMatches(string queueArtist, string sessionArtist)
    {
        if (Normalize(queueArtist) == Normalize(sessionArtist)) return true;
        var queueNames = queueArtist.Split([ '/', '、', ';', ',' ], StringSplitOptions.RemoveEmptyEntries).Select(Normalize).ToHashSet();
        var sessionNames = sessionArtist.Split([ '/', '、', ';', ',' ], StringSplitOptions.RemoveEmptyEntries).Select(Normalize).ToArray();
        return sessionNames.Length > 0 && sessionNames.All(queueNames.Contains);
    }

    private sealed class QueueRoot { public QueueItem[] List { get; set; } = []; }
    private sealed class QueueItem { public string ResourceType { get; set; } = ""; public QueueTrack? Track { get; set; } }
    private sealed class QueueTrack
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public double Duration { get; set; }
        public Artist[] Artists { get; set; } = [];
        public Album? Album { get; set; }
    }
    private sealed class Artist { public string Name { get; set; } = ""; }
    private sealed class Album { public string Name { get; set; } = ""; }
}
