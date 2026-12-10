using System.Text.Json;
using HoverHub.Core;

if (args.Length == 0 || args[0] is "--help" or "help")
{
    Console.WriteLine("""
    HoverHub CLI — 先启动 HoverHub.App
      hover system.status
      hover copilot.tactics.status
      hover copilot.return.status
      hover copilot.ground.status
      hover copilot.session.status
      hover ui.font.scale --value 125
      hover ui.overlay.position --window hud --x 50 --y 10
      hover ui.performance.status
      hover copilot.return.select --id friendly-1
      hover copilot.mission.state --value auto|ENTRY|CLIMBING|ENGAGING|RTB|APPROACHING|DEAD
      hover playerstats.auto --value on|off
      hover hud.notice.layout --value morph|card|flow
      hover hud.combat.audio.status
      hover hud.combat.audio.configure --grade double --voiceEnabled on --effectsEnabled on
      hover hud.combat.audio.configure --grade double --voice C:\audio\double.wav
      hover hud.combat.audio.preview --grade double
      hover copilot.voice.command --text winchester
      hover copilot.authoring.capabilities
      hover copilot.authoring.export --path C:\path\copilot-backup.json
      hover copilot.authoring.validate --path C:\path\copilot.json
      hover copilot.authoring.apply --path C:\path\copilot.json
      hover copilot.authoring.run --value on|off
      hover copilot.authoring.state --machine climb --value long_climb
      hover copilot.authoring.speak --id long_climb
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
      hover hud.widgets.open | hover hud.widgets.status
      hover hud.widget.add --kind cpu
      hover hud.widget.remove --id <模块ID>
      hover hud.widget.move --id <模块ID> --index 0
      hover hud.widget.configure --id <模块ID> --fontScale 1.2 --span 2 --label on
      hover hud.widgets.configure --columns 0 --font 12 --scale on --autoHeight on
      hover hud.combat.status | hover hud.combat.preview --rating double
      hover hud.combat.configure --markerSeconds 0.25 --infoSeconds 1.6 --marker x --infoIcon none
      hover hud.combat.configure --markerImage C:\icons\hit.png --showInfo on
      hover hud.presentation.status
      hover hud.preview --type music --title "歌曲名称" --body "歌手" --seconds 6
      hover hud.detail --value on|off
      hover hud.performance --value on|off
      hover ambient.configure --enabled on --pointer off --glow on --defer on
      hover ambient.context --value focus|available|auto
      hover ambient.open | hover ambient.retreat | hover ambient.read
      hover ambient.pin --value on|off
      hover ambient.configure --quiet on|off
      hover ambient.status
      hover radar.demo | hover radar.stop | hover radar.status | hover radar.diagnose
      hover radar.air.status | hover radar.rwr.status
      hover radar.air.scale.observed
      hover radar.configure --size 240 --opacity 80 --ghost 8 --near 0.35 --exit 0.45
      hover radar.reset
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
