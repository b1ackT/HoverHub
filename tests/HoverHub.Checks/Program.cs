using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;
using HoverHub.Core;

int passed = 0;
await Check("structured transport preserves Unicode and literal command text", async () =>
{
    var request = CommandRequest.Create("test", new { path = "D:\\图像\\a `literal` $(no-shell).png" });
    using var stream = new MemoryStream();
    await Wire.WriteAsync(stream, request, default); stream.Position = 0;
    var decoded = await Wire.ReadAsync<CommandRequest>(stream, default);
    Require(decoded.String("path") == request.String("path"));
});
await Check("malformed lengths are rejected before allocation", async () =>
{
    foreach (int size in new[] { -1, 0, Wire.MaxBytes + 1 })
    {
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, size);
        using var stream = new MemoryStream(header);
        try { await Wire.ReadAsync<CommandRequest>(stream, default); throw new Exception("Accepted invalid frame."); }
        catch (InvalidDataException) { }
    }
});
await Check("truncated payload fails rather than executing a partial request", async () =>
{
    byte[] bytes = new byte[6]; BinaryPrimitives.WriteInt32LittleEndian(bytes, 100);
    using var stream = new MemoryStream(bytes);
    try { await Wire.ReadAsync<CommandRequest>(stream, default); throw new Exception("Accepted partial frame."); }
    catch (EndOfStreamException) { }
});
await Check("router rejects unknown and malformed requests, reports cancellation", async () =>
{
    var router = new CommandRouter();
    int calls = 0;
    router.Register("work", "work", (r, ct) => { calls++; ct.ThrowIfCancellationRequested(); return Task.FromResult(CommandResult.Ok(r, "done")); });
    Require((await router.ExecuteAsync(CommandRequest.Create("unknown"))).Code == "unsupported");
    Require((await router.ExecuteAsync(new("id", "work", JsonSerializer.SerializeToElement("not an object")))).Code == "invalid_request");
    Require(calls == 0);
    using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
    Require((await router.ExecuteAsync(CommandRequest.Create("work"), cancelled.Token)).Code == "cancelled");
});
await Check("activity stays bounded and supports an event cursor", async () =>
{
    var router = new CommandRouter();
    for (int i = 0; i < 130; i++) await router.ExecuteAsync(CommandRequest.Create("unknown"));
    Require(router.ReadActivity().Length == 100);
    Require(router.ReadActivity(129).Single().Sequence == 130);
});
await Check("actual named pipe round trip and recovery after malformed client", async () =>
{
    var router = new CommandRouter();
    router.Register("echo", "echo", (r, _) => Task.FromResult(CommandResult.Ok(r, "accepted", new { text = r.String("text") })));
    string name = "HoverHub.Checks." + Guid.NewGuid().ToString("N");
    await using var server = new PipeServer(router, name); server.Start();
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    using (var bad = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
    {
        await bad.ConnectAsync(timeout.Token);
        await bad.WriteAsync(new byte[] { 255, 255, 255, 255 }, timeout.Token);
    }
    await Task.Delay(100, timeout.Token);
    using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    await client.ConnectAsync(timeout.Token);
    var request = CommandRequest.Create("echo", new { text = "你好" });
    await Wire.WriteAsync(client, request, timeout.Token);
    var response = await Wire.ReadAsync<CommandResult>(client, timeout.Token);
    Require(response.Success && response.RequestId == request.RequestId);
    Require(((JsonElement)response.Data!).GetProperty("text").GetString() == "你好");
});
await Check("LRC parses repeated timestamps, translations, gaps, fractions and malformed input", () =>
{
    var lines = Lrc.Parse("[ar:HoverHub test]\n[00:02.5]第二句\n[00:01.050][00:03.125]第一句\n[00:02.500]translation\n[00:04.00]\n[00:99.01]bad");
    Require(lines.Length == 4 && lines[0].Seconds == 1.05 && lines[2].Seconds == 3.125);
    Require(lines[1].Text == "第二句 / translation" && lines[3].Text == "");
    Require(Lrc.FindLine(lines, 0) == -1 && Lrc.FindLine(lines, 2.5) == 1 && Lrc.FindLine(lines, 1.5) == 0);
    Require(Lrc.Parse(new string('x', Lrc.MaxTextLength + 1)).Length == 0);
    Require(Lrc.Parse("no timestamps").Length == 0);
    Require(Lrc.Parse("[offset:500]\n[00:02.00]original")[0].Seconds == 1.5);
    return Task.CompletedTask;
});
await Check("lyric timeline follows rate, pause, seek, duration and unavailable timestamps", () =>
{
    var start = DateTimeOffset.UtcNow;
    var timeline = new MediaTimeline(10, 100, true, 1, start);
    Require(timeline.At(start.AddSeconds(5)) == 15);
    Require((timeline with { Playing = false }).At(start.AddSeconds(5)) == 10);
    Require((timeline with { Rate = 2 }).At(start.AddSeconds(5)) == 20);
    Require((timeline with { Position = 98 }).At(start.AddSeconds(5)) == 100);
    Require((timeline with { Position = 1, UpdatedAt = start.AddSeconds(5) }).At(start.AddSeconds(6)) == 2);
    Require((timeline with { UpdatedAt = default }).At(start) == 10);
    return Task.CompletedTask;
});
await Check("NetEase queue resolves IDs from local metadata and rejects ambiguous songs", async () =>
{
    string queue = """
    {"list":[
      {"resourceType":"track","track":{"id":"123","name":"原创歌","duration":123000,"artists":[{"name":"作者甲"},{"name":"作者乙"}],"album":{"name":"原专辑"}}},
      {"resourceType":"track","track":{"id":124,"name":"原创歌","artists":[{"name":"作者甲"}],"album":{"name":"现场版"}}},
      {"resourceType":"audio","track":{"id":999,"name":"other"}}
    ]}
    """;
    using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(queue));
    var tracks = await NeteaseQueue.ReadAsync(stream, default);
    Require(tracks.Length == 2 && tracks[0].Duration == 123);
    Require(NeteaseQueue.Match(tracks, "原创歌", "作者甲", "") == null);
    Require(NeteaseQueue.Match(tracks, "原创歌", "作者甲", "原专辑")?.Id == 123);
    Require(NeteaseQueue.Match(tracks, "原创歌", "作者甲 / 作者乙", "")?.Id == 123);
    Require(NeteaseQueue.Match(tracks, "原创歌", "wrong artist", "") == null);
});
await Check("NetEase lyrics uses exact song ID, merges translations and caches responses", async () =>
{
    var handler = new LyricsHandler((_, _) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
    { Content = new StringContent(JsonSerializer.Serialize(new { code = 200, lrc = new { lyric = "[00:01.00]original test line" }, tlyric = new { lyric = "[00:01.00]原创翻译测试" } })) }));
    using var client = new NeteaseLyricsClient(handler);
    Require((await client.GetAsync(123, default)).State == "synced");
    var cached = await client.GetAsync(123, default);
    Require(cached.Lines.Length == 1 && cached.Lines[0].Text.Contains("原创翻译测试") && handler.Calls == 1 && client.CacheEntries == 1);
    Require(handler.LastUri!.Host == "music.163.com" && handler.LastUri.Query.Contains("id=123") && !handler.LastUri.Query.Contains("track_name"));
    Require((await client.GetAsync(0, default)).State == "missing_id" && handler.Calls == 1);
    Require(client.ResponseBytes > 0);
});
await Check("lyrics missing, plain, instrumental, oversized and invalid responses degrade safely", async () =>
{
    foreach (var (status, body, expected) in new[]
    {
        (404, "", "not_found"), (200, "{\"lrc\":{\"lyric\":\"an original test line\"}}", "plain"),
        (200, "{\"nolyric\":true}", "instrumental"), (200, "[]", "unavailable"),
        (200, "{\"code\":\"invalid\"}", "unavailable"),
        (200, "not json", "unavailable"), (200, new string('x', 300 * 1024), "unavailable"), (429, "", "rate_limited")
    })
    {
        using var client = new NeteaseLyricsClient(new LyricsHandler((_, _) => Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)status) { Content = new StringContent(body) })));
        Require((await client.GetAsync(123, default)).State == expected);
    }
});
await Check("cancelling a lyrics request releases the queue and prevents stale work", async () =>
{
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var handler = new LyricsHandler(async (request, token) =>
    {
        if (request.RequestUri!.Query.Contains("id=123&")) { started.TrySetResult(); await Task.Delay(Timeout.Infinite, token); }
        return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
    });
    using var client = new NeteaseLyricsClient(handler);
    using var cancellation = new CancellationTokenSource();
    var pending = client.GetAsync(123, cancellation.Token);
    await started.Task.WaitAsync(TimeSpan.FromSeconds(3)); cancellation.Cancel();
    try { await pending; throw new Exception("Request was not cancelled"); } catch (OperationCanceledException) { }
    Require((await client.GetAsync(124, default)).State == "not_found");
});
await Check("pulse settings preserve defaults and reject invalid colors, ranges and nonfinite values", () =>
{
    Require(PulseStyle.Default.IsValid && JsonSerializer.Deserialize<PulseStyle>("{}") == PulseStyle.Default);
    var style = new PulseStyle("#35E6D0", 75, 5, 3500, 40, 3, false);
    Require(style.IsValid && JsonSerializer.Deserialize<PulseStyle>(JsonSerializer.Serialize(style)) == style);
    foreach (var invalid in new[]
    {
        style with { Color = "#80FFFFFF" }, style with { Color = "#GG1122" }, style with { Width = 9 },
        style with { Brightness = double.NaN }, style with { DurationMs = double.PositiveInfinity },
        style with { DurationMs = 499 }, style with { TrailPercent = 0 }, style with { Laps = 0 }
    }) Require(!invalid.IsValid);
    return Task.CompletedTask;
});
await Check("system notification baseline ignores history, deduplicates and handles removal and reused IDs", () =>
{
    var tracker = new NotificationTracker();
    var old = new NotificationStamp(1, 100);
    var fresh = new NotificationStamp(2, 200);
    Require(tracker.Observe([old]) == 0);
    Require(tracker.Observe([old, fresh, fresh]) == 1);
    Require(tracker.Observe([old, fresh]) == 0);
    Require(tracker.Observe([fresh]) == 0);
    Require(tracker.Observe([fresh, new(1, 300)]) == 1);
    tracker.Reset(); Require(tracker.Observe([old, fresh]) == 0);
    return Task.CompletedTask;
});
await Check("HUD traffic handles counter reset and FlClash follows selected groups without guessing", () =>
{
    Require(ClashHud.BytesPerSecond(100, 1124, 2) == 512);
    Require(ClashHud.BytesPerSecond(100, 10, 1) == 0 && ClashHud.BytesPerSecond(1, 2, 0) == 0);
    using var json = JsonDocument.Parse("""
    {"proxies":{"GLOBAL":{"now":"PROXY"},"PROXY":{"now":"region"},"region":{"now":"node A"},"node A":{"type":"ss","history":[{"delay":123,"time":"2026-10-31T00:00:00Z"}]}}}
    """);
    var state = ClashHud.Parse(json.RootElement, "PROXY");
    Require(state.State == "connected" && state.Node == "node A" && state.DelayMs == 123 && state.DelayTime.HasValue);
    Require(ClashHud.Parse(json.RootElement, "missing").State == "group_missing");
    using var cycle = JsonDocument.Parse("""{"proxies":{"a":{"now":"b"},"b":{"now":"a"}}}""");
    Require(ClashHud.Parse(cycle.RootElement, "a").State == "group_cycle");
    using var invalid = JsonDocument.Parse("[]"); Require(ClashHud.Parse(invalid.RootElement).State == "invalid_response");
    return Task.CompletedTask;
});
await Check("web links select supported platforms and reject local files, scripts and embedded credentials", () =>
{
    Require(WebTargets.Site("pixiv") == "https://www.pixiv.net/" && WebTargets.Site("x") == "https://x.com/");
    Require(WebTargets.Site("unknown") == null && WebTargets.ValidUrl("https://www.bilibili.com/video/test"));
    Require(WebTargets.ValidUrl("http://127.0.0.1:8099/test"));
    foreach (string? value in new string?[] { null, "", "file:///C:/test.html", "javascript:alert(1)", "http://example.com", "https://user:password@example.com/" })
        Require(!WebTargets.ValidUrl(value));
    return Task.CompletedTask;
});
await Check("media preference honors live sessions, ignores paused preference while another player runs and survives missing sessions", () =>
{
    MediaCandidate[] media = [new("music1", "music", true, false), new("browser", "edge", true, true), new("music2", "music", true, false)];
    Require(MediaPriority.Select(media, "") == "browser");
    Require(MediaPriority.Select(media, "music") == "music1");
    Require(MediaPriority.Select(media, "music", "music2") == "music2");
    Require(MediaPriority.Select(media, "music", "ended") == "music1");
    Require(MediaPriority.Select(media.Select(x => x.App == "music" ? x with { Playing = false } : x), "music") == "browser");
    Require(MediaPriority.Select(media, "closed") == "browser");
    Require(MediaPriority.Select([], "music") == null);
    return Task.CompletedTask;
});
await Check("information tiers coalesce bursts, queue with full visible dwell, expire, dismiss and restore without replay", () =>
{
    var center = new InformationCenter(); var now = DateTimeOffset.UtcNow;
    var basic = center.Publish("system", "app", "basic", "text", new("basic", 2), now);
    Require(center.Active(now, 2).Length == 0);
    Require(center.Publish("system", "app", "basic", "text", new("basic", 2), now.AddMilliseconds(100)).Id == basic.Id && basic.Count == 2);
    var first = center.Publish("music", "music", "first", "artist", new("important", 2), now);
    var second = center.Publish("music", "music", "second", "artist", new("important", 3), now);
    Require(center.Active(now, 1).Single().Id == first.Id && second.Shown == null);
    Require(center.Active(now.AddSeconds(2), 1).Single().Id == second.Id && second.Expires == now.AddSeconds(5));
    center.Dismiss(second.Id); Require(center.Active(now.AddSeconds(3), 2).Length == 0);
    center.Publish("manual", "ignored", "ignored", "", new("ignore", 2), now);
    var restored = new InformationCenter(); restored.Restore(center.History);
    Require(restored.History.Count == 4 && restored.Active(now, 3).Length == 0);
    for (int i = 0; i < 240; i++) center.Publish("manual", "test", i.ToString(), "", new("basic", 2), now);
    Require(center.History.Count == 200);
    Require(!new InformationRule("unknown", 2).IsValid && !new InformationRule("basic", double.NaN).IsValid);
    return Task.CompletedTask;
});
await Check("HUD width fitting preserves priority, compacts values and reports omitted items within budget", () =>
{
    HudPart[] parts = [new("cpu", "CPU full", "CPU1"), new("mem", "memory full", "MEM2"), new("net", "network full", "NET3")];
    double Measure(string text) => text.Length;
    Require(HudFitting.Fit(parts, 100, Measure) == "CPU1 · MEM2 · NET3");
    Require(HudFitting.Fit(parts, 12, Measure).StartsWith("CPU1") && !HudFitting.Fit(parts, 12, Measure).Contains("NET3"));
    Require(HudFitting.Fit(parts, 4, Measure) == "CPU1");
    Require(HudFitting.Fit(parts, 1, Measure).Length <= 1);
    return Task.CompletedTask;
});
await Check("ambient defers without inferring idle safety, aggregates pulses and keeps unread after display expiry", () =>
{
    var now = DateTimeOffset.UtcNow; var model = new AmbientInteraction(); var options = new AmbientOptions(true);
    AmbientInput Input(double seconds, bool safe = false) => new(now.AddSeconds(seconds), 3, 1, true, true, safe, false, false, false, false, false);
    Require(model.Tick(options, Input(0)) == AmbientStage.AmbientGlow && model.Deferred);
    Require(model.Tick(options, Input(120)) == AmbientStage.AmbientGlow && model.Deferred);
    Require(model.Tick(options, Input(121, true)) == AmbientStage.EdgePulse);
    Require(model.Tick(options, Input(123, true)) == AmbientStage.AmbientGlow);
    Require(model.Tick(options with { Afterglow = false }, Input(124)) == AmbientStage.Hidden);
    var center = new InformationCenter(); var item = center.Publish("system", "test", "title", "", new("important", 1), now);
    center.Active(now, 1); center.Active(now.AddSeconds(2), 1); Require(item.Dismissed && item.Unread);
    center.MarkRead("other"); Require(item.Unread); center.MarkRead("test"); Require(!item.Unread);
    return Task.CompletedTask;
});
await Check("ambient free pointer dwell, retreat hysteresis, explicit access and pin survive busy input", () =>
{
    var now = DateTimeOffset.UtcNow; var model = new AmbientInteraction(); var options = new AmbientOptions(true);
    var input = new AmbientInput(now, 1, 2, true, true, false, false, false, true, true, false);
    Require(model.Tick(options, input) == AmbientStage.AmbientGlow); // Locked: no hover.
    Require(model.Tick(options, input with { PointerFree = true }) == AmbientStage.Peek);
    Require(model.Tick(options, input with { Now = now.AddMilliseconds(299), PointerFree = true }) == AmbientStage.Peek);
    Require(model.Tick(options, input with { Now = now.AddMilliseconds(310), PointerFree = true }) == AmbientStage.Detail);
    Require(model.Tick(options, input with { Now = now.AddSeconds(1), Busy = true, Near = false, Inner = false }) == AmbientStage.AmbientGlow);
    Require(model.Tick(options, input with { Now = now.AddSeconds(1.1), PointerFree = true }) == AmbientStage.AmbientGlow);
    model.Open(); Require(model.Tick(options, input with { Now = now.AddSeconds(3) }) == AmbientStage.Detail);
    model.Pin(true); Require(model.Tick(options, input with { Now = now.AddSeconds(4), Busy = true }) == AmbientStage.Detail);
    model.Retreat(now.AddSeconds(5)); Require(model.Tick(options, input with { Now = now.AddSeconds(5.1), PointerFree = true }) == AmbientStage.AmbientGlow);
    Require(model.Tick(options, input with { Pending = 0 }) == AmbientStage.Hidden && !model.Pinned);
    return Task.CompletedTask;
});
await Check("radar observed contacts create ghosts, merge on reappearance, expire and reject hidden or invalid data", () =>
{
    var now = DateTimeOffset.UtcNow; var model = new GhostRadar(); var options = new RadarOptions();
    RadarFrame Frame(double time, RadarObservation[] targets) => new(now.AddSeconds(time), "map", true, targets, []);
    var events = model.Apply(Frame(0, [new("a", .6, .2, true), new("hidden", .1, .1, false), new("invalid", double.NaN, 0, true)]), options);
    Require(events.Count(x => x.Kind == "contact") == 1 && model.Contacts.Count == 1);
    model.Apply(Frame(1, []), options); Require(model.Contacts.Single().Lost != null);
    model.Apply(Frame(3, [new("a", .61, .2, true)]), options); Require(model.Contacts.Count == 1 && model.Contacts.Single().Lost == null);
    model.Apply(Frame(4, []), options); model.Apply(Frame(11, []), options); Require(model.Contacts.Count == 1);
    model.Apply(Frame(12, []), options); Require(model.Contacts.Count == 0);
    model.Apply(Frame(13, [new("a", .6, .2, true)]), options);
    model.Apply(new(now.AddSeconds(14), "map", false, [], []), options); Require(!model.Connected && model.Contacts.Single().Lost == null);
    model.Apply(Frame(15, []), options); Require(model.Connected && model.Contacts.Count == 0);
    model.Apply(Frame(14, [new("stale", 0, 0, true)]), options); Require(model.Contacts.Count == 0);
    return Task.CompletedTask;
});
await Check("radar near hysteresis and cooldown, kill dedup, uncertain streak and map reset", () =>
{
    var now = DateTimeOffset.UtcNow; var model = new GhostRadar(); var options = new RadarOptions();
    RadarFrame Frame(double time, double x, RadarKill[]? kills = null) => new(now.AddSeconds(time), "map", true, [new("a", x, 0, true)], kills ?? []);
    Require(model.Apply(Frame(0, .5), options).All(x => x.Kind != "near"));
    Require(model.Apply(Frame(1, .3), options).Count(x => x.Kind == "near") == 1);
    Require(model.Apply(Frame(2, .4), options).All(x => x.Kind != "near"));
    model.Apply(Frame(3, .5), options); Require(model.Apply(Frame(4, .3), options).All(x => x.Kind != "near"));
    model.Apply(Frame(5, .5), options); Require(model.Apply(Frame(7, .3), options).Count(x => x.Kind == "near") == 1);
    var kill = new RadarKill("kill-1", "fixture", true); model.Apply(Frame(8, .3, [kill, kill, new("other", "other", false)]), options);
    model.Apply(Frame(9, .3, [kill]), options); Require(model.Streak == 1 && model.Kills.Count == 1 && !model.StreakConfirmed);
    model.ResetStreak(); Require(model.Streak == 0 && model.StreakConfirmed);
    model.Apply(new(now.AddSeconds(10), "other-map", true, [], []), options); Require(model.Contacts.Count == 0 && model.Kills.Count == 0 && !model.StreakConfirmed);
    return Task.CompletedTask;
});
await Check("shared HUD keeps only the latest song, restarts dwell and never queues old songs", () =>
{
    var model = new HudPresentation(); var now = DateTimeOffset.UtcNow;
    for (int i = 0; i < 10; i++) model.Submit(i.ToString(), "music", "player", "song " + i, "artist", true, 4, now.AddMilliseconds(i * 60));
    Require(model.Items.Count == 1 && model.Current(now.AddSeconds(1))?.Title == "song 9");
    Require(model.Current(now.AddSeconds(4.2))?.Title == "song 9");
    Require(model.Current(now.AddSeconds(4.6)) == null);
    return Task.CompletedTask;
});
await Check("shared HUD preempts by priority, coalesces message bursts and expires without replaying stale content", () =>
{
    var model = new HudPresentation(); var now = DateTimeOffset.UtcNow;
    model.Submit("music", "music", "player", "song", "artist", true, 6, now);
    for (int i = 0; i < 5; i++) model.Submit("message" + i, "system", "source", "message " + i, "body", true, 2, now.AddMilliseconds(i * 50));
    Require(model.Current(now.AddSeconds(1))?.Title == "message 4" && model.Items.Count == 2);
    model.Submit("volume", "volume", "speaker", "50%", "", true, 1, now.AddSeconds(1));
    Require(model.Current(now.AddSeconds(1.5))?.Title == "message 4");
    Require(model.Current(now.AddSeconds(2.5))?.Title == "song");
    model.Remove("music"); Require(model.Current(now.AddSeconds(3)) == null);
    return Task.CompletedTask;
});
Console.WriteLine($"PASS: {passed} checks");
return;

async Task Check(string name, Func<Task> action)
{
    await action(); passed++; Console.WriteLine("PASS " + name);
}
static void Require(bool condition) { if (!condition) throw new Exception("Assertion failed."); }

sealed class LyricsHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public int Calls { get; private set; }
    public Uri? LastUri { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    { Calls++; LastUri = request.RequestUri; return respond(request, cancellationToken); }
}
