using System.Text.Json;
using HoverHub.Core;

if (args.Length == 0 || args[0] is "--help" or "help")
{
    Console.WriteLine("""
    HoverHub CLI — 先启动 HoverHub.App
      hover system.status
      hover system.capabilities
      hover system.activity
      hover overlay.show | overlay.hide | overlay.toggle | overlay.compact
      hover ui.mode --value micro|capsule|expanded
      hover ui.module --value media|video|activity|settings
      hover ui.motion --value on|off
      hover ui.metrics --value on|off
      hover ui.lyrics --value on|off
      hover lyrics.status
      hover ui.opacity --value 70 | hover ui.opacity.reset
      hover ui.capsule.content --value lyrics|media|hud|combined
      hover ui.cpu --value on|off
      hover ui.memory --value on|off
      hover media.priority --session <会话 ID>
      hover media.priority --app cloudmusic.exe
      hover hud.status
      hover process.open | hover process.list | hover process.status
      hover process.select --pid <PID>
      hover process.group --value on|off
      hover ui.hud.fit --value on|off
      hover ui.hud.item --item appCpu --value on
      hover ui.hud.order --value cpu,memory,download,upload,clash,appCpu,appMemory
      hover ui.corners --value 60
      hover information.status | hover information.history
      hover information.publish --title "提示" --body "内容" --level important --seconds 6
      hover information.rule --source music --level important --seconds 6
      hover information.settings --visible 3 --seconds 6
      hover information.content --value on|off
      hover information.store --value on|off
      hover files.locks.open --path "D:\Files\example.txt"
      hover files.locks.query --path "D:\Files\example.txt"
      hover files.explorer.enable --value on|off
      hover files.explorer.status
      hover files.locks.release --path "D:\Files\example.txt" --pid <PID> --started <startTime> --mode close|force
      hover ui.pulse
      hover ui.pulse.style --color "#35E6D0" --brightness 100 --width 4 --duration 3000 --trail 30 --laps 2
      hover ui.pulse.style --enabled on|off
      hover ui.pulse.reset
      hover notifications.enable --value on|off
      hover notifications.status
      hover notifications.refresh
      hover notifications.test
      hover ui.edit --value on|off|cancel
      hover ui.layout --width 280 --height 56
      hover ui.layout.reset
      hover media.status | media.toggle | media.play | media.pause | media.next | media.previous
      hover media.pause --session <会话 ID>
      hover video.open --path "D:\Videos\sample.mp4"
      hover video.toggle | video.stop | video.seek --seconds 10
      hover app.exit

    通用形式：hover <command> [--key value ...]
    输出 JSON；退出码：0 成功，1 命令失败，2 参数/连接错误。
    """);
    return 0;
}
try
{
    var arguments = new Dictionary<string, object>();
    for (int i = 1; i < args.Length; i += 2)
    {
        if (!args[i].StartsWith("--", StringComparison.Ordinal) || args[i].Length <= 2 || i + 1 >= args.Length)
            throw new ArgumentException("参数必须使用 --key value 格式。");
        if (!arguments.TryAdd(args[i][2..], args[i + 1])) throw new ArgumentException("参数重复：" + args[i]);
    }
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var result = await LocalEndpoint.SendAsync(CommandRequest.Create(args[0], arguments), timeout.Token);
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions(Wire.Json) { WriteIndented = true }));
    return result.Success ? 0 : 1;
}
catch (Exception ex) when (ex is IOException or OperationCanceledException or ArgumentException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(JsonSerializer.Serialize(new { success = false, code = "connection_or_arguments", message = ex is OperationCanceledException ? "连接超时：确认 HoverHub 已启动且位于相同用户会话。" : ex.Message }, Wire.Json));
    return 2;
}
