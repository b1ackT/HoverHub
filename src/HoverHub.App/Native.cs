using System.Runtime.InteropServices;
using System.Text;

namespace HoverHub.App;

internal static class Native
{
    // Triggered only by the user's explicit native-notification action, never by arrival.
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    internal static void OpenNotificationCenter()
    {
        byte key = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? (byte)0x4E : (byte)0x41;
        keybd_event(0x5B, 0, 0, 0); keybd_event(key, 0, 0, 0);
        keybd_event(key, 0, 2, 0); keybd_event(0x5B, 0, 2, 0);
    }
    internal const long NoActivate = 0x08000000, ToolWindow = 0x80;
    [StructLayout(LayoutKind.Sequential)] internal struct CursorPoint{internal int X,Y;}
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out CursorPoint point);
    internal delegate void WinEvent(nint hook, uint ev, nint hwnd, int objectId, int childId, uint threadId, uint time);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int capacity);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll", SetLastError = true)] internal static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] internal static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")] internal static extern nint SetWinEventHook(uint min, uint max, nint module, WinEvent callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("gdi32.dll")] internal static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(nint value);
    [DllImport("user32.dll")] internal static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out Rect rectangle);
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { internal int Left, Top, Right, Bottom; internal int Width => Right - Left; internal int Height => Bottom - Top; }
    internal static string Class(nint hwnd) { var text = new StringBuilder(256); GetClassName(hwnd, text, text.Capacity); return text.ToString(); }
    internal static bool Own(nint hwnd) { GetWindowThreadProcessId(hwnd, out uint pid); return pid == Environment.ProcessId; }
    internal static Rect WorkArea(nint hwnd)
    {
        var area = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
        return new() { Left = area.Left, Top = area.Top, Right = area.Right, Bottom = area.Bottom };
    }

    internal static string Title(nint hwnd)
    {
        var text = new StringBuilder(512); GetWindowText(hwnd, text, text.Capacity); return text.ToString();
    }
}

internal sealed record FocusSnapshot(string Hwnd, uint ProcessId, bool OverlayForeground, long Changes, long OverlayActivations,
    bool IntentionalForeground = false, long IntentionalActivations = 0);

internal sealed class ForegroundTracker : IDisposable
{
    private readonly Native.WinEvent callback;
    private readonly nint hook;
    private readonly object gate = new();
    private readonly HashSet<nint> overlays = [];
    private readonly HashSet<nint> intentional = [];
    private long changes, overlayActivations, intentionalActivations;
    internal ForegroundTracker(nint overlay)
    {
        overlays.Add(overlay);
        callback = (_, _, hwnd, _, _, _, _) =>
        {
            Interlocked.Increment(ref changes);
            bool owned, allowed;
            lock (gate) { owned = overlays.Contains(hwnd); allowed = intentional.Contains(hwnd); }
            if (owned && allowed) Interlocked.Increment(ref intentionalActivations);
            else if (owned)
            {
                Interlocked.Increment(ref overlayActivations);
                FileLog.Write("focus", "Overlay became foreground. Focus guarantee violated.");
            }
        };
        hook = Native.SetWinEventHook(3, 3, 0, callback, 0, 0, 0); // EVENT_SYSTEM_FOREGROUND, out of context
        if (hook == 0) FileLog.Write("focus", "Foreground event hook unavailable; snapshot checks remain active.");
    }
    internal FocusSnapshot Snapshot()
    {
        var hwnd = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(hwnd, out var pid);
        bool owned, allowed; lock (gate) { owned = overlays.Contains(hwnd); allowed = intentional.Contains(hwnd); }
        return new($"0x{hwnd:X}", pid, owned, Interlocked.Read(ref changes), Interlocked.Read(ref overlayActivations), owned && allowed, Interlocked.Read(ref intentionalActivations));
    }
    internal void Track(nint hwnd) { if (hwnd != 0) lock (gate) overlays.Add(hwnd); }
    internal void Untrack(nint hwnd) { lock (gate) { overlays.Remove(hwnd); intentional.Remove(hwnd); } }
    internal void AllowActivation(nint hwnd, bool allowed) { lock (gate) { if (allowed) intentional.Add(hwnd); else intentional.Remove(hwnd); } }
    public void Dispose() { if (hook != 0) Native.UnhookWinEvent(hook); GC.KeepAlive(callback); }
}
