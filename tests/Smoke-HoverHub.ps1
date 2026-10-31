param([string]$VideoPath)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
. (Join-Path $projectRoot 'Use-HoverDotNet.ps1')
$appPath = Join-Path $projectRoot 'src\HoverHub.App\bin\Release\net10.0-windows10.0.19041.0\HoverHub.App.exe'
$cliPath = Join-Path $projectRoot 'src\HoverHub.Cli\bin\Release\net10.0\hover.dll'
if (Get-Process HoverHub.App -ErrorAction SilentlyContinue) { throw '请先退出 HoverHub，避免测试影响现有会话。' }
if (-not (Test-Path -LiteralPath $appPath)) { throw '请先构建 Release。' }

function Call-Hover([string[]]$CommandArgs, [bool]$ShouldSucceed = $true) {
    $result = (& dotnet $cliPath @CommandArgs | ConvertFrom-Json)
    if ($result.success -ne $ShouldSucceed) { throw ($result | ConvertTo-Json -Depth 6) }
    return $result
}
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Wait-Appearance([string]$Mode) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        Start-Sleep -Milliseconds 150
        $appearance = (Call-Hover @('system.status')).data.appearance
        if ($appearance.mode -eq $Mode -and -not $appearance.transitioning) { return $appearance }
    } while ($watch.Elapsed.TotalSeconds -lt 4)
    throw ('形态切换未完成：' + ($appearance | ConvertTo-Json))
}

$nativeCode = @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class HoverSmokeNative {
    public delegate bool EnumCallback(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wp, IntPtr lp);
    public static IntPtr VisibleWindow(uint pid) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) => { uint owner; GetWindowThreadProcessId(hwnd, out owner);
            if (owner == pid && IsWindowVisible(hwnd)) { found = hwnd; return false; } return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@
if (-not ('HoverSmokeNative' -as [type])) { Add-Type -TypeDefinition $nativeCode }
$layoutFile = Join-Path $env:LOCALAPPDATA 'HoverHub\layout.json'
$hadLayout = Test-Path -LiteralPath $layoutFile
$layoutBackup = if ($hadLayout) { [IO.File]::ReadAllBytes($layoutFile) } else { $null }
$started = Start-Process -FilePath $appPath -WindowStyle Hidden -PassThru
try {
    Start-Sleep -Milliseconds 1500
    $initial = (Call-Hover @('system.status')).data
    [void](Call-Hover @('ui.autowidth', '--value', 'off'))
    foreach ($switch in @('ui.network', 'ui.clash', 'ui.scroll', 'ui.lyrics.native', 'ui.cpu', 'ui.memory')) {
        [void](Call-Hover @($switch, '--value', 'invalid') $false)
        [void](Call-Hover @($switch, '--value', 'off'))
    }
    $hudOff = (Call-Hover @('hud.status')).data
    Assert (-not $hudOff.network.enabled -and $hudOff.clash.state -eq 'off' -and -not $hudOff.scrollOverflow) 'HUD 开关没有生效。'
    foreach ($switch in @('ui.network', 'ui.clash', 'ui.scroll', 'ui.lyrics.native')) { [void](Call-Hover @($switch, '--value', 'on')) }
    [void](Call-Hover @('ui.lyrics', '--value', 'off'))
    [void](Call-Hover @('ui.lyrics', '--value', 'invalid') $false)
    $lyricsOff = (Call-Hover @('lyrics.status')).data
    Assert (-not $lyricsOff.enabled -and -not $lyricsOff.timerActive) '关闭歌词后仍在刷新。'
    Start-Sleep -Milliseconds 500
    $lyricsStillOff = (Call-Hover @('lyrics.status')).data
    Assert ($lyricsStillOff.requests -eq $lyricsOff.requests -and $lyricsStillOff.ticks -eq $lyricsOff.ticks) '关闭歌词后仍在请求或刷新。'
    Write-Output 'PASS 歌词开关校验与关闭后停止请求和计时器'
    [void](Call-Hover @('ui.pulse.reset'))
    Assert $initial.visible '面板未显示。'
    $window = [HoverSmokeNative]::VisibleWindow($started.Id)
    Assert ($window -ne [IntPtr]::Zero) '没有可见原生窗口。'
    $styles = [HoverSmokeNative]::GetWindowLongPtrW($window, -20).ToInt64()
    Assert (($styles -band 0x08000000) -ne 0) '缺少 WS_EX_NOACTIVATE。'
    Assert (($styles -band 0x80) -ne 0) '缺少 WS_EX_TOOLWINDOW。'
    Assert ([HoverSmokeNative]::SendMessage($window, 0x21, [IntPtr]::Zero, [IntPtr]::Zero).ToInt64() -eq 3) 'WM_MOUSEACTIVATE 未返回 MA_NOACTIVATE。'
    Write-Output 'PASS 原生窗口样式与鼠标激活消息'

    foreach ($mode in @('micro', 'capsule', 'expanded')) {
        [void](Call-Hover @('ui.mode', '--value', $mode))
        [void](Call-Hover @('ui.edit', '--value', 'on'))
        [void](Call-Hover @('ui.layout.reset'))
        [void](Call-Hover @('ui.edit', '--value', 'off'))
    }

    [void](Call-Hover @('overlay.hide'))
    Assert (-not (Call-Hover @('system.status')).data.visible) '隐藏失败。'
    [void](Call-Hover @('overlay.show'))
    Assert ((Call-Hover @('system.status')).data.visible) '显示失败。'
    $beforeCompact = (Call-Hover @('system.status')).data.compact
    [void](Call-Hover @('overlay.compact'))
    Assert ((Call-Hover @('system.status')).data.compact -ne $beforeCompact) '收起切换失败。'
    [void](Call-Hover @('overlay.compact'))
    Write-Output 'PASS 命令显隐与紧凑模式'

    [void](Call-Hover @('ui.module', '--value', 'settings'))
    [void](Call-Hover @('ui.mode', '--value', 'micro'))
    $micro = Wait-Appearance 'micro'
    Assert ($micro.mode -eq 'micro' -and [Math]::Abs($micro.width - 88) -lt 1 -and [Math]::Abs($micro.height - 32) -lt 1) ('微型入口尺寸异常：' + ($micro | ConvertTo-Json))
    [void](Call-Hover @('ui.mode', '--value', 'capsule'))
    $capsule = Wait-Appearance 'capsule'
    Assert ($capsule.mode -eq 'capsule' -and [Math]::Abs($capsule.width - 200) -lt 1 -and [Math]::Abs($capsule.height - 40) -lt 1) ('胶囊尺寸异常：' + ($capsule | ConvertTo-Json))
    [void](Call-Hover @('ui.module', '--value', 'settings'))
    $expanded = Wait-Appearance 'expanded'
    Assert ($expanded.mode -eq 'expanded' -and $expanded.module -eq 'settings' -and [Math]::Abs($expanded.width - 340) -lt 1) '模块展开异常。'
    [void](Call-Hover @('ui.motion', '--value', 'off'))
    [void](Call-Hover @('ui.pulse') $false)
    Assert (-not (Call-Hover @('system.status')).data.appearance.pulseActive) '关闭动效后仍出现流光。'
    [void](Call-Hover @('ui.motion', '--value', 'on'))
    [void](Call-Hover @('ui.pulse.style', '--color', '#35E6D0', '--brightness', '90', '--width', '5', '--duration', '600', '--trail', '35', '--laps', '2'))
    [void](Call-Hover @('ui.pulse.style', '--color', '#GG0000') $false)
    [void](Call-Hover @('ui.pulse.style', '--duration', 'NaN') $false)
    [void](Call-Hover @('ui.pulse.style', '--laps', '1.5') $false)
    $customPulse = (Call-Hover @('system.status')).data.appearance.pulseStyle
    Assert ($customPulse.color -eq '#35E6D0' -and $customPulse.width -eq 5 -and $customPulse.durationMs -eq 600) '无效参数改变了已保存的流光配置。'
    [void](Call-Hover @('ui.pulse'))
    Assert ((Call-Hover @('system.status')).data.appearance.pulseActive) '流光测试未实际开始。'
    Start-Sleep -Milliseconds 750
    Assert (-not (Call-Hover @('system.status')).data.appearance.pulseActive) '流光没有按时停止。'
    [void](Call-Hover @('ui.pulse.style', '--enabled', 'off'))
    [void](Call-Hover @('video.volume', '--value', '30'))
    Assert (-not (Call-Hover @('system.status')).data.appearance.pulseActive) '关闭流光后操作事件仍触发动画。'
    [void](Call-Hover @('ui.pulse'))
    Assert ((Call-Hover @('system.status')).data.appearance.pulseActive) '关闭自动流光后无法手动测试。'
    [void](Call-Hover @('overlay.hide'))
    Assert (-not (Call-Hover @('system.status')).data.appearance.pulseActive) '隐藏面板没有停止流光。'
    [void](Call-Hover @('ui.pulse') $false)
    [void](Call-Hover @('overlay.show'))
    [void](Call-Hover @('ui.pulse.style', '--enabled', 'on'))
    [void](Call-Hover @('video.volume', '--value', '35'))
    Start-Sleep -Milliseconds 800
    Assert (-not (Call-Hover @('system.status')).data.appearance.pulseActive) '自动提示没有停止。'
    Write-Output 'PASS 自定义流光校验、测试、自动开关、有限时长及隐藏停止'
    [void](Call-Hover @('ui.module', '--value', 'media'))
    [void](Call-Hover @('ui.module', '--value', 'video'))
    $videoLayout = Wait-Appearance 'expanded'
    Assert ($videoLayout.module -eq 'video' -and $videoLayout.height -gt 400) '视频模块沿用了上一个模块的高度，控件可能被裁切。'
    [void](Call-Hover @('ui.module', '--value', 'media'))
    $mediaLayout = Wait-Appearance 'expanded'
    Assert ($mediaLayout.height -lt $videoLayout.height - 30) '音乐空状态没有按内容收回高度。'
    Write-Output 'PASS 三态尺寸、单模块切换与有限动效'

    [void](Call-Hover @('video.volume', '--value', 'NaN') $false)
    [void](Call-Hover @('video.open', '--path', 'Z:\__hoverhub_nonexistent__\video.mp4') $false)
    Assert ((Call-Hover @('system.status')).data.focus.overlayActivations -eq $initial.focus.overlayActivations) '测试期间工具抢占了前台。'
    Write-Output 'PASS 无效参数与后台命令焦点计数'

    [void](Call-Hover @('ui.mode', '--value', 'capsule'))
    $beforeEdit = Wait-Appearance 'capsule'
    [void](Call-Hover @('ui.layout', '--width', '280', '--height', '56') $false)
    [void](Call-Hover @('ui.edit', '--value', 'on'))
    [void](Call-Hover @('ui.layout', '--width', 'NaN', '--height', '56') $false)
    [void](Call-Hover @('ui.layout', '--width', '10', '--height', '2') $false)
    [void](Call-Hover @('ui.layout', '--width', '280', '--height', '56', '--left', '100', '--top', '120'))
    [void](Call-Hover @('ui.motion', '--value', 'off'))
    [void](Call-Hover @('ui.mode', '--value', 'micro') $false)
    [void](Call-Hover @('media.refresh'))
    $draft = (Call-Hover @('system.status')).data.appearance
    Assert ($draft.editing -and [Math]::Abs($draft.width - 280) -lt 1 -and [Math]::Abs($draft.height - 56) -lt 1) '后台刷新打断了布局编辑。'
    [void](Call-Hover @('ui.edit', '--value', 'cancel'))
    $cancelled = Wait-Appearance 'capsule'
    Assert ([Math]::Abs($cancelled.width - $beforeEdit.width) -lt 1 -and [Math]::Abs($cancelled.height - $beforeEdit.height) -lt 1 -and [Math]::Abs($cancelled.left - $beforeEdit.left) -lt 1 -and [Math]::Abs($cancelled.top - $beforeEdit.top) -lt 1) '取消没有恢复原布局。'
    [void](Call-Hover @('ui.edit', '--value', 'on'))
    [void](Call-Hover @('ui.layout', '--width', '280', '--height', '56', '--left', '100', '--top', '120'))
    [void](Call-Hover @('ui.edit', '--value', 'off'))
    [void](Call-Hover @('ui.mode', '--value', 'micro'))
    Assert ([Math]::Abs((Wait-Appearance 'micro').width - 88) -lt 1) '编辑胶囊改变了微型尺寸。'
    [void](Call-Hover @('ui.mode', '--value', 'capsule'))
    Assert ([Math]::Abs((Wait-Appearance 'capsule').width - 280) -lt 1) '切换形态丢失自定义尺寸。'
    [void](Call-Hover @('ui.lyrics', '--value', 'on'))
    [void](Call-Hover @('ui.opacity', '--value', '19') $false)
    [void](Call-Hover @('ui.opacity', '--value', '64'))
    [void](Call-Hover @('ui.cpu', '--value', 'off'))
    [void](Call-Hover @('ui.memory', '--value', 'on'))
    [void](Call-Hover @('ui.capsule.content', '--value', 'combined'))
    [void](Call-Hover @('media.priority', '--app', 'cloudmusic.exe'))
    [void](Call-Hover @('app.exit'))
    Assert ($started.WaitForExit(5000)) '持久化测试前无法退出。'
    $started = Start-Process -FilePath $appPath -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 1500
    $restored = Wait-Appearance 'capsule'
    Assert ($restored.pulseStyle.color -eq '#35E6D0' -and $restored.pulseStyle.width -eq 5 -and $restored.pulseStyle.trailPercent -eq 35) '重启后流光设置丢失。'
    [void](Call-Hover @('ui.pulse.reset'))
    Assert ((Call-Hover @('lyrics.status')).data.enabled) '重启后歌词开关没有恢复。'
    $restoredHud = (Call-Hover @('hud.status')).data
    Assert ($restored.opacityPercent -eq 64 -and -not $restoredHud.showCpu -and $restoredHud.showMemory -and $restoredHud.content -eq 'combined' -and $restoredHud.preferredMediaApp -eq 'cloudmusic.exe') '重启后透明度／显示项／胶囊内容／媒体优先级丢失。'
    [void](Call-Hover @('ui.opacity.reset'))
    [void](Call-Hover @('ui.cpu', '--value', 'on'))
    Assert ($restoredHud.network.enabled -and $restoredHud.scrollOverflow -and (Call-Hover @('lyrics.status')).data.nativeSync) '重启后 HUD 或原生进度开关丢失。'
    [void](Call-Hover @('ui.lyrics', '--value', 'off'))
    Assert (-not $restored.editing -and [Math]::Abs($restored.width - 280) -lt 1 -and [Math]::Abs($restored.height - 56) -lt 1 -and [Math]::Abs($restored.left - 100) -lt 1 -and [Math]::Abs($restored.top - 120) -lt 1) '重启后布局没有恢复。'
    [void](Call-Hover @('ui.edit', '--value', 'on'))
    [void](Call-Hover @('ui.layout.reset'))
    [void](Call-Hover @('ui.edit', '--value', 'off'))
    Assert ([Math]::Abs((Wait-Appearance 'capsule').width - 200) -lt 1) '默认尺寸未恢复。'
    [void](Call-Hover @('ui.mode', '--value', 'expanded'))
    [void](Call-Hover @('ui.edit', '--value', 'on'))
    [void](Call-Hover @('ui.layout', '--width', '420', '--height', '480'))
    [void](Call-Hover @('ui.edit', '--value', 'off'))
    [void](Call-Hover @('ui.module', '--value', 'settings'))
    $fixedExpanded = Wait-Appearance 'expanded'
    Assert ([Math]::Abs($fixedExpanded.width - 420) -lt 1 -and [Math]::Abs($fixedExpanded.height - 480) -lt 1) '模块切换没有保留自定义展开尺寸。'
    [void](Call-Hover @('ui.edit', '--value', 'on'))
    [void](Call-Hover @('ui.layout.reset'))
    [void](Call-Hover @('ui.edit', '--value', 'off'))
    [void](Call-Hover @('ui.edit', '--value', 'on'))
    [void](Call-Hover @('ui.layout', '--width', '500', '--height', '500'))
    [void](Call-Hover @('overlay.hide'))
    [void](Call-Hover @('overlay.show'))
    $afterHide = Wait-Appearance 'expanded'
    Assert (-not $afterHide.editing -and [Math]::Abs($afterHide.width - 340) -lt 1) '隐藏面板未取消未保存编辑。'
    Write-Output 'PASS 布局编辑校验、取消、形态隔离、保存重启与默认恢复'

    if ($VideoPath) {
        [void](Call-Hover @('video.open', '--path', (Resolve-Path -LiteralPath $VideoPath).Path))
        $watch = [Diagnostics.Stopwatch]::StartNew()
        do {
            Start-Sleep -Milliseconds 200
            $video = (Call-Hover @('system.status')).data.video
        } while (-not $video.ready -and $video.state -ne 'failed' -and $watch.Elapsed.TotalSeconds -lt 10)
        Assert $video.ready ('视频未完成解码：' + $video.error)
        [void](Call-Hover @('video.toggle'))
        [void](Call-Hover @('video.seek', '--seconds', '-2'))
        [void](Call-Hover @('video.volume', '--value', '25'))
        Assert ((Call-Hover @('system.status')).data.video.volume -eq 0.25) '视频音量未更新。'
        [void](Call-Hover @('video.stop'))
        Assert ((Call-Hover @('system.status')).data.video.state -eq 'closed') '视频未关闭。'
        Write-Output 'PASS 本地视频解码与控制'
    }

    $secondary = Start-Process -FilePath $appPath -WindowStyle Hidden -PassThru
    Assert ($secondary.WaitForExit(5000)) '重复实例没有退出。'
    Assert (@(Get-Process HoverHub.App).Count -eq 1) '单实例保护失败。'
    Assert ((Call-Hover @('system.status')).data.focus.overlayActivations -eq $initial.focus.overlayActivations) '重复启动或媒体控制改变了前台。'
    Write-Output 'PASS 单实例与连续焦点事件计数'
}
finally {
    if (-not $started.HasExited) {
        [void](Call-Hover @('app.exit'))
        if (-not $started.WaitForExit(5000)) { throw '退出命令未能结束测试实例。' }
    }
    if ($hadLayout) { [IO.File]::WriteAllBytes($layoutFile, $layoutBackup) }
    elseif (Test-Path -LiteralPath $layoutFile) { Remove-Item -LiteralPath $layoutFile }
}
