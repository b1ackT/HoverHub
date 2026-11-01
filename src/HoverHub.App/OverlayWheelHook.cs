using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace HoverHub.App;

// Click-through windows do not reliably receive inactive-window wheel messages.
// Only consume Ctrl+wheel inside this visible overlay; all other input passes through.
internal sealed class OverlayWheelHook : IDisposable
{
    private delegate nint HookProc(int code, nint message, nint data);
    private readonly HookProc callback;
    private readonly Window window;
    private readonly Action<int> zoom;
    private nint hook;
    internal OverlayWheelHook(Window window, Action<int> zoom)
    {
        this.window = window; this.zoom = zoom; callback = OnMouse;
        window.IsVisibleChanged += VisibilityChanged;
        window.Closed += Closed;
        Update();
    }
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => Update();
    private void Closed(object? sender, EventArgs e) => Dispose();
    private void Update()
    {
        if (window.IsVisible && hook == 0) hook = SetWindowsHookExW(14, callback, GetModuleHandleW(null), 0);
        if (!window.IsVisible && hook != 0) { UnhookWindowsHookEx(hook); hook = 0; }
    }
    internal bool Installed => hook != 0;
    internal bool HandleWheel(int delta, bool control, int x, int y)
    {
        if (!control || delta == 0 || !window.IsVisible) return false;
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (!Native.GetWindowRect(hwnd, out var bounds) || x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom) return false;
        // Coalesce persistence in the owner; never do disk/network work inside the hook.
        window.Dispatcher.BeginInvoke(() => { if (window.IsVisible) zoom(delta); });
        return true;
    }
    private nint OnMouse(int code, nint message, nint data)
    {
        if (code >= 0 && message == 0x020A)
        {
            var wheel = Marshal.PtrToStructure<MouseData>(data);
            if (HandleWheel(unchecked((short)(wheel.Data >> 16)), (GetAsyncKeyState(0x11) & 0x8000) != 0, wheel.X, wheel.Y)) return 1;
        }
        return CallNextHookEx(hook, code, message, data);
    }
    public void Dispose()
    {
        if (hook != 0) UnhookWindowsHookEx(hook);
        hook = 0; window.IsVisibleChanged -= VisibilityChanged; window.Closed -= Closed;
        GC.KeepAlive(callback);
    }
    [StructLayout(LayoutKind.Sequential)] private struct MouseData { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int id, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}
