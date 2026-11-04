using System.Text.Json;

namespace HoverHub.Core;

public sealed class TeamStreakJournal
{
    public string FilePath { get; }
    public long Total { get; private set; }
    public string? Error { get; private set; }
    private readonly Queue<TeamStreakObservation> recent=[];
    public TeamStreakObservation[] Recent=>recent.ToArray();
    public TeamStreakJournal(string path)
    {
        FilePath=path;
        if(!File.Exists(path)) return;
        try
        {
            foreach(string line in File.ReadLines(path))
            {
                if(line.Length is <1 or >16384) continue;
                try { if(JsonSerializer.Deserialize<TeamStreakObservation>(line) is { Player.Length: >0 } item) Remember(item); }
                catch(JsonException) { }
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { Error="连杀历史读取失败。"; }
    }
    private void Remember(TeamStreakObservation item)
    { Total++; recent.Enqueue(item); while(recent.Count>500) recent.Dequeue(); }
    public bool Append(IReadOnlyList<TeamStreakObservation> items)
    {
        if(items.Count==0) return true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            bool separator=false;
            if(File.Exists(FilePath))
            {
                using var input=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                if(input.Length>0) { input.Seek(-1,SeekOrigin.End); separator=input.ReadByte()!='\n'; }
            }
            File.AppendAllText(FilePath,(separator?Environment.NewLine:"")+string.Join(Environment.NewLine,items.Select(x=>JsonSerializer.Serialize(x)))+Environment.NewLine);
            foreach(var item in items) Remember(item); Error=null; return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { Error="连杀历史未能保存。"; return false; }
    }
}
