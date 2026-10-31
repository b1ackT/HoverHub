using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace HoverHub.App;

// Adapted from the user's Desktop-hover FileLocks.cs, using Restart Manager.
internal static class FileLockService
{
    internal sealed record Owner(int Pid, string Name, string Executable, string Service, string Started, long StartTime)
    { public string Label => $"{Name} · PID {Pid}"; }
    internal sealed record Result(string Path, int FileCount, bool Limited, int DeleteAccessError, Owner[] Owners, string Detail);
    internal static Result Query(string path, CancellationToken token) => Query([path], token);
    internal static Result Query(string[] paths, CancellationToken token)
    {
        if (paths.Length is 0 or > 256) throw new ArgumentException("请提供 1–256 个文件或目录。");
        if (paths.Any(x => !System.IO.Path.IsPathFullyQualified(x))) throw new ArgumentException("请提供完整路径。");
        paths = paths.Select(System.IO.Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool limited = false; int accessError = 0;
        foreach (string target in paths)
        {
            token.ThrowIfCancellationRequested();
            if (!System.IO.Path.IsPathFullyQualified(target) || !File.Exists(target) && !Directory.Exists(target)) throw new FileNotFoundException("请提供存在的文件或目录完整路径。");
            using (var probe = CreateFile(target, 0x10000, 7, 0, 3, 0x02000000, 0))
            {
                int error = probe.IsInvalid ? Marshal.GetLastWin32Error() : 0;
                if (error is 32 or 33 || accessError == 0) accessError = error;
            }
            if (Directory.Exists(target))
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (string file in Directory.EnumerateFiles(target, "*", options))
                { token.ThrowIfCancellationRequested(); if (files.Count == 10000) { limited = true; break; } files.Add(file); }
            }
            else if (files.Count < 10000) files.Add(target); else limited = true;
        }
        string path = string.Join(Environment.NewLine, paths);
        string detail = (limited ? "仅检查前 10000 个文件。\n" : "") + "Restart Manager 返回文件使用者；持有文件不一定阻止删除。受保护进程、目录句柄、无法访问的内容和短暂占用可能无法完整列出。";
        token.ThrowIfCancellationRequested();
        if (files.Count == 0) return new(path, 0, limited, accessError, [], "目录中没有可查询的普通文件。\n" + detail);
        Check(RmStartSession(out uint session, 0, new StringBuilder(33)));
        try
        {
            foreach (string[] chunk in files.Chunk(128)) { token.ThrowIfCancellationRequested(); Check(RmRegisterResources(session, (uint)chunk.Length, chunk, 0, 0, 0, 0)); }
            uint count = 0, reasons = 0;
            int status = RmGetList(session, out uint needed, ref count, null, ref reasons);
            var owners = new List<Owner>();
            for (int retry = 0; status == 234 && retry < 5; retry++)
            {
                token.ThrowIfCancellationRequested();
                if (needed > 10000) throw new InvalidDataException("文件使用者数量超过查询上限。");
                var info = new ProcessInfo[needed]; count = (uint)info.Length;
                status = RmGetList(session, out needed, ref count, info, ref reasons);
                if (status != 0) continue;
                foreach (var item in info.Take((int)count))
                {
                    token.ThrowIfCancellationRequested();
                    int pid = (int)item.Process.Pid; string name = item.Name, executable = "不可读取（可能已退出或权限不足）";
                    try { using var process = Process.GetProcessById(pid); name = process.ProcessName + " · " + item.Name; executable = process.MainModule?.FileName ?? executable; }
                    catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException) { }
                    long started = ((long)item.Process.Started.dwHighDateTime << 32) | (uint)item.Process.Started.dwLowDateTime;
                    owners.Add(new(pid, name, executable, item.Service, started > 0 ? DateTime.FromFileTimeUtc(started).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : "未知", started));
                }
            }
            Check(status); token.ThrowIfCancellationRequested();
            return new(path, files.Count, limited, accessError, owners.OrderBy(x => x.Pid).ToArray(), detail);
        }
        finally { RmEndSession(session); }
    }
    internal static bool CanEnd(Owner owner) => owner.Pid > 4 && owner.Pid != Environment.ProcessId && owner.StartTime > 0;
    internal sealed record ReleaseResult(string State, bool Exited, Result Refreshed);
    internal static ReleaseResult Release(string[] paths, int pid, long started, bool force, CancellationToken token)
    {
        var current = Query(paths, token);
        var owner = current.Owners.FirstOrDefault(x => x.Pid == pid && x.StartTime == started);
        if (owner == null) return new("not_owner", false, current);
        string state = End(owner, force);
        var existing = paths.Where(x => File.Exists(x) || Directory.Exists(x)).ToArray();
        var refreshed = existing.Length > 0 ? Query(existing, token) : new Result(string.Join(Environment.NewLine, paths), 0, false, 2, [], "目标已不存在或当前无法访问，请确认路径。结束操作本身不删除文件。");
        return new(state, state is "exited" or "already_exited", refreshed);
    }
    internal static string End(Owner owner, bool force)
    {
        if (!CanEnd(owner)) throw new InvalidOperationException("不能结束 HoverHub 自身、系统进程或身份不明的进程。");
        using var process = OpenProcess(0x1000 | 0x100000u | (force ? 1u : 0u), false, owner.Pid);
        if (process.IsInvalid) { int error = Marshal.GetLastWin32Error(); if (error == 87) return "already_exited"; throw new Win32Exception(error); }
        if (!GetProcessTimes(process, out FILETIME created, out _, out _, out _)) throw new Win32Exception(Marshal.GetLastWin32Error());
        long identity = ((long)created.dwHighDateTime << 32) | (uint)created.dwLowDateTime;
        if (identity != owner.StartTime) throw new InvalidOperationException("进程身份已经变化，请重新查询，不能按过期 PID 结束程序。");
        if (!IsProcessCritical(process, out bool critical)) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (critical) throw new InvalidOperationException("Windows 关键进程不能在这里结束。");
        if (WaitForSingleObject(process, 0) == 0) return "already_exited";
        if (force)
        {
            if (!TerminateProcess(process, 1)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return WaitForSingleObject(process, 5000) == 0 ? "exited" : "exit_pending";
        }
        try { using var managed = Process.GetProcessById(owner.Pid); if (!managed.CloseMainWindow()) return "no_main_window"; }
        catch (ArgumentException) { return "already_exited"; }
        return WaitForSingleObject(process, 2000) == 0 ? "exited" : "close_requested";
    }
    internal static string Report(Result result)
    {
        string access = result.DeleteAccessError switch { 0 => "删除访问探测成功", 32 or 33 => "存在共享冲突", 5 => "删除访问被拒绝（权限／保护属性，不能直接认定为文件占用）", _ => "删除访问返回系统错误 " + result.DeleteAccessError };
        var text = new StringBuilder().AppendLine(result.Path).AppendLine($"已检查 {result.FileCount} 个文件 · {access}").AppendLine();
        if (result.Owners.Length == 0) text.AppendLine("未发现文件使用者；这不代表已确认文件完全未被占用。");
        foreach (var owner in result.Owners) text.AppendLine($"{owner.Name}\nPID  {owner.Pid}\n程序  {owner.Executable}\n启动  {owner.Started}\n服务  {(owner.Service.Length == 0 ? "—" : owner.Service)}\n");
        return text.AppendLine(result.Detail).ToString();
    }
    private static void Check(int status) { if (status != 0) throw new Win32Exception(status); }
    [StructLayout(LayoutKind.Sequential)] private struct UniqueProcess { internal uint Pid; internal FILETIME Started; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct ProcessInfo
    {
        internal UniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string Service;
        internal uint Type, Status, Session;
        [MarshalAs(UnmanagedType.Bool)] internal bool Restartable;
    }
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern int RmStartSession(out uint session, uint flags, StringBuilder key);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern int RmRegisterResources(uint session, uint files, string[] names, uint apps, nint processes, uint services, nint serviceNames);
    [DllImport("rstrtmgr.dll")] private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] ProcessInfo[]? info, ref uint reasons);
    [DllImport("rstrtmgr.dll")] private static extern int RmEndSession(uint session);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFile(string path, uint access, uint sharing, nint security, uint creation, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(SafeProcessHandle process, out FILETIME created, out FILETIME exited, out FILETIME kernel, out FILETIME user);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool IsProcessCritical(SafeProcessHandle process, [MarshalAs(UnmanagedType.Bool)] out bool critical);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(SafeProcessHandle process, uint code);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);
}
