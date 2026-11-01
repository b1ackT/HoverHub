$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'Use-HoverDotNet.ps1')
if (Get-Process HoverHub.App -ErrorAction SilentlyContinue) { throw '请先退出 HoverHub。' }
$app = Join-Path $root 'src\HoverHub.App\bin\Release\net10.0-windows10.0.19041.0\HoverHub.App.exe'
$cli = Join-Path $root 'src\HoverHub.Cli\bin\Release\net10.0\hover.dll'
$data = Join-Path $env:LOCALAPPDATA 'HoverHub'
$backup = @{}
foreach ($name in @('layout.json','information-history.json')) {
    $file = Join-Path $data $name
    $backup[$name] = if ([IO.File]::Exists($file)) { [IO.File]::ReadAllBytes($file) } else { $null }
}
function Call-Info([string[]]$Arguments) {
    $result = & dotnet $cli @Arguments | ConvertFrom-Json
    if (-not $result.success) { throw ($result | ConvertTo-Json -Depth 8) }
    return $result.data
}
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
$started = Start-Process $app -WindowStyle Hidden -PassThru
$child = $null
try {
    Start-Sleep -Milliseconds 1600
    [void](Call-Info @('information.store','--value','off'))
    [void](Call-Info @('notifications.enable','--value','off'))
    [void](Call-Info @('information.rule','--source','music','--level','ignore','--seconds','3'))
    [void](Call-Info @('information.rule','--source','operation','--level','ignore','--seconds','3'))
    [void](Call-Info @('information.clear'))
    [void](Call-Info @('information.settings','--visible','2','--seconds','3'))
    [void](Call-Info @('information.rule','--source','manual','--level','important','--seconds','3'))
    $focus = (Call-Info @('system.status')).focus.overlayActivations
    $first = Call-Info @('information.publish','--source','test:one','--title','原创重要提示一','--body','参考 SVG 的小胶囊，独立于音乐歌词。')
    $second = Call-Info @('information.publish','--source','test:two','--title','原创重要提示二','--body','第二条同时显示。')
    $third = Call-Info @('information.publish','--source','test:three','--title','原创重要提示三','--body','第三条更新同一个 HUD 的摘要，历史保留前三条。')
    Start-Sleep -Milliseconds 350
    $state = Call-Info @('information.status')
    Assert ($state.active.Count -eq 1 -and $state.active[0].id -eq $third.id -and $state.queued -eq 0 -and $state.overlayVisible) 'Shared HUD latest message or history aggregation failed.'
    $imagePath = Join-Path $root ('artifacts\information-' + [Guid]::NewGuid().ToString('N') + '.png')
    [void](Call-Info @('information.snapshot','--path',$imagePath))
    Start-Sleep -Milliseconds 3100
    $promoted = Call-Info @('information.status')
    Assert ($promoted.active.Count -eq 0 -and $promoted.queued -eq 0) 'Shared HUD dwell did not expire without replaying older messages.'
    [void](Call-Info @('information.dismiss','--id',$third.id))
    [void](Call-Info @('ui.motion','--value','on'))
    [void](Call-Info @('ui.pulse.style','--screen','off','--timing','laps','--lapSeconds','0.5','--laps','2','--pattern','top-down','--enabled','on'))
    [void](Call-Info @('information.publish','--title','原创基础提示','--level','basic','--seconds','2'))
    Assert ((Call-Info @('system.status')).appearance.pulseActive) 'Basic information did not trigger light.'
    Start-Sleep -Milliseconds 1150
    Assert (-not (Call-Info @('system.status')).appearance.pulseActive) 'Lap-count pulse did not stop after two complete cycles.'
    [void](Call-Info @('information.publish','--title','原创忽略提示','--level','ignore','--seconds','2'))
    Assert (-not (Call-Info @('system.status')).appearance.pulseActive) 'Ignored information triggered light.'
    Assert (@(Call-Info @('information.history','--level','ignore')).Count -gt 0) 'Information history filter failed.'
    [void](Call-Info @('ui.corners','--value','0'))
    Assert ((Call-Info @('system.status')).appearance.cornerPercent -eq 0) 'Corner configuration failed.'
    [void](Call-Info @('ui.hud.fit','--value','on'))
    [void](Call-Info @('ui.autowidth','--value','off'))
    [void](Call-Info @('ui.capsule.content','--value','hud'))
    [void](Call-Info @('ui.mode','--value','capsule'))
    Assert ((Call-Info @('hud.status')).fitWidth) 'Adaptive HUD mode did not apply.'
    $ready = Join-Path $root ('artifacts\process-ready-' + [Guid]::NewGuid().ToString('N'))
    $shell = (Get-Process -Id $PID).Path
    $child = Start-Process $shell -ArgumentList @('-NoProfile','-File',(Join-Path $PSScriptRoot 'Process-LoadFixture.ps1'),'-Ready',$ready) -WindowStyle Hidden -PassThru
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not [IO.File]::Exists($ready) -and $watch.Elapsed.TotalSeconds -lt 5) { Start-Sleep -Milliseconds 100 }
    Assert ([IO.File]::Exists($ready)) 'Process fixture did not become ready.'
    [void](Call-Info @('process.group','--value','off'))
    [void](Call-Info @('process.select','--pid',[string]$child.Id))
    Start-Sleep -Milliseconds 2200
    $process = Call-Info @('process.status')
    Assert ($process.state -eq 'sampling' -and $process.samples.Count -ge 2 -and $process.samples[-1].workingSet -gt 16MB -and @($process.samples | Where-Object cpuPercent -gt 0).Count -gt 0) 'Per-application CPU/memory sampling did not observe the live fixture.'
    Assert ($child.WaitForExit(6000)) 'Process fixture did not exit naturally.'
    Start-Sleep -Milliseconds 1200
    Assert ((Call-Info @('process.status')).state -eq 'exited') 'Exited process was still reported as a live target.'
    Assert ((Call-Info @('system.status')).focus.overlayActivations -eq $focus) 'Information capsule or light unexpectedly activated.'
    [void](Call-Info @('information.store','--value','on'))
    [void](Call-Info @('information.rule','--source','test:persist','--level','important','--seconds','9'))
    $persisted = Call-Info @('information.publish','--source','test:persist','--title','原创重启持久化信息','--body','重启可查阅，但不会重新弹出旧提示。')
    [void](Call-Info @('ui.corners','--value','37'))
    [void](Call-Info @('ui.hud.order','--value','appCpu,memory,cpu,clash,download,upload,appMemory'))
    [void](Call-Info @('ui.hud.item','--item','appCpu','--value','on'))
    [void](Call-Info @('ui.pulse.style','--pattern','bottom-up','--timing','laps','--lapSeconds','0.6','--laps','3','--screen','off'))
    [void](Call-Info @('app.exit')); Assert ($started.WaitForExit(5000)) 'Persistence test could not exit.'
    $started = Start-Process $app -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 1600
    $restored = Call-Info @('information.status'); $layout = (Call-Info @('system.status')).appearance; $hud = Call-Info @('hud.status')
    Assert ($restored.rules.'test:persist'.seconds -eq 9 -and $restored.active.Count -eq 0 -and -not $restored.overlayVisible) 'Information rules or no-replay restart behavior failed.'
    Assert (@(Call-Info @('information.history') | Where-Object id -eq $persisted.id).Count -eq 1) 'Persisted information history was lost.'
    Assert ($layout.cornerPercent -eq 37 -and $layout.pulsePattern -eq 'bottom-up' -and $layout.pulseLapTiming -and $layout.pulseTotalMs -eq 1800 -and $hud.order[0] -eq 'appCpu') 'Corner, lap timing or HUD priority settings did not survive restart.'
    Write-Output ('PASS information tiers, shared-capsule priority/expiry/history, lap timing, corners, adaptive HUD and actual app CPU/memory/exit; preview: ' + $imagePath)
} finally {
    if ($child -and -not $child.HasExited) { Stop-Process -Id $child.Id }
    if (-not $started.HasExited) { [void](Call-Info @('app.exit')); [void]$started.WaitForExit(5000) }
    foreach ($name in $backup.Keys) {
        $file = Join-Path $data $name
        if ($null -ne $backup[$name]) { [IO.File]::WriteAllBytes($file,$backup[$name]) } elseif ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    }
}
