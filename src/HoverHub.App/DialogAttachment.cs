using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace HoverHub.App;

internal sealed class DialogAttachment : IDisposable
{
    readonly Window companion;
    readonly nint dialog;
    readonly uint process;
    readonly Native.WinEvent events;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    nint hook;
    bool disposed, ended, queued;
    (int X, int Y, int Width, int Height)? placement;
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint window);
    internal nint Dialog => dialog;
    internal DialogAttachment(Window companion, nint dialog)
    {
        this.companion = companion; this.dialog = dialog;
        Native.GetWindowThreadProcessId(dialog, out process);
        events = OnEvent;
        hook = Native.SetWinEventHook(0x8000, 0x800B, 0, events, process, 0, 2);
        timer.Tick += (_, _) => Synchronize(); timer.Start();
        companion.Closed += (_, _) => Dispose();
        companion.SizeChanged += (_, _) => Schedule();
        Synchronize();
    }
    void OnEvent(nint _, uint ev, nint window, int obj, int child, uint thread, uint time)
    {
        if (window != dialog || obj != 0 || child != 0) return;
        if (ev == 0x8001) ended = true;
        Schedule();
    }
    void Schedule()
    {
        if (disposed || queued) return; queued = true;
        _ = companion.Dispatcher.BeginInvoke(() => { queued = false; Synchronize(); });
    }
    internal void Synchronize()
    {
        if (disposed) return;
        Native.GetWindowThreadProcessId(dialog, out var currentProcess);
        if (ended || !Native.IsWindow(dialog) || currentProcess != process) { companion.Close(); Dispose(); return; }
        if (!Native.IsWindowVisible(dialog) || Native.IsIconic(dialog)) { if (companion.IsVisible) companion.Hide(); return; }
        if (!Native.GetWindowRect(dialog, out var source)) return;
        double scale = Math.Max(96, GetDpiForWindow(dialog)) / 96d;
        var work = Native.WorkArea(dialog);
        int width = Math.Min((int)Math.Round(companion.Width * scale), work.Width);
        int height = Math.Min((int)Math.Round(companion.Height * scale), work.Height);
        var bounds = Place(source, work, width, height, (int)Math.Round(8 * scale));
        if (!companion.IsVisible) { companion.Show(); placement = null; }
        var next = (bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        if (placement == next) return;
        placement = next;
        Native.SetWindowPos(new WindowInteropHelper(companion).Handle, 0, bounds.Left, bounds.Top, bounds.Width, bounds.Height, 4 | 0x10);
    }
    internal static Native.Rect Place(Native.Rect source, Native.Rect work, int width, int height, int gap)
    {
        width = Math.Min(width, work.Width); height = Math.Min(height, work.Height);
        int x, y;
        if (work.Right - source.Right >= width + gap) { x = source.Right + gap; y = source.Top; }
        else if (source.Left - work.Left >= width + gap) { x = source.Left - gap - width; y = source.Top; }
        else if (work.Bottom - source.Bottom >= height + gap) { x = source.Left; y = source.Bottom + gap; }
        else if (source.Top - work.Top >= height + gap) { x = source.Left; y = source.Top - gap - height; }
        else { x = source.Left + source.Width / 2 < work.Left + work.Width / 2 ? source.Right + gap : source.Left - gap - width; y = source.Top; }
        x = Math.Clamp(x, work.Left, work.Right - width); y = Math.Clamp(y, work.Top, work.Bottom - height);
        return new() { Left = x, Top = y, Right = x + width, Bottom = y + height };
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true; timer.Stop();
        if (hook != 0) Native.UnhookWinEvent(hook); hook = 0;
    }
}
