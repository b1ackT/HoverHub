using System.Text.Json;

namespace HoverHub.Core;

// A media-only view model. Game telemetry and notification payloads never populate this record.
public sealed record MusicSessionState(string SessionId,string Source,string Title,string Artist,string Playback,
    byte[]? Cover,MediaTimeline? Timeline,bool MetadataValid)
{
    public string DisplayTitle=>MetadataValid?Title:"媒体已连接";
    public bool Playing=>Playback=="Playing";
    public double? Duration=>ValidTimeline(Timeline)?Timeline!.Duration:null;
    public double? Progress(DateTimeOffset now)=>ValidTimeline(Timeline)?Timeline!.At(now)/Timeline.Duration:null;
    public static bool ValidTimeline(MediaTimeline? timeline)=>timeline is {} t && double.IsFinite(t.Position+t.Duration+t.Rate)
        && t.Duration is >0 and <=604800 && t.Position>=0 && t.Position<=t.Duration+1 && t.Rate is >=0 and <=16
        && (!t.Playing || DateTimeOffset.UtcNow-t.UpdatedAt<TimeSpan.FromSeconds(Math.Max(120,t.Duration*2)))
        && t.UpdatedAt>DateTimeOffset.UnixEpoch && t.UpdatedAt<=DateTimeOffset.UtcNow.AddSeconds(5);
    public static string Text(string? text)
    {
        string value=new((text??"").Where(c=>!char.IsControl(c)).Take(512).ToArray());value=value.Trim();
        if(value.StartsWith("music:",StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return "";
        if(value.StartsWith('{') || value.StartsWith('['))
        {
            try{using var json=JsonDocument.Parse(value);if(json.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array)return "";}
            catch(JsonException){if(value.Contains('"'))return "";}
        }
        return value;
    }
    public static string SourceLabel(string? source)
    {
        string value=(source??"").Replace("music:","",StringComparison.OrdinalIgnoreCase);
        if(value.Contains("cloudmusic",StringComparison.OrdinalIgnoreCase))return "网易云音乐";
        if(value.Contains("spotify",StringComparison.OrdinalIgnoreCase))return "Spotify";
        if(value.Contains("qqmusic",StringComparison.OrdinalIgnoreCase))return "QQ 音乐";
        if(value.Contains("msedge",StringComparison.OrdinalIgnoreCase) || value.Contains("chrome",StringComparison.OrdinalIgnoreCase) || value.Contains("firefox",StringComparison.OrdinalIgnoreCase))return "浏览器媒体";
        return "系统媒体";
    }
    public static MusicSessionState Create(string id,string source,string title,string artist,string playback,MediaTimeline? timeline=null,byte[]? cover=null)
    {string clean=Text(title);return new(id,SourceLabel(source),clean,Text(artist),playback,cover,ValidTimeline(timeline)?timeline:null,clean.Length>0);}
}
