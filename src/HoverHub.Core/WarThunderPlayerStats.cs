using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HoverHub.Core;

public sealed record WarThunderPlayerStats(string Nickname,string Mode,double? WinRate,double? KillDeath,long? Battles,double? Efficiency,string UpdatedAt);
public sealed record WarThunderPlayerStatsResult(string State,WarThunderPlayerStats? Stats,string QueryName,string ProfileUrl)
{
    public string NetworkRoute { get; init; }="";
    public string Attempts { get; init; }="";
    public int? HttpStatus { get; init; }
}

public static class WarThunderPlayerIdentity
{
    public static string LookupName(string fullName)
    {
        string name=WarThunderClient.NormalizeHudText(fullName).Trim();
        // Squadron decorations are display prefixes, not part of the account nickname.
        var prefix=Regex.Match(name,@"^(?:=[^=]{1,32}=|\[[^\]]{1,32}\]|-[^-]{1,32}-|\^[^^]{1,32}\^|\*[^*]{1,32}\*)\s+(.+)$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        return prefix.Success ? prefix.Groups[1].Value.Trim() : name;
    }
    public static bool Valid(string name)=>name.Length is >0 and <=160 && name is not ("." or "..") && !name.Any(x=>char.IsControl(x) || x is '/' or '\\');
    public static string ProfileUrl(string name)=>"https://thunderskill.com/en/stat/"+Uri.EscapeDataString(name);
    public static string OfficialSearchUrl(string name)=>"https://warthunder.com/en/community/searchplayers?name="+Uri.EscapeDataString(name);
    public static string StatSharkUrl(string? playerId)=>playerId is {Length:>0 and <=20} && playerId.All(c=>c is >= '0' and <= '9')?"https://statshark.net/player/"+playerId:"https://statshark.net/";
}

// Uses the public JSON export explicitly linked by ThunderSkill's profile export page.
// No update POST, authentication extraction, anti-bot bypass, fuzzy nickname matching or HTML scraping.
public sealed class ThunderSkillClient : IDisposable
{
    private readonly HttpClient client;
    private readonly HttpClient? alternate;
    private readonly bool preferDirect;
    private readonly Dictionary<string,(DateTimeOffset Time,WarThunderPlayerStatsResult Value)> cache=[];
    private readonly object cacheGate=new();
    public ThunderSkillClient(bool direct=false,HttpMessageHandler? handler=null,HttpMessageHandler? alternateHandler=null)
    {
        preferDirect=direct;
        client=new(handler??new HttpClientHandler { UseProxy=!direct,AllowAutoRedirect=false }) { Timeout=Timeout.InfiniteTimeSpan };
        // Injected tests stay offline unless an alternate handler is explicitly provided.
        if(handler==null || alternateHandler!=null)alternate=new(alternateHandler??new HttpClientHandler { UseProxy=direct,AllowAutoRedirect=false }) { Timeout=Timeout.InfiniteTimeSpan };
    }
    public async Task<WarThunderPlayerStatsResult> LookupAsync(string fullName,string mode="r",CancellationToken ct=default)
    {
        string name=WarThunderPlayerIdentity.LookupName(fullName),url=WarThunderPlayerIdentity.ProfileUrl(name);
        if(!WarThunderPlayerIdentity.Valid(name) || mode is not ("r" or "a" or "s"))return new("invalid_query",null,name,url);
        string key=name+"\n"+mode;
        lock(cacheGate)if(cache.TryGetValue(key,out var cached) && DateTimeOffset.UtcNow-cached.Time<TimeSpan.FromMinutes(15))return cached.Value;
        async Task<WarThunderPlayerStatsResult> Fetch(HttpClient transport,string route)
        {
            WarThunderPlayerStatsResult Error(string state,int? status=null)=>new(state,null,name,url){NetworkRoute=route,HttpStatus=status};
            using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct);cancel.CancelAfter(TimeSpan.FromSeconds(6));
            try
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,url+"/export/json");request.Headers.Accept.ParseAdd("application/json");
                using var response=await transport.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel.Token).ConfigureAwait(false);
                int code=(int)response.StatusCode;
                if(!response.IsSuccessStatusCode)return Error(code switch {403=>"blocked_or_private",404=>"not_found",429=>"rate_limited",>=300 and <400=>"redirect",_=>"http_error"},code);
                const int maximum=256*1024;
                if(response.Content.Headers.ContentLength>maximum)return Error("oversized",code);
                await using var input=await response.Content.ReadAsStreamAsync(cancel.Token).ConfigureAwait(false);
                using var buffer=new MemoryStream();byte[] chunk=new byte[8192];int n;
                while((n=await input.ReadAsync(chunk,cancel.Token).ConfigureAwait(false))>0){if(buffer.Length+n>maximum)return Error("oversized",code);buffer.Write(chunk,0,n);}
                return Parse(buffer.ToArray(),name,mode) with {NetworkRoute=route,HttpStatus=code};
            }
            catch(OperationCanceledException){ct.ThrowIfCancellationRequested();return Error("timeout");}
            catch(ObjectDisposedException){ct.ThrowIfCancellationRequested();return Error("unavailable");}
            catch(Exception ex) when(ex is HttpRequestException or IOException){return Error("unavailable");}
        }
        var result=await Fetch(client,preferDirect?"direct":"system_proxy");
        string trace=result.NetworkRoute+":"+(result.HttpStatus?.ToString(CultureInfo.InvariantCulture)??result.State);
        if(alternate!=null && result.State is "not_found" or "blocked_or_private" or "unavailable" or "timeout" or "http_error" or "redirect" or "invalid_response" or "identity_mismatch")
        {
            var first=result;result=await Fetch(alternate,preferDirect?"system_proxy":"direct");
            trace+=" → "+result.NetworkRoute+":"+(result.HttpStatus?.ToString(CultureInfo.InvariantCulture)??result.State);
            // A proxy-side 404 followed by a network failure is not proof of a missing account.
            if(result.State=="not_found" && first.State!="not_found")result=result with{State="unavailable"};
        }
        result=result with{Attempts=trace};
        if(result.Stats!=null)lock(cacheGate){if(cache.Count>=128)cache.Remove(cache.MinBy(x=>x.Value.Time).Key);cache[key]=(DateTimeOffset.UtcNow,result);}
        return result;
    }
    public static WarThunderPlayerStatsResult Parse(byte[] payload,string exactName,string mode)
    {
        string url=WarThunderPlayerIdentity.ProfileUrl(exactName);
        WarThunderPlayerStatsResult Result(string state,WarThunderPlayerStats? stats=null)=>new(state,stats,exactName,url);
        try
        {
            using var doc=JsonDocument.Parse(payload,new JsonDocumentOptions { MaxDepth=24 }); var root=doc.RootElement;
            if(!root.TryGetProperty("stats",out var stats) || stats.ValueKind!=JsonValueKind.Object || !stats.TryGetProperty("nick",out var nickname) || nickname.ValueKind!=JsonValueKind.String) return Result("invalid_response");
            string nick=WarThunderClient.NormalizeHudText(nickname.GetString()??"");
            if(!nick.Equals(exactName,StringComparison.Ordinal)) return Result("identity_mismatch");
            if(mode is not ("a" or "r" or "s") || !stats.TryGetProperty(mode,out var values) || values.ValueKind!=JsonValueKind.Object) return Result("mode_unavailable");
            double? Number(string key,double upper)
            {
                if(!values.TryGetProperty(key,out var v) || v.ValueKind!=JsonValueKind.Number || !v.TryGetDouble(out double number) || !double.IsFinite(number) || number<0 || number>upper) return null;
                return number;
            }
            double? battles=Number("mission",1000000000);
            string updated=stats.TryGetProperty("last_stat",out var stamp) && stamp.ValueKind==JsonValueKind.String ? new string((stamp.GetString()??"").Take(80).ToArray()) : "";
            var parsed=new WarThunderPlayerStats(nick,mode,Number("winrate",100),Number("kd",10000),battles is double b && b==Math.Truncate(b) ? (long)b : null,Number("kpd",10000),updated);
            if(parsed.WinRate==null && parsed.KillDeath==null && parsed.Battles==null) return Result("mode_unavailable");
            return Result("ok",parsed);
        }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or KeyNotFoundException) { return Result("invalid_response"); }
    }
    public void Dispose(){client.Dispose();alternate?.Dispose();}
}

public sealed record WarThunderKiller(string Name,string Vehicle,string OwnVehicle,long EventId,long? InterfaceTime,DateTimeOffset ObservedAt);
public sealed class WarThunderKillerTracker
{
    private readonly HashSet<string> seen=[];
    private bool primed;
    private string map="",player="";
    public bool NoKillerDeath { get; private set; }
    public void Reset() { seen.Clear(); primed=false; map=player=""; NoKillerDeath=false; }
    public WarThunderKiller? Apply(WarThunderSnapshot snapshot,string confirmedPlayer,DateTimeOffset now)
    {
        string own=WarThunderClient.NormalizeHudText(confirmedPlayer).Trim();
        if(own!=player || map.Length>0 && snapshot.MapKey.Length>0 && snapshot.MapKey!=map) Reset();
        player=own; if(snapshot.MapKey.Length>0) map=snapshot.MapKey;
        if(own.Length is <1 or >160 || !snapshot.Endpoints.Any(x=>x.Name=="hudmsg" && x.State=="available")) return null;
        WarThunderKiller? latest=null; NoKillerDeath=false;
        foreach(var item in snapshot.HudRecords.OrderBy(x=>x.Id))
        {
            var combat=WarThunderCombatParser.Parse(item); var crash=combat==null ? WarThunderCombatParser.ParseStandaloneDeath(item) : null;
            string? fingerprint=combat?.Fingerprint??crash?.Fingerprint; if(fingerprint==null || !seen.Add(fingerprint)) continue;
            if(seen.Count>10000) { seen.Clear(); seen.Add(fingerprint); primed=false; }
            if(primed && crash?.Player==own) { latest=null; NoKillerDeath=true; }
            if(primed && combat!=null && combat.Victim==own && combat.Actor!=own) { latest=new(combat.Actor,combat.ActorVehicle,combat.VictimVehicle,combat.EventId,combat.InterfaceTime,now); NoKillerDeath=false; }
        }
        primed=true; return latest;
    }
}
