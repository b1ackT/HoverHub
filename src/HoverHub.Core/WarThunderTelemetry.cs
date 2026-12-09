using System.Net.Http;
using System.Diagnostics;
using System.Text.Json;
namespace HoverHub.Core;

public sealed record WarThunderEndpoint(string Name, string State, string[] Fields, int? Count = null, bool? Valid = null);
public sealed record WarThunderMapObject(string Type, string Icon, string Color, double X, double Y, double? Dx, double? Dy)
{ public string? RawBlink {get;init;} } // Raw display attribute only; never treated as scouting or target identity.
public sealed record WarThunderHudEvent(string Channel, long Id, long? ServerTime, string Message)
{ public string? Weapon {get;init;} }
public sealed record WarThunderVehicle(bool Valid, string Type, string Army, double? Rpm, double? ReadyAmmo, double? Crew, double? TotalCrew, double? RawSpeed);
public sealed record WarThunderSnapshot(DateTimeOffset Time, WarThunderVehicle Vehicle, WarThunderMapObject? Player,
    WarThunderMapObject[] Objects, string MapKey, bool MapValid, bool StateValid, string MissionStatus,
    int HudEvents, int DamageEvents, WarThunderEndpoint[] Endpoints, WarThunderHudEvent[] HudRecords, IReadOnlyDictionary<string,string>? IndicatorValues = null, IReadOnlyDictionary<string,string>? MapValues = null, IReadOnlyDictionary<string,string>? StateValues = null)
{
    public DateTimeOffset? StateTime {get;init;}
    public RunwaySegment[] Runways { get; init; } = [];
    public RunwayMapBounds? RunwayBounds { get; init; }
    public MapAirfield[] Airfields { get; init; } = [];
    public bool Connected => Endpoints.Any(x => x.State == "available");
    public bool OwnPositionAvailable => MapValid && Player != null;
    public string EnemyCapability => "unverified_disabled";
    public string KillCapability => "unverified_disabled";
}

// Fixed loopback GETs only. No proxy, redirects, gamechat, credentials, memory or writes.
public sealed class WarThunderClient : IDisposable
{
    public const int MaximumBytes = 256 * 1024;
    private readonly HttpClient client;
    private long lastEvent, lastDamage;
    private string mapKey = "";
    private Reply[]? realtimeMetadata;
    private Task? metadataRefresh;
    private Reply? lastState;
    private Task<Reply>? stateRead;
    private Reply? stateResponse;
    private Task<Reply>? positionRead;
    private Reply? lastPosition;
    private long metadataUpdatedAt;
    private int metadataEpoch;
    public WarThunderClient(HttpMessageHandler? handler = null)
    {
        client = new HttpClient(handler ?? new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
    }
    public void ResetSession() { lastEvent = lastDamage = 0; mapKey = ""; Interlocked.Increment(ref metadataEpoch); Volatile.Write(ref realtimeMetadata,null); lastState=null;stateRead=null;stateResponse=null;positionRead=null;lastPosition=null; }
    public async Task<byte[]?> ReadMapImageAsync(CancellationToken ct = default)
    {
        const int limit = 4 * 1024 * 1024;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(2500);
        try
        {
            using var response = await client.GetAsync("http://127.0.0.1:8111/map.img", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > limit) return null;
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var output = new MemoryStream(); byte[] buffer = new byte[8192]; int count;
            while ((count = await input.ReadAsync(buffer, timeout.Token)) > 0)
            { if (output.Length + count > limit) return null; output.Write(buffer,0,count); }
            return output.ToArray();
        }
        catch (OperationCanceledException) { ct.ThrowIfCancellationRequested(); return null; }
        catch (HttpRequestException) { return null; }
        catch (IOException) { return null; }
    }
    private sealed record Reply(WarThunderEndpoint Endpoint, JsonElement? Json)
    { public DateTimeOffset Received {get;init;}=DateTimeOffset.UtcNow; }
    private async Task<Reply> Read(string endpoint, string path, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromMilliseconds(1000));
        try
        {
            using var response = await client.GetAsync("http://127.0.0.1:8111/" + path, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) return new(new(endpoint,"http_" + (int)response.StatusCode,[]), null);
            if (response.Content.Headers.ContentLength > MaximumBytes) return new(new(endpoint,"oversized",[]), null);
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token); using var data = new MemoryStream();
            byte[] buffer = new byte[8192]; int count;
            while ((count = await input.ReadAsync(buffer, timeout.Token)) > 0)
            { if (data.Length + count > MaximumBytes) return new(new(endpoint,"oversized",[]), null); data.Write(buffer,0,count); }
            if(data.Length==0)return new(new(endpoint,"empty_body",[]),null);
            using var document = JsonDocument.Parse(data.ToArray(), new JsonDocumentOptions { MaxDepth = 24 }); var root = document.RootElement;
            bool shape = endpoint == "map_obj.json" ? root.ValueKind == JsonValueKind.Array : root.ValueKind == JsonValueKind.Object;
            if (!shape) return new(new(endpoint,"invalid_schema",[]),null);
            string[] fields = root.ValueKind == JsonValueKind.Object ? root.EnumerateObject().Select(x => x.Name).Take(64).ToArray()
                : root.EnumerateArray().Take(16).Where(x => x.ValueKind == JsonValueKind.Object).SelectMany(x => x.EnumerateObject().Select(p => p.Name)).Distinct().Take(64).ToArray();
            bool? valid = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("valid", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
            return new(new(endpoint,"available",fields, root.ValueKind == JsonValueKind.Array ? root.GetArrayLength() : null, valid),root.Clone());
        }
        catch (OperationCanceledException) { ct.ThrowIfCancellationRequested(); return new(new(endpoint,"timeout",[]),null); }
        catch (HttpRequestException) { return new(new(endpoint,"unavailable",[]),null); }
        catch (IOException) { return new(new(endpoint,"unavailable",[]),null); }
        catch (JsonException) { return new(new(endpoint,"invalid_json",[]),null); }
    }
    private Task<Reply[]> ReadMetadata(CancellationToken ct,bool includeState=true)
    {
        var tasks=new List<Task<Reply>>{Read("indicators","indicators",ct),Read("map_info.json","map_info.json",ct),Read("mission.json","mission.json",ct),Read("hudmsg",$"hudmsg?lastEvt={lastEvent}&lastDmg={lastDamage}",ct)};
        if(includeState)tasks.Add(Read("state","state",ct));return Task.WhenAll(tasks);
    }
    public async Task<WarThunderSnapshot> PollAsync(CancellationToken ct = default)
    {
        var metadata = ReadMetadata(ct); var objects = Read("map_obj.json","map_obj.json",ct);
        await Task.WhenAll(metadata,objects); ct.ThrowIfCancellationRequested();
        return Decode([..metadata.Result,objects.Result]);
    }
    // Position acquisition does not wait for the slower diagnostics/HUD lane after startup.
    public async Task<WarThunderSnapshot> PollRealtimeAsync(CancellationToken ct = default)
    {
        int epoch = Volatile.Read(ref metadataEpoch);
        var cached = Volatile.Read(ref realtimeMetadata);
        if(positionRead?.IsCompleted==true){lastPosition=await positionRead;positionRead=null;}
        positionRead??=Read("map_obj.json","map_obj.json",ct);
        if(stateRead?.IsCompleted==true){stateResponse=await stateRead;stateRead=null;}
        stateRead??=Read("state","state",ct);
        if (cached == null)
        {
            var metadata = await ReadMetadata(ct,false); ct.ThrowIfCancellationRequested();
            if (epoch != Volatile.Read(ref metadataEpoch)) throw new OperationCanceledException(ct);
            Volatile.Write(ref realtimeMetadata,metadata); Interlocked.Exchange(ref metadataUpdatedAt,Stopwatch.GetTimestamp()); cached = metadata;
        }
        else if (Stopwatch.GetElapsedTime(Interlocked.Read(ref metadataUpdatedAt)).TotalMilliseconds >= 500 && metadataRefresh?.IsCompleted != false)
            metadataRefresh = RefreshMetadata(epoch,ct);
        ct.ThrowIfCancellationRequested();
        if (epoch != Volatile.Read(ref metadataEpoch)) throw new OperationCanceledException(ct);
        if(stateRead?.IsCompleted==true){stateResponse=await stateRead;stateRead=null;}
        var state=stateResponse??new Reply(new("state","pending",[]),null);
        if(positionRead?.IsCompleted==true){lastPosition=await positionRead;positionRead=null;}
        var position=lastPosition is{} recent&&DateTimeOffset.UtcNow-recent.Received<=TimeSpan.FromMilliseconds(350)?recent:new Reply(new("map_obj.json",lastPosition==null?"pending":"stale",[]),null);
        if(state.Endpoint.State=="available"){lastState=state;if(DateTimeOffset.UtcNow-state.Received>TimeSpan.FromMilliseconds(1500))state=new Reply(new("state","stale",[]),null);}
        else if(state.Endpoint.State is "timeout" or "unavailable"&&lastState is{} previous&&DateTimeOffset.UtcNow-previous.Received<=TimeSpan.FromMilliseconds(1200))
            state=previous with{Endpoint=state.Endpoint with{Fields=previous.Endpoint.Fields,Valid=previous.Endpoint.Valid}};
        return Decode([..cached,state,position]);
    }
    private async Task RefreshMetadata(int epoch,CancellationToken ct)
    {
        try
        {
            var replies = await ReadMetadata(ct,false); ct.ThrowIfCancellationRequested();
            if (epoch != Volatile.Read(ref metadataEpoch)) return;
            Volatile.Write(ref realtimeMetadata,replies); Interlocked.Exchange(ref metadataUpdatedAt,Stopwatch.GetTimestamp());
        }
        catch (OperationCanceledException) { }
    }
    private WarThunderSnapshot Decode(Reply[] replies)
    {
        JsonElement? Root(string name) => replies.First(x => x.Endpoint.Name == name).Json;
        var indicators = Root("indicators"); bool vehicleValid = Flag(indicators,"valid");
        double? Value(string key) { var value = vehicleValid ? Number(indicators,key) : null; return key == "speed" || value is >= 0 and <= 100000 ? value : null; }
        var vehicle = new WarThunderVehicle(vehicleValid, Text(indicators,"type"),Text(indicators,"army"),Value("rpm"),Value("first_stage_ammo"),Value("crew_current"),Value("crew_total"),Value("speed"));
        var objects = ParseObjects(Root("map_obj.json"));
        var players = objects.Where(x => x.Icon.Equals("Player", StringComparison.OrdinalIgnoreCase)).ToArray();
        var map = Root("map_info.json"); bool mapValid = Flag(map,"valid");
        string nextKey = mapValid ? string.Join('|', "map_generation",Number(map,"map_generation"), Property(map,"map_min")?.GetRawText(),Property(map,"map_max")?.GetRawText(),Property(map,"grid_zero")?.GetRawText()) : "";
        if (nextKey.Length > 0 && nextKey != mapKey) { mapKey = nextKey; lastEvent = lastDamage = 0; }
        var hud = Root("hudmsg");
        int Count(string name, ref long cursor)
        {
            var array = Property(hud,name); if (array?.ValueKind != JsonValueKind.Array) return 0;
            foreach (var item in array.Value.EnumerateArray().Take(512))
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id",out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out long value) && value >= 0) cursor = Math.Max(cursor,value);
            return array.Value.GetArrayLength();
        }
        int events = Count("events",ref lastEvent), damage = Count("damage",ref lastDamage);
        return new(DateTimeOffset.UtcNow, vehicle, players.Length == 1 ? players[0] : null, objects, nextKey, mapValid,
            Flag(Root("state"),"valid"),Text(Root("mission.json"),"status"),events,damage,replies.Select(x => x.Endpoint).ToArray(),ParseHudRecords(hud), RawValues(indicators),RawValues(map),RawValues(Root("state")))
            { StateTime=replies.First(x=>x.Endpoint.Name=="state").Received,Runways=RunwayApproach.ParseRunways(Root("map_obj.json")), RunwayBounds=RunwayApproach.ParseBounds(map),Airfields=ParseAirfields(Root("map_obj.json")) };
    }
    public static WarThunderMapObject[] ParseObjects(JsonElement? root)
    {
        if (root?.ValueKind != JsonValueKind.Array) return [];
        var result = new List<WarThunderMapObject>();
        foreach (var item in root.Value.EnumerateArray().Take(512))
        {
            if(Text(item,"type")=="airfield")continue; // Runway line geometry has its own parser.
            double? x = Number(item,"x"), y = Number(item,"y");
            if (x is not (>= 0 and <= 1) || y is not (>= 0 and <= 1)) continue;
            double? Direction(string name) { var value = Number(item,name); return value is >= -1.001 and <= 1.001 ? value : null; }
            result.Add(new(Text(item,"type"),Text(item,"icon"),Text(item,"color"),x.Value,y.Value,Direction("dx"),Direction("dy")){RawBlink=item.TryGetProperty("blink",out var blink)?blink.GetRawText():null});
        }
        return result.ToArray();
    }
    public static MapAirfield[] ParseAirfields(JsonElement? root)
    {
        if(root?.ValueKind!=JsonValueKind.Array)return [];
        return root.Value.EnumerateArray().Take(512).Where(x=>Text(x,"type")=="airfield" &&
            !(Number(x,"sx")!=null && Number(x,"sy")!=null && Number(x,"ex")!=null && Number(x,"ey")!=null))
            .Where(x=>Number(x,"x")!=null && Number(x,"y")!=null)
            .Select(x=>new MapAirfield(Number(x,"x")!.Value,Number(x,"y")!.Value)).Distinct().ToArray();
    }
    public static WarThunderHudEvent[] ParseHudRecords(JsonElement? root)
    {
        var records = new List<WarThunderHudEvent>();
        foreach (string channel in new[] { "events", "damage" })
        {
            var array = Property(root,channel); if (array?.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in array.Value.EnumerateArray().Take(256))
            {
                var id = Property(item,"id"); var msg = Property(item,"msg"); var time = Property(item,"time");
                if (id?.ValueKind != JsonValueKind.Number || !id.Value.TryGetInt64(out long number) || number < 0 || msg?.ValueKind != JsonValueKind.String) continue;
                string message = msg.Value.GetString() ?? ""; if (message.Length > 1024) continue;
                long? stamp = time?.ValueKind == JsonValueKind.Number && time.Value.TryGetInt64(out long t) ? t : null;
                string weapon=Text(item,"weaponName");if(weapon.Length==0)weapon=Text(item,"weapon");
                weapon=new string(weapon.Where(c=>!char.IsControl(c)).Take(80).ToArray());
                records.Add(new(channel,number,stamp,message){Weapon=weapon.Length>0?weapon:null});
            }
        }
        return records.ToArray();
    }
    public static string NormalizeHudText(string text) => new((text ?? "").Normalize(System.Text.NormalizationForm.FormC)
        .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format && !char.IsControl(c)).ToArray());
    public static RadarKill? ParseConfirmedChinesePlayerKill(WarThunderHudEvent item, string confirmedPlayer)
    {
        string player = NormalizeHudText(confirmedPlayer).Trim();
        if (item.Channel != "damage" || item.Id < 0 || player.Length is < 1 or > 160) return null;
        string message = NormalizeHudText(item.Message); string prefix = player + " (";
        if (!message.StartsWith(prefix,StringComparison.Ordinal)) return null;
        foreach(string separator in new[]{") 击毁了 ",") 击落了 "})
        {
            int end = message.IndexOf(separator,prefix.Length,StringComparison.Ordinal);if(end<0)continue;
            string target = message[(end+separator.Length)..].Trim();if(target.Length is<1 or>160)return null;
            return new("damage:"+item.Id+":"+item.ServerTime,target,true);
        }
        return null;
    }
    // This adapter is used only after explicit visibility/color calibration for the current test drive.
    // No invented source IDs or physical distances; projection stays north-up in map proportions.
    public static RadarObservation[] ConfirmedTestDriveTargets(WarThunderSnapshot snapshot)
    {
        if (!snapshot.OwnPositionAvailable || !snapshot.Vehicle.Valid || snapshot.Vehicle.Army != "tank" || snapshot.Player == null) return [];
        return snapshot.Objects.Where(x => x.Type == "ground_model" && !x.Icon.Equals("Player",StringComparison.OrdinalIgnoreCase) && (x.Color.Equals("#fa0c00",StringComparison.OrdinalIgnoreCase) || x.Color.Equals("#fa3200",StringComparison.OrdinalIgnoreCase)))
            .Select(x => new RadarObservation(null,x.X*2-1,x.Y*2-1,true)).Take(128).ToArray();
    }
    private static IReadOnlyDictionary<string,string>? RawValues(JsonElement? root) => root is { ValueKind: JsonValueKind.Object } value
        ? value.EnumerateObject().Take(64).ToDictionary(x => x.Name,x => new string((x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() ?? "" : x.Value.GetRawText()).Take(160).ToArray())) : null;
    private static JsonElement? Property(JsonElement? root,string name) => root?.ValueKind == JsonValueKind.Object && root.Value.TryGetProperty(name,out var value) ? value : null;
    private static bool Flag(JsonElement? root,string name) => Property(root,name)?.ValueKind == JsonValueKind.True;
    private static string Text(JsonElement? root,string name) => Property(root,name) is { ValueKind: JsonValueKind.String } value ? new string((value.GetString() ?? "").Take(160).ToArray()) : "";
    private static double? Number(JsonElement? root,string name) => Property(root,name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out double number) && double.IsFinite(number) ? number : null;
    public void Dispose() => client.Dispose();
}
