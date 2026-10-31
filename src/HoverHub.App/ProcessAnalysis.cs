using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed record ProcessChoice(int Pid, long Started, string Name) { public string Label => $"{Name} · PID {Pid}"; }
internal sealed record ProcessPoint(DateTimeOffset Time, double? CpuPercent, long WorkingSet, long PrivateBytes, int Processes);
internal sealed class ProcessSampler
{
    internal ProcessChoice? Target { get; private set; }
    internal string State { get; private set; } = "not_selected";
    internal string Detail { get; private set; } = "";
    internal List<ProcessPoint> History { get; } = [];
    private readonly Dictionary<(int, long), TimeSpan> previous = [];
    private long previousTime;
    internal static ProcessChoice[] List()
    {
        var choices = new List<ProcessChoice>();
        foreach (var process in Process.GetProcesses())
            using (process) { try { choices.Add(new(process.Id, process.StartTime.ToUniversalTime().Ticks, process.ProcessName)); } catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { } }
        return choices.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Pid).ToArray();
    }
    internal void Select(int pid)
    {
        using var process = Process.GetProcessById(pid);
        Target = new(pid, process.StartTime.ToUniversalTime().Ticks, process.ProcessName);
        Reset(); State = "sampling";
    }
    internal void Reset() { previous.Clear(); previousTime = 0; History.Clear(); }
    internal ProcessPoint? Sample(bool group)
    {
        if (Target == null) return null;
        try
        {
            using var root = Process.GetProcessById(Target.Pid);
            if (root.StartTime.ToUniversalTime().Ticks != Target.Started) { State = "identity_changed"; return null; }
            string? executable = null;
            try { executable = root.MainModule?.FileName; } catch (Win32Exception) { }
            long now = Stopwatch.GetTimestamp();
            double seconds = previousTime == 0 ? 0 : (now - previousTime) / (double)Stopwatch.Frequency;
            double cpuSeconds = 0; long working = 0, memory = 0; int count = 0, skipped = 0;
            var next = new Dictionary<(int, long), TimeSpan>();
            var candidates = group && executable != null ? Process.GetProcessesByName(root.ProcessName) : [Process.GetProcessById(root.Id)];
            foreach (var process in candidates)
                using (process)
                {
                    try
                    {
                        if (process.Id != root.Id && !string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase)) continue;
                        var key = (process.Id, process.StartTime.ToUniversalTime().Ticks); var cpu = process.TotalProcessorTime;
                        if (previous.TryGetValue(key, out var before)) cpuSeconds += Math.Max(0, (cpu - before).TotalSeconds);
                        next[key] = cpu; working += process.WorkingSet64; memory += process.PrivateMemorySize64; count++;
                    }
                    catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException) { skipped++; }
                }
            previous.Clear(); foreach (var pair in next) previous[pair.Key] = pair.Value; previousTime = now;
            if (count == 0) { State = "unavailable"; Detail = "无法读取目标进程计数器，未将缺失数据记为零。"; return null; }
            var point = new ProcessPoint(DateTimeOffset.Now, seconds > 0 ? Math.Clamp(cpuSeconds / seconds / Environment.ProcessorCount * 100, 0, 100) : null, working, memory, count);
            History.Add(point); while (History.Count > 120) History.RemoveAt(0);
            State = count > 0 ? "sampling" : "unavailable";
            Detail = group ? "同一可执行文件的可访问进程合计；工作集包含共享页，可能重复计算。" : "单个 PID 实例；CPU 按整机逻辑处理器归一化。";
            if (skipped > 0 || group && executable == null) Detail += " 部分进程或路径不可读取，结果可能不完整。";
            return point;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        { State = ex is Win32Exception ? "access_denied" : "exited"; return null; }
    }
}

public partial class MainWindow
{
    private readonly ProcessSampler processSampler = new();
    private bool updatingProcessChoices;
    private void RegisterProcessCommands()
    {
        router.Register("process.open", "打开并定位应用占用分析", (r, ct) => OnUi(r, () =>
        {
            SetModule("settings"); SetView("expanded"); ProcessAnalysisExpander.IsExpanded = true;
            Dispatcher.BeginInvoke(() => ProcessAnalysisExpander.BringIntoView());
            RefreshProcessesClick(this, new RoutedEventArgs()); return CommandResult.Ok(r, "已打开应用占用分析。");
        }, ct));
        router.Register("process.list", "列出可读取身份的本机进程", async (r, ct) => CommandResult.Ok(r, "本机进程", await Task.Run(ProcessSampler.List, ct)));
        router.Register("process.select", "选择分析的 PID 实例", (r, ct) => OnUi(r, () =>
        {
            if (!int.TryParse(r.String("pid"), out int pid)) return CommandResult.Fail(r, "invalid_arguments", "请提供 pid。");
            processSampler.Select(pid); SampleProcess();
            return CommandResult.Ok(r, "已选择应用实例；PID 被复用时停止采样。");
        }, ct));
        router.Register("process.group", "开关同一可执行文件的进程合计", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 为 on/off。");
            preferences.MonitorAppGroup = r.String("value") == "on"; preferences.Save(); processSampler.Reset(); SampleProcess(); return CommandResult.Ok(r, "应用采样范围已保存。");
        }, ct));
        router.Register("process.status", "读取所选应用 CPU、工作集、私有内存和最近 120 个样本", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "应用占用分析", new
        { state = processSampler.State, target = processSampler.Target, group = preferences.MonitorAppGroup, detail = processSampler.Detail, samples = processSampler.History.ToArray() }), ct));
    }
    private void SampleProcess()
    {
        if (!IsVisible || closing) return;
        var sample = processSampler.Sample(preferences.MonitorAppGroup);
        ProcessGroupButton.Content = preferences.MonitorAppGroup ? "同应用多进程合计：开启" : "同应用多进程合计：关闭";
        ProcessAnalysisText.Text = sample == null ? "应用分析：" + (processSampler.State switch { "not_selected" => "请刷新并选择进程", "exited" => "目标已退出", "identity_changed" => "PID 身份变化，已停止", _ => "目标不可访问" }) :
            $"{processSampler.Target?.Name} · {sample.Processes} 个进程\nCPU  {(sample.CpuPercent is double cpu ? $"{cpu:F1}%" : "采样中")}\n工作集  {sample.WorkingSet / 1048576d:F1} MiB    私有提交  {sample.PrivateBytes / 1048576d:F1} MiB\n" + processSampler.Detail;
        var points = processSampler.History;
        if (points.Count > 0)
        {
            double width = Math.Max(100, ProcessChart.ActualWidth), height = 64;
            ProcessCpuLine.Points = new PointCollection(points.Select((x, i) => new Point(i * width / Math.Max(1, points.Count - 1), height - (x.CpuPercent ?? 0) * height / 100)));
            double maximum = Math.Max(1, points.Max(x => (double)x.WorkingSet));
            ProcessMemoryLine.Points = new PointCollection(points.Select((x, i) => new Point(i * width / Math.Max(1, points.Count - 1), height - x.WorkingSet * height / maximum)));
        }
    }
    private async void RefreshProcessesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var choices = await Task.Run(ProcessSampler.List); if (closing) return;
            updatingProcessChoices = true; ProcessSelector.ItemsSource = choices;
            ProcessSelector.SelectedItem = choices.FirstOrDefault(x => x.Pid == processSampler.Target?.Pid && x.Started == processSampler.Target.Started);
        }
        finally { updatingProcessChoices = false; }
    }
    private async void ProcessSelected(object sender, SelectionChangedEventArgs e)
    { if (!updatingProcessChoices && ProcessSelector.SelectedItem is ProcessChoice choice) await ExecuteAsync("process.select", new { pid = choice.Pid.ToString() }); }
    private async void ProcessGroupClick(object sender, RoutedEventArgs e) => await ExecuteAsync("process.group", new { value = preferences.MonitorAppGroup ? "off" : "on" });
}
