using System.Text.Json;
using System.Threading.Channels;

namespace HoverHub.Core;

/// <summary>Bounded, asynchronous local snapshots; independent of behavior-tree execution.</summary>
public sealed class CopilotFlightRecorder : IAsyncDisposable
{
    public sealed record Summary(int Samples,double? MinAltitude,double? MaxAltitude,double? MinIas,double? MaxIas,double FuelUsed,double? MaxRpm);
    private Summary summary=new(0,null,null,null,null,0,null);
    private double? previousFuel;
    private string? previousAircraft,previousMap;
    public Summary Stats{get{lock(gate)return summary;}}
    private readonly Channel<string> channel=Channel.CreateBounded<string>(new BoundedChannelOptions(256){FullMode=BoundedChannelFullMode.Wait,SingleReader=true});
    private readonly Task writer;
    private readonly object gate=new();
    private DateTimeOffset? previous;
    private DateTimeOffset lastWrite;
    private double seconds;
    private int dropped;
    public int Dropped=>Volatile.Read(ref dropped);
    public string? Error{get;private set;}
    public double ValidSeconds{get{lock(gate)return seconds;}}
    public CopilotFlightRecorder(string directory)
    {
        writer=Task.Run(async()=>
        {
            try
            {
                Directory.CreateDirectory(directory);
                // Separate session files, bounded total retention (20 files, at most 8 MiB each).
                foreach(var f in new DirectoryInfo(directory).GetFiles("flight-*.jsonl").OrderByDescending(x=>x.LastWriteTimeUtc).Skip(19))f.Delete();
                string path=Path.Combine(directory,"flight-"+DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N")[..6]+".jsonl");
                using var file=new StreamWriter(path,false);
                long written=0;
                await foreach(var line in channel.Reader.ReadAllAsync())
                {
                    if(written>8*1024*1024){Interlocked.Increment(ref dropped);continue;}
                    await file.WriteLineAsync(line);written+=System.Text.Encoding.UTF8.GetByteCount(line)+1;
                    await file.FlushAsync();
                }
            }
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){Error=e.Message;channel.Writer.TryComplete();}
        });
    }
    public void Observe(BoardSnapshot board,bool save)
    {
        if(board.Simulated)return;
        lock(gate)
        {
            if(previous is{ } t && board.Bool("telemetry.valid")){double elapsed=(board.Time-t).TotalSeconds;if(elapsed is >0 and <=1)seconds+=elapsed;}
            if(board.Bool("telemetry.valid"))
            {
                double? N(string key)=>board.Get(key) is{Value:double n,Validity:BoardValidity.Valid}?n:null;
                double? Min(double? a,double? b)=>a==null?b:b==null?a:Math.Min(a.Value,b.Value);
                double? Max(double? a,double? b)=>a==null?b:b==null?a:Math.Max(a.Value,b.Value);
                var altitude=N("flight.altitude");var ias=N("flight.ias");var fuel=N("aircraft.fuel");
                string? aircraft=board.Text("aircraft.type"),map=board.Text("map.id");
                bool continuous=previous is{} time&&(board.Time-time).TotalSeconds is>0 and<=1&&aircraft==previousAircraft&&map==previousMap;
                double used=continuous&&previousFuel is double old&&fuel is double current&&old>current?old-current:0;
                summary=new(summary.Samples+1,Min(summary.MinAltitude,altitude),Max(summary.MaxAltitude,altitude),Min(summary.MinIas,ias),Max(summary.MaxIas,ias),summary.FuelUsed+used,Max(summary.MaxRpm,N("engine.rpm")));
                previousFuel=fuel;previousAircraft=aircraft;previousMap=map;
            }else previousFuel=null;
            previous=board.Bool("telemetry.valid")?board.Time:null;
            if(!save || board.Time-lastWrite<TimeSpan.FromSeconds(1))return;lastWrite=board.Time;
        }
        // Do not archive player names, HUD chat, cloud prompts or credentials.
        Append(JsonSerializer.Serialize(new{schemaVersion=1,kind="snapshot",time=board.Time,values=board.Values.Where(x=>x.Key.StartsWith("flight.")||x.Key.StartsWith("aircraft.")||x.Key.StartsWith("engine.")||x.Key.StartsWith("map.")||x.Key.StartsWith("telemetry.")||x.Key.StartsWith("session.")||x.Key.StartsWith("combat.")||x.Key.StartsWith("copilot.")).ToDictionary(x=>x.Key,x=>new{x.Value.Value,x.Value.Validity,x.Value.Source,x.Value.Provenance,x.Value.Updated,x.Value.Inferred,x.Value.Confidence})}));
    }
    public void Mark(string kind,string detail,DateTimeOffset time)=>Append(JsonSerializer.Serialize(new{schemaVersion=1,kind,time,detail}));
    private void Append(string line){if(!channel.Writer.TryWrite(line))Interlocked.Increment(ref dropped);}
    public async ValueTask DisposeAsync(){channel.Writer.TryComplete();await writer.ConfigureAwait(false);}
    public static BoardSnapshot Replay(string line,BlackboardRegistry registry)
    {
        using var doc=JsonDocument.Parse(line);var root=doc.RootElement;
        if(root.GetProperty("kind").GetString()!="snapshot")throw new InvalidDataException("不是遥测快照");
        var values=new List<(string,object?,string,BoardValidity)>();
        foreach(var d in registry.Definitions)
        {
            if(!root.GetProperty("values").TryGetProperty(d.Key,out var cell))continue;
            var v=cell.GetProperty("Value");object? value=v.ValueKind switch{JsonValueKind.Number=>v.GetDouble(),JsonValueKind.True=>true,JsonValueKind.False=>false,JsonValueKind.String=>v.GetString(),_=>null};
            var validity=cell.GetProperty("Validity").ValueKind==JsonValueKind.Number?(BoardValidity)cell.GetProperty("Validity").GetInt32():Enum.Parse<BoardValidity>(cell.GetProperty("Validity").GetString()!);
            values.Add((d.Key,value,"历史回放",validity));
        }
        return registry.Snapshot(root.GetProperty("time").GetDateTimeOffset(),values.ToArray()) with{Simulated=true};
    }
}
