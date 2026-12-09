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
    private readonly Func<int,int,int,int,bool>? mouseHandler;
    private nint hook;
    private nint hwnd;
    private uint threadId;
    private volatile bool enabled, disposed;
    private bool externallyEnabled=true;
    internal void SetEnabled(bool value){externallyEnabled=value;Update();}
    private readonly Thread inputThread;
    internal OverlayWheelHook(Window window, Action<int> zoom,Func<int,int,int,int,bool>? mouseHandler=null)
    {
        this.window = window; this.zoom = zoom;this.mouseHandler=mouseHandler; callback = OnMouse;
        window.IsVisibleChanged += VisibilityChanged;
        window.Closed += Closed;
        inputThread = new Thread(InputLoop) { IsBackground = true, Name = "HoverHub mouse input" };
        inputThread.Start();
        Update();
    }
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => Update();
    private void Closed(object? sender, EventArgs e) => Dispose();
    private void Update()
    {
        hwnd = new WindowInteropHelper(window).Handle;
        enabled = window.IsVisible && !disposed && externallyEnabled;
        if (threadId != 0) PostThreadMessageW(threadId, 0x8001, 0, 0);
    }
    private void InputLoop()
    {
        // WH_MOUSE_LL is dispatched to its installing thread. Never install it on
        // the WPF dispatcher: a slow render would stall every system mouse event.
        PeekMessageW(out _, 0, 0, 0, 0);
        threadId = GetCurrentThreadId();
        try
        {
            while (!disposed)
            {
                if (enabled && hook == 0) hook = SetWindowsHookExW(14, callback, GetModuleHandleW(null), 0);
                if (!enabled && hook != 0) { UnhookWindowsHookEx(hook); hook = 0; }
                if (GetMessageW(out var message, 0, 0, 0) <= 0) break;
            }
        }
        finally { if (hook != 0) UnhookWindowsHookEx(hook); hook = 0; threadId = 0; }
    }
    internal bool Installed => enabled && hook != 0;
    internal bool HandleWheel(int delta, bool control, int x, int y)
    {
        if (!control || delta == 0 || !enabled || disposed || hwnd == 0) return false;
        if (!Native.GetWindowRect(hwnd, out var bounds) || x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom) return false;
        // Coalesce persistence in the owner; never do disk/network work inside the hook.
        window.Dispatcher.BeginInvoke(() => { if (window.IsVisible) zoom(delta); });
        return true;
    }
    private nint OnMouse(int code, nint message, nint data)
    {
        if(code>=0&&mouseHandler!=null)
        {
            var input=Marshal.PtrToStructure<MouseData>(data);
            try{if((input.Flags&1)==0&&enabled&&!disposed&&mouseHandler((int)message,input.X,input.Y,unchecked((short)(input.Data>>16))))return 1;}catch(InvalidOperationException)when(window.Dispatcher.HasShutdownStarted){}
        }
        if (mouseHandler==null && code >= 0 && message == 0x020A)
        {
            var wheel = Marshal.PtrToStructure<MouseData>(data);
            if (HandleWheel(unchecked((short)(wheel.Data >> 16)), (GetAsyncKeyState(0x11) & 0x8000) != 0, wheel.X, wheel.Y)) return 1;
        }
        return CallNextHookEx(hook, code, message, data);
    }
    public void Dispose()
    {
        disposed = true; enabled = false;
        if (threadId != 0) PostThreadMessageW(threadId, 0x0012, 0, 0);
        window.IsVisibleChanged -= VisibilityChanged; window.Closed -= Closed;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MouseData { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int id, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Hwnd; public uint Id; public nuint WParam; public nint LParam; public uint Time; public int X,Y; public uint Private; }
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern int GetMessageW(out Message message,nint hwnd,uint min,uint max);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Message message,nint hwnd,uint min,uint max,uint remove);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread,uint message,nuint w,nint l);
}
