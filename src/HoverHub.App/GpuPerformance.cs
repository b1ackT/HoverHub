using System.Runtime.InteropServices;

namespace HoverHub.App;

// Windows GPU Engine counters: sum process instances per engine, then use the busiest engine.
internal sealed class GpuPerformance : IDisposable
{
    private readonly object gate=new();
    private nint query,counter;
    private bool disposed,attempted;
    internal double? Sample()
    {
        lock(gate)
        {
            if(disposed) return null;
            if(!attempted)
            {
                attempted=true;
                if(PdhOpenQueryW(null,0,out query)!=0 || PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",0,out counter)!=0) return null;
                PdhCollectQueryData(query); return null;
            }
            if(counter==0 || PdhCollectQueryData(query)!=0) return null;
            uint bytes=0,count=0;
            uint status=PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out count,0);
            if(status!=0x800007D2 || bytes==0 || bytes>16*1024*1024) return null;
            nint buffer=Marshal.AllocHGlobal((int)bytes);
            try
            {
                if(PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out count,buffer)!=0 || (long)count*Marshal.SizeOf<Item>()>bytes) return null;
                var engines=new Dictionary<string,double>();
                for(int i=0;i<count;i++)
                {
                    var item=Marshal.PtrToStructure<Item>(buffer+i*Marshal.SizeOf<Item>());
                    if(item.Status>1 || !double.IsFinite(item.Value) || item.Value<0) continue;
                    string name=Marshal.PtrToStringUni(item.Name) ?? "";
                    int start=name.IndexOf("_luid_",StringComparison.Ordinal);
                    if(start<0) continue;
                    string key=name[start..]; engines[key]=engines.GetValueOrDefault(key)+item.Value;
                }
                return engines.Count>0 ? Math.Clamp(engines.Values.Max(),0,100) : null;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }
    public void Dispose() { lock(gate) { disposed=true; if(query!=0) PdhCloseQuery(query); query=counter=0; } }
    [StructLayout(LayoutKind.Sequential)] private struct Item { internal nint Name; internal uint Status; internal double Value; }
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source,nuint data,out nint query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query,string path,nuint data,out nint counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(nint query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArrayW(nint counter,uint format,ref uint bytes,out uint count,nint items);
}
