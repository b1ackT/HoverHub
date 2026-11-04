using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HoverHub.Core;

public sealed record WarThunderPlayerStats(string Nickname,string Mode,double? WinRate,double? KillDeath,long? Battles,double? Efficiency,string UpdatedAt);
public sealed record WarThunderPlayerStatsResult(string State,WarThunderPlayerStats? Stats,string QueryName,string ProfileUrl);

public static class WarThunderPlayerIdentity
{
    public static string LookupName(string fullName)
    {
        string name=WarThunderClient.NormalizeHudText(fullName).Trim();
        // Squadron decorations are display prefixes, not part of the account nickname.
        var prefix=Regex.Match(name,@"^(?:=[^=]{1,32}=|\[[^\]]{1,32}\]|-[^-]{1,32}-|\^[^^]{1,32}\^|\*[^*]{1,32}\*)\s+(.+)$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        return prefix.Success ? prefix.Groups[1].Value.Trim() : name;
    }
    public static bool Valid(string name)=>name.Length is >0 and <=160 && name is not ("." or "..") && !name.Any(x=>char.IsControl(x) || x is '/' or '\\' or '?' or '#');
    public static string ProfileUrl(string name)=>"https://thunderskill.com/en/stat/"+Uri.EscapeDataString(name);
    public static string OfficialSearchUrl(string name)=>"https://warthunder.com/en/community/searchplayers?name="+Uri.EscapeDataString(name);
}

// Uses the public JSON export explicitly linked by ThunderSkill's profile export page.
// No update POST, authentication extraction, anti-bot bypass, fuzzy nickname matching or HTML scraping.
public sealed class ThunderSkillClient : IDisposable
{
    private readonly HttpClient client;
    private readonly Dictionary<string,(DateTimeOffset Time,WarThunderPlayerStatsResult Value)> cache=[];
    private readonly object cacheGate=new();
    public ThunderSkillClient(bool direct=false,HttpMessageHandler? handler=null)
    { client=new(handler??new HttpClientHandler { UseProxy=!direct,AllowAutoRedirect=false }) { Timeout=Timeout.InfiniteTimeSpan }; }
    public async Task<WarThunderPlayerStatsResult> LookupAsync(string fullName,string mode="r",CancellationToken ct=default)
    {
        string name=WarThunderPlayerIdentity.LookupName(fullName),url=WarThunderPlayerIdentity.ProfileUrl(name);
        WarThunderPlayerStatsResult Result(string state,WarThunderPlayerStats? stats=null)=>new(state,stats,name,url);
        if(!WarThunderPlayerIdentity.Valid(name) || mode is not ("r" or "a" or "s")) return Result("invalid_query");
        string key=name+"\n"+mode;
        lock(cacheGate) if(cache.TryGetValue(key,out var prior) && DateTimeOffset.UtcNow-prior.Time<TimeSpan.FromMinutes(15)) return prior.Value;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct); cancel.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,url+"/export/json");
            request.Headers.Accept.ParseAdd("application/json");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel.Token).ConfigureAwait(false);
            if(!response.IsSuccessStatusCode) return Result((int)response.StatusCode switch { 403=>"blocked_or_private",404=>"not_found",429=>"rate_limited",_=>"http_error" });
            const int maximum=256*1024;
            if(response.Content.Headers.ContentLength>maximum) return Result("oversized");
            await using var input=await response.Content.ReadAsStreamAsync(cancel.Token).ConfigureAwait(false); using var buffer=new MemoryStream(); byte[] chunk=new byte[8192]; int n;
            while((n=await input.ReadAsync(chunk,cancel.Token).ConfigureAwait(false))>0) { if(buffer.Length+n>maximum) return Result("oversized"); buffer.Write(chunk,0,n); }
            var result=Parse(buffer.ToArray(),name,mode);
            if(result.Stats!=null)
            {
                lock(cacheGate)
                {
                    if(cache.Count>=128) cache.Remove(cache.MinBy(x=>x.Value.Time).Key);
                    cache[key]=(DateTimeOffset.UtcNow,result);
                }
            }
            return result;
        }
        catch(OperationCanceledException) { ct.ThrowIfCancellationRequested(); return Result("timeout"); }
        catch(ObjectDisposedException) { ct.ThrowIfCancellationRequested(); return Result("unavailable"); }
        catch(Exception ex) when(ex is HttpRequestException or IOException or JsonException) { return Result("unavailable"); }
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
    public void Dispose()=>client.Dispose();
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
