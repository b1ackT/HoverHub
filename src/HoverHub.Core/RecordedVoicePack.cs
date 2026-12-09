using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HoverHub.Core;
public sealed record RecordedVoiceEntry(string PhraseId,string Locale,string Text,string File,string TextSha256,double Duration);
public sealed class RecordedVoicePack
{
    private sealed record Manifest(int SchemaVersion,string VoiceId,string Name,RecordedVoiceEntry[] Entries);
    private readonly string directory;private readonly RecordedVoiceEntry[] entries;
    public string Name{get;}
    public string VoiceId{get;}
    public int Count=>entries.Length;
    public string Error{get;}
    private RecordedVoicePack(string folder,string name,string id,RecordedVoiceEntry[] values,string error=""){directory=folder;Name=name;VoiceId=id;entries=values;Error=error;}
    public static RecordedVoicePack Load(string folder)
    {
        try
        {
            string path=Path.Combine(folder,"manifest.json");if(!File.Exists(path))return new(folder,"","",[],"未安装录音包");
            if(new FileInfo(path).Length>1024*1024)throw new InvalidDataException("录音清单过大");
            var manifest=JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidDataException("无效清单");
            if(manifest.SchemaVersion!=1||manifest.Entries is not{Length:>0 and<=512})throw new InvalidDataException("不支持的录音清单版本／数量");
            foreach(var e in manifest.Entries)
            {
                if(e==null||string.IsNullOrWhiteSpace(e.File)||e.File.Length>180||!e.File.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_')||Path.GetFileName(e.File)!=e.File||!e.File.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)||e.Text is not{Length:>0 and<=1200}||e.Locale is not("en-US" or "zh-CN")||!double.IsFinite(e.Duration)||e.Duration is<=0 or>30||!CopilotVoiceBank.Phrases.Any(p=>p.Id==e.PhraseId&&p.Available))throw new InvalidDataException("无效录音条目");
                string hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(e.Text)));if(hash!=e.TextSha256)throw new InvalidDataException("录音文本校验失败");
            }
            return new(Path.GetFullPath(folder),manifest.Name,manifest.VoiceId,manifest.Entries);
        }
        catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException){return new(folder,"","",[],e.Message);}
    }
    public string? Resolve(CopilotCue cue)
    {
        if(cue.PhraseId.Length==0)return null;
        var match=entries.FirstOrDefault(e=>e.PhraseId==cue.PhraseId&&e.Locale==cue.Locale&&e.Text==cue.Text);
        if(match==null)return null;string path=Path.Combine(directory,match.File);
        try
        {
            var file=new FileInfo(path);if(!file.Exists||file.Length is<44 or>4*1024*1024)return null;
            using var stream=File.OpenRead(path);Span<byte> header=stackalloc byte[12];if(stream.Read(header)!=12||!header[..4].SequenceEqual("RIFF"u8)||!header[8..].SequenceEqual("WAVE"u8))return null;
            return path;
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
}
