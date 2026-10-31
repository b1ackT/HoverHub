using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HoverHub.Core;

public sealed record LyricLine(double Seconds, string Text);
public sealed record NeteaseTrack(long Id, string Title, string Artist, string Album, double Duration);
public sealed record LyricsDocument(string State, LyricLine[] Lines, string PlainText = "");

public static class Lrc
{
    public const int MaxTextLength = 65536;
    private static readonly Regex Timestamp = new(@"\[(\d{1,3}):([0-5]\d)(?:[.:](\d{1,3}))?\]", RegexOptions.CultureInvariant);
    private static readonly Regex Offset = new(@"\[offset:([+-]?\d{1,8})\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static LyricLine[] Parse(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaxTextLength) return [];
        var offsetMatch = Offset.Match(text);
        double offset = offsetMatch.Success ? int.Parse(offsetMatch.Groups[1].Value, CultureInfo.InvariantCulture) / 1000d : 0;
        var lines = new List<LyricLine>();
        foreach (string row in text.Split('\n'))
        {
            var matches = Timestamp.Matches(row);
            if (matches.Count == 0 || matches[0].Index != 0) continue;
            var last = matches[^1];
            string value = row[(last.Index + last.Length)..].Trim();
            if (value.Length > 500) value = value[..500];
            foreach (Match match in matches)
            {
                double seconds = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                if (match.Groups[3].Success) seconds += double.Parse("0." + match.Groups[3].Value, CultureInfo.InvariantCulture);
                lines.Add(new(Math.Max(0, seconds - offset), value));
                if (lines.Count >= 2000) break;
            }
            if (lines.Count >= 2000) break;
        }
        // Translations often share timestamps. Render them together instead of dropping a line.
        return lines.GroupBy(x => x.Seconds).OrderBy(x => x.Key)
            .Select(group => new LyricLine(group.Key, string.Join(" / ", group.Select(x => x.Text).Distinct()).Trim())).ToArray();
    }

    public static int FindLine(IReadOnlyList<LyricLine> lines, double seconds)
    {
        int low = 0, high = lines.Count - 1, found = -1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            if (lines[middle].Seconds <= seconds) { found = middle; low = middle + 1; }
            else high = middle - 1;
        }
        return found;
    }
}

public sealed record MediaTimeline(double Position, double Duration, bool Playing, double Rate, DateTimeOffset UpdatedAt)
{
    public double At(DateTimeOffset now)
    {
        double elapsed = Playing && UpdatedAt > DateTimeOffset.UnixEpoch ? Math.Max(0, (now - UpdatedAt).TotalSeconds) : 0;
        double rate = double.IsFinite(Rate) && Rate >= 0 ? Rate : 1;
        double position = Position + elapsed * rate;
        return Math.Clamp(double.IsFinite(position) ? position : 0, 0, Duration > 0 ? Duration : double.MaxValue);
    }
}

// No disk history. Bounded memory cache; sequential, cancellable requests only on track changes.
public sealed class NeteaseLyricsClient : IDisposable
{
    private readonly HttpClient http;
    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<string, LyricsDocument> cache = new();
    private readonly Queue<string> order = new();
    private DateTimeOffset nextRequest;
    public int Requests { get; private set; }
    public long ResponseBytes { get; private set; }
    public int CacheEntries => cache.Count;

    public NeteaseLyricsClient(HttpMessageHandler? handler = null)
    {
        http = handler == null ? new(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) : new(handler);
        http.BaseAddress = new Uri("https://music.163.com/");
        http.DefaultRequestHeaders.Referrer = http.BaseAddress;
        http.Timeout = TimeSpan.FromSeconds(8);
        http.MaxResponseContentBufferSize = 256 * 1024;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HoverHub/0.4.0 (Windows desktop development preview)");
    }

    public async Task<LyricsDocument> GetAsync(long songId, CancellationToken token)
    {
        if (songId <= 0) return new("missing_id", []);
        string query = "api/song/lyric?id=" + songId.ToString(CultureInfo.InvariantCulture) + "&lv=-1&kv=-1&tv=-1";
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (cache.TryGetValue(query, out var saved)) return saved;
            double delay = (nextRequest - DateTimeOffset.UtcNow).TotalMilliseconds;
            if (delay > 0) await Task.Delay(TimeSpan.FromMilliseconds(delay), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            nextRequest = DateTimeOffset.UtcNow.AddSeconds(1);
            Requests++;
            using var response = await http.GetAsync(query, token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                double wait = response.Headers.RetryAfter?.Delta?.TotalSeconds ??
                    (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow)?.TotalSeconds ?? 30;
                nextRequest = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(wait, 1, 600));
                return new("rate_limited", []);
            }
            if (response.StatusCode == HttpStatusCode.NotFound) return Remember(query, new("not_found", []));
            if (!response.IsSuccessStatusCode) return new("unavailable", []);
            byte[] bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            ResponseBytes += bytes.Length;
            using var json = JsonDocument.Parse(bytes);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new("unavailable", []);
            if (root.TryGetProperty("code", out var code) && (code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out int codeValue) || codeValue != 200)) return new("unavailable", []);
            if (root.TryGetProperty("nolyric", out var instrumental) && instrumental.ValueKind == JsonValueKind.True)
                return Remember(query, new("instrumental", []));
            string GetText(string key) => root.TryGetProperty(key, out var element) && element.ValueKind == JsonValueKind.Object &&
                element.TryGetProperty("lyric", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
            string original = GetText("lrc"), translation = GetText("tlyric");
            var lines = Lrc.Parse(original);
            var translated = Lrc.Parse(translation);
            if (translated.Length > 0)
            {
                lines = lines.Select(line =>
                {
                    int previous = Lrc.FindLine(translated, line.Seconds);
                    var closest = new[] { previous, previous + 1 }.Where(i => i >= 0 && i < translated.Length)
                        .Select(i => translated[i]).OrderBy(x => Math.Abs(x.Seconds - line.Seconds)).FirstOrDefault();
                    return closest != null && Math.Abs(closest.Seconds - line.Seconds) <= .25 && closest.Text != line.Text && closest.Text.Length > 0
                        ? line with { Text = line.Text + " / " + closest.Text } : line;
                }).ToArray();
            }
            string plain = lines.Length > 0 ? string.Join("\n", lines.Select(x => x.Text)) : original;
            if (plain.Length > Lrc.MaxTextLength) plain = plain[..Lrc.MaxTextLength];
            return Remember(query, new(lines.Length > 0 ? "synced" : string.IsNullOrWhiteSpace(plain) ? "not_found" : "plain", lines, plain));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new("timeout", []); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException) { return new("unavailable", []); }
        finally { gate.Release(); }
    }

    private LyricsDocument Remember(string key, LyricsDocument value)
    {
        cache[key] = value; order.Enqueue(key);
        while (order.Count > 16) cache.Remove(order.Dequeue());
        return value;
    }
    public void Dispose() => http.Dispose();
}
