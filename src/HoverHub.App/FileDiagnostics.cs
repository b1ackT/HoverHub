using System.Windows;
using System.Windows.Interop;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private FileLockWindow? fileLockWindow;
    private ExplorerDeleteMonitor? explorerDeleteMonitor;
    private readonly List<FileLockWindow> attachedDiagnostics = [];
    private void InitializeFileDiagnostics()
    {
        explorerDeleteMonitor = new ExplorerDeleteMonitor(Dispatcher);
        explorerDeleteMonitor.Detected += (dialog, paths) =>
        {
            foreach (var previous in attachedDiagnostics.Where(x => x.AttachedDialog == dialog).ToArray()) previous.Close();
            var window = new FileLockWindow { Opacity = preferences.WindowOpacityPercent / 100 };
            TrackDiagnosticWindow(window); attachedDiagnostics.Add(window);
            window.Closed += (_, _) => { attachedDiagnostics.Remove(window); explorerDeleteMonitor.Forget(dialog); };
            try { window.ShowAttached(dialog, paths); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            { window.Close(); StatusText.Text = "自动诊断窗口未能附着，请手动打开文件占用诊断。"; }
        };
        explorerDeleteMonitor.Configure(preferences.ExplorerDeleteDiagnostics); UpdateExplorerDiagnosticLabel();
    }
    private void TrackDiagnosticWindow(FileLockWindow window)
    {
        window.Loaded += (_, _) => CornerStyling.Apply(window, preferences.CornerPercent);
        nint trackedHandle = 0;
        window.SourceInitialized += (_, _) => { trackedHandle = new WindowInteropHelper(window).Handle; foreground?.Track(trackedHandle); foreground?.AllowActivation(trackedHandle, true); };
        window.Closed += (_, _) => foreground?.Untrack(trackedHandle);
    }
    private void UpdateExplorerDiagnosticLabel() => ExplorerDiagnosticButton.Content = explorerDeleteMonitor?.Enabled == true
        ? "Explorer 删除占用联动       开启" : preferences.ExplorerDeleteDiagnostics ? "Explorer 联动未能启动，点击重试" : "Explorer 删除占用联动       关闭";
    private void CleanupFileDiagnostics()
    {
        explorerDeleteMonitor?.Dispose();
        foreach (var window in attachedDiagnostics.ToArray()) window.Close();
        fileLockWindow?.Close();
    }
    private async void ExplorerDiagnosticClick(object sender, RoutedEventArgs e) =>
        await ExecuteAsync("files.explorer.enable", new { value = explorerDeleteMonitor?.Enabled == true ? "off" : "on" });
    private void RegisterFileDiagnosticCommands()
    {
        router.Register("files.explorer.enable", "开关 Explorer 删除占用提示联动，不执行删除", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 on 或 off。");
            bool enabled = r.String("value") == "on";
            preferences.ExplorerDeleteDiagnostics = enabled;
            bool configured = explorerDeleteMonitor!.Configure(enabled);
            if (!enabled) foreach (var window in attachedDiagnostics.ToArray()) window.Close();
            preferences.Save(); UpdateExplorerDiagnosticLabel();
            return configured ? CommandResult.Ok(r, enabled ? "已安装 Explorer 删除占用观察钩子。" : "已卸载 Explorer 删除占用观察钩子。")
                : CommandResult.Fail(r, "hook_unavailable", "观察钩子启动失败，请重试或手动诊断。");
        }, ct));
        router.Register("files.explorer.status", "读取 Explorer 联动状态", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "Explorer 诊断状态", new
        { enabled = explorerDeleteMonitor?.Enabled ?? false, detections = explorerDeleteMonitor?.Detections ?? 0, companions = attachedDiagnostics.Count }), ct));
        router.Register("files.locks.open", "打开文件占用诊断桌面窗口（允许输入并取得焦点）", async (r, ct) =>
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (fileLockWindow == null)
                {
                    var window = new FileLockWindow { Opacity = preferences.WindowOpacityPercent / 100 }; fileLockWindow = window;
                    TrackDiagnosticWindow(window);
                    window.Closed += (_, _) => { if (fileLockWindow == window) fileLockWindow = null; };
                }
                fileLockWindow.Show(); fileLockWindow.Activate();
                if (r.String("path") is string path) _ = fileLockWindow.QueryAsync(path);
            });
            return CommandResult.Ok(r, "已打开文件占用诊断桌面窗口。");
        }, preservesForeground: false);
        router.Register("files.locks.query", "只读查询文件或目录使用者，不结束进程、不修改文件", async (r, ct) =>
        {
            if (r.String("path") is not string path) return CommandResult.Fail(r, "invalid_path", "请提供 path。");
            var result = await Task.Run(() => FileLockService.Query(path, ct), ct);
            return CommandResult.Ok(r, "文件使用者查询完成；未列出不代表已确认完全未被占用。", result);
        });
        router.Register("files.locks.release", "重新核对文件占用与 PID/启动时间后请求关闭或强制结束指定程序", async (r, ct) =>
        {
            if (r.String("path") is not string path || !int.TryParse(r.String("pid"), out int pid) || !long.TryParse(r.String("started"), out long started) || r.String("mode") is not ("close" or "force"))
                return CommandResult.Fail(r, "invalid_arguments", "请提供 path、pid、查询结果中的 started（StartTime）和 mode close|force。");
            var result = await Task.Run(() => FileLockService.Release([path], pid, started, r.String("mode") == "force", ct), ct);
            return CommandResult.Ok(r, result.Exited ? "程序已退出，文件已重新检查。" : "操作结果请查看 state 和 refreshed；未把请求关闭当作已退出。", result);
        });
    }
}
