using System.Text.Json;

namespace HoverHub.Core;

public sealed record WarThunderDogtag(string Key, DateTimeOffset RecordedAt, long EventId, long? InterfaceTime,
    string Player, string PlayerVehicle, string Victim, string VictimVehicle, string Kind);

public static class WarThunderDogtagParser
{
    public static WarThunderDogtag? Parse(WarThunderHudEvent item, string confirmedPlayer, string session, DateTimeOffset recordedAt)
    {
        string player=WarThunderClient.NormalizeHudText(confirmedPlayer).Trim();
        if(item.Channel!="damage" || item.Id<0 || player.Length is <1 or >160) return null;
        string text=WarThunderClient.NormalizeHudText(item.Message), prefix=player+" (";
        if(!text.StartsWith(prefix,StringComparison.Ordinal)) return null;
        foreach(var (separator,kind) in new[] { (") 击毁了 ","击毁"), (") 击落了 ","击落") })
        {
            int split=text.IndexOf(separator,prefix.Length,StringComparison.Ordinal);
            if(split<0) continue;
            string vehicle=text[prefix.Length..split], target=text[(split+separator.Length)..].Trim();
            int end=target.LastIndexOf(" (",StringComparison.Ordinal);
            // Player combatants include their vehicle in the log; trial targets, AI and weapons do not.
            if(end<=0 || !target.EndsWith(')')) return null;
            string victim=target[..end].Trim(), victimVehicle=target[(end+2)..^1];
            if(vehicle.Length is <1 or >160 || victim.Length is <1 or >160 || victimVehicle.Length is <1 or >160
                || victim==player) return null;
            string fingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
            return new(session+":"+item.Channel+":"+item.Id+":"+item.ServerTime+":"+fingerprint,recordedAt,item.Id,item.ServerTime,player,vehicle,victim,victimVehicle,kind);
        }
        return null;
    }
}

// Append-only local journal: retain all disk records; bound only the in-memory/history view.
public sealed class WarThunderDogtagJournal
{
    public const int RecentLimit=10000;
    private readonly List<WarThunderDogtag> recent=[];
    private readonly HashSet<string> keys=[];
    public string FilePath { get; }
    public IReadOnlyList<WarThunderDogtag> Recent => recent;
    public long Total { get; private set; }
    public string? Error { get; private set; }
    public WarThunderDogtagJournal(string path)
    {
        FilePath=path;
        if(!File.Exists(path)) return;
        try
        {
            foreach(string line in File.ReadLines(path))
            {
                if(line.Length is 0 or >16384) continue;
                try { if(JsonSerializer.Deserialize<WarThunderDogtag>(line) is { Key.Length: >0, Victim.Length: >0 } tag) Remember(tag); }
                catch(JsonException) { }
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { Error="狗牌记录读取失败："+ex.Message; }
    }
    private void Remember(WarThunderDogtag tag)
    {
        if(!keys.Add(tag.Key)) return;
        recent.Add(tag); Total++;
        if(recent.Count>RecentLimit) { keys.Remove(recent[0].Key); recent.RemoveAt(0); }
    }
    public bool Add(WarThunderDogtag tag)
    {
        if(keys.Contains(tag.Key)) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            bool separator=false;
            if(File.Exists(FilePath))
            {
                using var input=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                if(input.Length>0) { input.Seek(-1,SeekOrigin.End); separator=input.ReadByte()!='\n'; }
            }
            File.AppendAllText(FilePath,(separator ? Environment.NewLine : "")+JsonSerializer.Serialize(tag)+Environment.NewLine);
            Remember(tag); Error=null; return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { Error="狗牌未能保存："+ex.Message; return false; }
    }
}
