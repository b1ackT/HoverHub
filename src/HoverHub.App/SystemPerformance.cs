using System.Runtime.InteropServices;

namespace HoverHub.App;

internal sealed record SystemPerformanceSnapshot(double? CpuPercent, double? MemoryPercent, ulong UsedBytes, ulong TotalBytes);
internal sealed class SystemPerformance
{
    private ulong previousIdle, previousTotal;
    private bool primed;
    internal SystemPerformanceSnapshot Current { get; private set; } = new(null, null, 0, 0);
    internal SystemPerformanceSnapshot Sample()
    {
        double? cpu = null;
        if (GetSystemTimes(out ulong idle, out ulong kernel, out ulong user))
        {
            ulong total = kernel + user;
            if (primed && total > previousTotal && idle >= previousIdle)
                cpu = Math.Clamp(100d * (1 - (idle - previousIdle) / (double)(total - previousTotal)), 0, 100);
            previousIdle = idle; previousTotal = total; primed = true;
        }
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        Current = GlobalMemoryStatusEx(ref memory) && memory.Total > 0
            ? new(cpu, 100d * (memory.Total - memory.Available) / memory.Total, memory.Total - memory.Available, memory.Total)
            : new(cpu, null, 0, 0);
        return Current;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus
    {
        internal uint Length, Load;
        internal ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, Extended;
    }
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
