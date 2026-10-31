$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
. (Join-Path $projectRoot 'Use-HoverDotNet.ps1')
if (Get-Process HoverHub.App -ErrorAction SilentlyContinue) { throw '请先退出 HoverHub。' }
$appPath = Join-Path $projectRoot 'src\HoverHub.App\bin\Release\net10.0-windows10.0.19041.0\HoverHub.App.exe'
$cliPath = Join-Path $projectRoot 'src\HoverHub.Cli\bin\Release\net10.0\hover.dll'
$layoutFile = Join-Path $env:LOCALAPPDATA 'HoverHub\layout.json'
$backup = if (Test-Path -LiteralPath $layoutFile) { [IO.File]::ReadAllBytes($layoutFile) } else { $null }
function Call-Notification([string[]]$Arguments) {
    $result = (& dotnet $cliPath @Arguments | ConvertFrom-Json)
    if (-not $result.success) { throw ($result | ConvertTo-Json -Depth 5) }
    return $result.data
}
function Assert([bool]$Value, [string]$Message) { if (-not $Value) { throw $Message } }
function Wait-NewNotification([long]$Before) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        Start-Sleep -Milliseconds 150
        $state = Call-Notification @('notifications.status')
        if ($state.received -gt $Before) { return $state }
    } while ($watch.Elapsed.TotalSeconds -lt 8)
    throw 'Windows 测试通知没有进入监听器。'
}
$started = Start-Process -FilePath $appPath -WindowStyle Hidden -PassThru
try {
    Start-Sleep -Milliseconds 1500
    $initial = Call-Notification @('notifications.status')
    if ($initial.access -ne 'Allowed') { throw '需要先由用户完成 Windows 通知访问授权；测试不会自动授权。' }
    [void](Call-Notification @('ui.lyrics','--value','off'))
    [void](Call-Notification @('ui.motion','--value','on'))
    [void](Call-Notification @('ui.pulse.style','--enabled','on','--duration','3000'))
    [void](Call-Notification @('notifications.enable','--value','on'))
    $before = Call-Notification @('notifications.status')
    [void](Call-Notification @('notifications.test'))
    $observed = Wait-NewNotification $before.received
    Assert ((Call-Notification @('system.status')).appearance.pulseActive) '真实系统通知没有触发流光。'
    Write-Output ('PASS real Windows toast -> notification listener -> pulse (' + $observed.transport + ')')
    [void](Call-Notification @('overlay.hide'))
    [void](Call-Notification @('notifications.test'))
    $hidden = Wait-NewNotification $observed.received
    $hiddenWindow = Call-Notification @('system.status')
    Assert (-not $hiddenWindow.visible -and -not $hiddenWindow.appearance.pulseActive -and $hidden.trayAvailable) '隐藏时弹回面板或托盘消失。'
    [void](Call-Notification @('overlay.show'))
    Assert ((Call-Notification @('system.status')).appearance.pulseActive) '恢复后没有显示待处理通知流光。'
    [void](Call-Notification @('ui.module','--value','activity'))
    Assert ((Call-Notification @('notifications.status')).unread -eq 0) '查看动态后托盘未读计数未清除。'
    [void](Call-Notification @('notifications.enable','--value','off'))
    $off = Call-Notification @('notifications.status')
    Start-Sleep -Milliseconds 2300
    $stillOff = Call-Notification @('notifications.status')
    Assert (-not $stillOff.enabled -and $stillOff.transport -eq 'none' -and $stillOff.syncs -eq $off.syncs) '关闭后仍在监听。'
    Write-Output 'PASS hidden tray, pending notification, acknowledge and stopped listener'
}
finally {
    if (-not $started.HasExited) { [void](Call-Notification @('app.exit')); if (-not $started.WaitForExit(5000)) { throw '测试实例无法退出。' } }
    if ($null -ne $backup) { [IO.File]::WriteAllBytes($layoutFile,$backup) }
    elseif (Test-Path -LiteralPath $layoutFile) { Remove-Item -LiteralPath $layoutFile }
}
