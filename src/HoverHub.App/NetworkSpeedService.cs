using System.Diagnostics;
using System.Net.NetworkInformation;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class NetworkSpeedService
{
    private NetworkInterface[] adapters = [];
    private readonly Dictionary<string, (long Received, long Sent)> previous = new();
    private long lastTime, nextScan;
    internal double Download { get; private set; }
    internal double Upload { get; private set; }
    internal int AdapterCount => adapters.Length;
    internal void Sample()
    {
        long now = Stopwatch.GetTimestamp();
        if (Environment.TickCount64 >= nextScan)
        {
            nextScan = Environment.TickCount64 + 15000;
            var all = NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up &&
                x.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211).ToArray();
            adapters = all.Where(x => !new[] { "virtual", "hyper-v", "vmware", "clash", "tun", "tap", "loopback", "vpn", "-wfp", "packet scheduler", "lightweight filter", "-qos", "虚拟" }
                .Any(word => (x.Name + " " + x.Description).Contains(word, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (adapters.Length == 0) adapters = all.Where(x => !new[] { "tun", "-wfp", "-qos", "packet scheduler" }.Any(word => x.Description.Contains(word, StringComparison.OrdinalIgnoreCase))).Take(1).ToArray();
            var ids = adapters.Select(x => x.Id).ToHashSet();
            foreach (string id in previous.Keys.Where(x => !ids.Contains(x)).ToArray()) previous.Remove(id);
        }
        double seconds = lastTime == 0 ? 0 : (now - lastTime) / (double)Stopwatch.Frequency;
        double down = 0, up = 0;
        foreach (var adapter in adapters)
        {
            try
            {
                var stats = adapter.GetIPv4Statistics();
                if (previous.TryGetValue(adapter.Id, out var before))
                {
                    down += ClashHud.BytesPerSecond(before.Received, stats.BytesReceived, seconds);
                    up += ClashHud.BytesPerSecond(before.Sent, stats.BytesSent, seconds);
                }
                previous[adapter.Id] = (stats.BytesReceived, stats.BytesSent);
            }
            catch (NetworkInformationException) { }
        }
        lastTime = now; Download = down; Upload = up;
    }
}
