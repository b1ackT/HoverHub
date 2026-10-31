using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using HoverHub.Core;
using Microsoft.Win32.SafeHandles;

namespace HoverHub.App;

// Read-only adapter for the locally verified cloudmusic.dll build. No hooks or writes.
internal sealed class NeteaseNativeTimeline : IDisposable
{
    private sealed record Reader(SafeProcessHandle Handle, nint Module);
    private readonly List<Reader> readers = [];
    private long nextScan;
    internal string State { get; private set; } = "idle";
    internal MediaTimeline? Read(long songId, bool playing)
    {
        if (Environment.TickCount64 >= nextScan)
        {
            Dispose(); nextScan = Environment.TickCount64 + 10000;
            foreach (var process in Process.GetProcessesByName("cloudmusic"))
            {
                using (process)
                {
                    try
                    {
                        foreach (ProcessModule module in process.Modules)
                        {
                            if (!module.ModuleName.Equals("cloudmusic.dll", StringComparison.OrdinalIgnoreCase) || module.ModuleMemorySize != 41054208 || new System.IO.FileInfo(module.FileName).Length != 37747192) continue;
                            var handle = OpenProcess(0x1010, false, process.Id);
                            if (!handle.IsInvalid) readers.Add(new(handle, module.BaseAddress)); else handle.Dispose();
                        }
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.IOException) { }
                }
            }
        }
        State = readers.Count == 0 ? "unsupported_build_or_not_running" : "track_not_matched";
        foreach (var reader in readers)
        {
            try
            {
                double position = BitConverter.ToDouble(Bytes(reader, reader.Module + 35288280, 8));
                double duration = BitConverter.ToDouble(Bytes(reader, reader.Module + 35735416, 8));
                if (!double.IsFinite(position) || !double.IsFinite(duration) || duration is <= 0 or > 86400 || position < 0 || position > duration + 1) continue;
                nint pointer = Pointer(reader, reader.Module + 35732080);
                foreach (int offset in new[] { 16, 0, 16 }) pointer = Pointer(reader, pointer + offset);
                nint slot = pointer + 104;
                byte[] value = Bytes(reader, slot, 32);
                ulong length = BitConverter.ToUInt64(value, 16), capacity = BitConverter.ToUInt64(value, 24);
                byte[] token = length is > 0 and <= 64 && capacity >= length
                    ? capacity == 15 && length <= 15 ? value[..(int)length] : Bytes(reader, Pointer(reader, slot), (int)length)
                    : Bytes(reader, Pointer(reader, slot), 64);
                string text = Encoding.ASCII.GetString(token).Split('\0')[0].Split('_')[0];
                if (!long.TryParse(text, out long id) || id != songId) continue;
                State = "reading";
                return new(position, duration, playing, 1, DateTimeOffset.UtcNow);
            }
            catch (InvalidOperationException) { }
        }
        return null;
    }
    private static nint Pointer(Reader reader, nint address) => (nint)BitConverter.ToInt64(Bytes(reader, address, 8));
    private static byte[] Bytes(Reader reader, nint address, int count)
    {
        if (address < 0x10000 || address.ToInt64() >= 0x800000000000) throw new InvalidOperationException();
        var buffer = new byte[count];
        if (!ReadProcessMemory(reader.Handle, address, buffer, (nuint)count, out nuint read) || read != (nuint)count) throw new InvalidOperationException();
        return buffer;
    }
    public void Dispose() { foreach (var reader in readers) reader.Handle.Dispose(); readers.Clear(); nextScan = 0; State = "idle"; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ReadProcessMemory(SafeProcessHandle process, nint address, byte[] buffer, nuint count, out nuint read);
}
