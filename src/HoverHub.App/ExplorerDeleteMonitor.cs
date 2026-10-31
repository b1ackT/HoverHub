using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using System.Windows.Threading;

namespace HoverHub.App;

// Adapted from Desktop-hover. Observe Explorer dialogs; leave the shell delete operation intact.
internal sealed class ExplorerDeleteMonitor : IDisposable
{
    private readonly Dispatcher dispatcher;
    private readonly Native.WinEvent callback;
    private readonly List<nint> hooks = [];
    private readonly Dictionary<nint, string> seen = [];
    private string[] selection = [];
    private DateTime selectedAt;
    private nint selectionWindow;
    private bool selecting, scanning;
    private int generation;
    internal bool Enabled => hooks.Count == 5;
    internal long Detections { get; private set; }
    internal event Action<nint, string[]>? Detected;
    internal ExplorerDeleteMonitor(Dispatcher dispatcher) { this.dispatcher = dispatcher; callback = OnEvent; }
    internal bool Configure(bool enabled)
    {
        Dispose(); if (!enabled) return true;
        foreach (var (first, last) in new[] { (3u, 3u), (0x10u, 0x10u), (0x8002u, 0x8002u), (0x800Cu, 0x800Cu), (0x8006u, 0x8009u) })
        {
            nint hook = Native.SetWinEventHook(first, last, 0, callback, 0, 0, 2);
            if (hook == 0) { Dispose(); return false; } hooks.Add(hook);
        }
        ObserveSelection(Native.GetForegroundWindow()); return true;
    }
    private void OnEvent(nint hook, uint ev, nint window, int obj, int child, uint thread, uint time)
    {
        if (!Enabled || window == 0 || dispatcher.HasShutdownStarted) return;
        if (ev == 3 || ev is >= 0x8006 and <= 0x8009)
        {
            nint root = Native.GetAncestor(window, 2);
            if (Native.Class(root) == "CabinetWClass") _ = dispatcher.BeginInvoke(() => ObserveSelection(root));
        }
        nint dialog = Native.Class(window) is "#32770" or "OperationStatusWindow" ? window : Native.GetAncestor(window, 2);
        if (Native.Class(dialog) is "#32770" or "OperationStatusWindow") _ = dispatcher.BeginInvoke(() => InspectDialog(dialog));
    }
    private async void ObserveSelection(nint window)
    {
        if (!Enabled || selecting || Native.Class(window) != "CabinetWClass") return;
        selecting = true; int epoch = generation;
        try
        {
            var paths = await Task.Run(() => ExplorerSelection.Read(window));
            if (Enabled && generation == epoch) { selection = paths; selectionWindow = window; selectedAt = DateTime.UtcNow; }
        }
        catch (Exception) { /* Explorer can close or change tabs while queried. */ }
        finally { selecting = false; }
    }
    private async void InspectDialog(nint window)
    {
        if (!Enabled || scanning || Native.Own(window) || !Native.IsWindowVisible(window) ||
            selection.Length == 0 || DateTime.UtcNow - selectedAt > TimeSpan.FromMinutes(2)) return;
        Native.GetWindowThreadProcessId(window, out uint pid);
        try { using var process = Process.GetProcessById((int)pid); if (!process.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return; }
        scanning = true; int epoch = generation; var snapshot = selection.ToArray(); nint explorerWindow = selectionWindow;
        try
        {
            await Task.Delay(150);
            if (!Native.IsWindow(explorerWindow)) return;
            var freshSelection = await Task.Run(() => ExplorerSelection.Read(explorerWindow));
            if (freshSelection.Length > 0) snapshot = freshSelection;
            else if (DateTime.UtcNow - selectedAt > TimeSpan.FromSeconds(5)) return;
            string text = await Task.Run(() =>
            {
                var dialog = AutomationElement.FromHandle(window);
                var values = dialog.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                return string.Join("\n", values.Cast<AutomationElement>().Take(200).Select(x => x.Current.Name));
            });
            if (!Enabled || generation != epoch || !Native.IsWindow(window) || !Native.IsWindowVisible(window)) return;
            if (!IsFileInUseTitle(Native.Title(window)) && !IsFileInUseTitle(text) && !IsOccupiedMessage(text)) return;
            string[] matches = MatchPaths(snapshot, text);
            if (matches.Length == 0) return;
            string identity = string.Join("|", matches.Order(StringComparer.OrdinalIgnoreCase));
            if (seen.GetValueOrDefault(window) == identity) return;
            Detections++; Detected?.Invoke(window, matches);
            if (Enabled && generation == epoch) seen[window] = identity;
        }
        catch (Exception) { /* A transient/inaccessible Explorer dialog must not break the host. */ }
        finally { scanning = false; }
    }
    internal void Forget(nint dialog) => seen.Remove(dialog);
    internal static bool IsFileInUseTitle(string title) => new[] { "File In Use", "Folder In Use", "文件正在使用", "文件夹正在使用", "正在使用文件", "正在使用文件夹" }.Any(x => title.Contains(x, StringComparison.OrdinalIgnoreCase));
    internal static bool IsOccupiedMessage(string text) => new[] { "文件已在", "文件夹或文件已在", "文件在另一个程序", "file is open in", "folder or a file in it is open" }.Any(x => text.Contains(x, StringComparison.OrdinalIgnoreCase));
    internal static string[] MatchPaths(IEnumerable<string> paths, string text) => paths.Where(path =>
    {
        string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
        if (name.Length == 0) return false;
        string stem = Path.GetFileNameWithoutExtension(name);
        return System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![\p{L}\p{N}_.-])" + System.Text.RegularExpressions.Regex.Escape(name) + @"(?![\p{L}\p{N}_.-])", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            || text.Split('\n').Any(line => string.Equals(line.Trim(), stem, StringComparison.OrdinalIgnoreCase));
    }).ToArray();
    public void Dispose()
    {
        generation++;
        foreach (nint hook in hooks) Native.UnhookWinEvent(hook);
        hooks.Clear(); selection = []; seen.Clear();
    }
}
