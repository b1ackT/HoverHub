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
function Call-Hub([string[]]$Arguments) {
    $result = & dotnet $cli @Arguments | ConvertFrom-Json
    if (-not $result.success) { throw ($result | ConvertTo-Json -Depth 8) }
    return $result.data
}
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
$started = Start-Process $app -WindowStyle Hidden -PassThru
try {
    Start-Sleep -Milliseconds 1600
    [void](Call-Hub @('notifications.enable','--value','off'))
    [void](Call-Hub @('information.rule','--source','music','--level','ignore','--seconds','3'))
    [void](Call-Hub @('information.rule','--source','operation','--level','ignore','--seconds','3'))
    [void](Call-Hub @('information.clear'))
    [void](Call-Hub @('information.store','--value','on'))
    [void](Call-Hub @('ambient.configure','--enabled','on','--quiet','off','--pointer','off','--glow','on','--defer','on','--delay','0','--dwell','350','--edge','left'))
    [void](Call-Hub @('ambient.context','--value','focus'))
    $focusBefore = (Call-Hub @('system.status')).focus.overlayActivations
    [void](Call-Hub @('information.publish','--source','fixture-a','--title','专注通知 A','--level','important','--seconds','1'))
    [void](Call-Hub @('information.publish','--source','fixture-a','--title','专注通知 B','--level','basic'))
    [void](Call-Hub @('information.publish','--source','fixture-b','--title','专注通知 C','--level','important','--seconds','1'))
    Start-Sleep -Milliseconds 250
    $state = Call-Hub @('ambient.status')
    Assert ($state.pending -eq 3 -and $state.groups.Count -eq 2 -and $state.deferred -and $state.stage -eq 'AmbientGlow') 'Focused aggregation or conservative delay failed.'
    Assert (-not (Call-Hub @('information.status')).overlayVisible) 'Legacy important overlays bypassed ambient mode.'
    [void](Call-Hub @('ambient.open'))
    Assert ((Call-Hub @('ambient.status')).stage -eq 'Detail') 'Explicit access unavailable with free pointer disabled.'
    [void](Call-Hub @('ambient.retreat'))
    [void](Call-Hub @('ambient.context','--value','available'))
    Assert ((Call-Hub @('ambient.status')).stage -eq 'EdgePulse') 'Trusted window did not deliver the queued notification signal.'
    Start-Sleep -Milliseconds 1200
    Assert ((Call-Hub @('ambient.status')).pending -eq 3) 'Presentation expiry incorrectly marked unread as read.'
    [void](Call-Hub @('overlay.hide'))
    Start-Sleep -Milliseconds 200
    Assert ((Call-Hub @('ambient.status')).stage -eq 'Hidden') 'Tray hiding left ambient UI visible.'
    [void](Call-Hub @('overlay.show'))
    [void](Call-Hub @('ambient.read','--source','fixture-a'))
    Assert ((Call-Hub @('ambient.status')).pending -eq 1) 'Source acknowledgement cleared the wrong messages.'
    Assert ((Call-Hub @('ambient.status')).stage -eq 'AmbientGlow') 'Acknowledging a source incorrectly retriggered a new-message pulse.'
    $invalid = & dotnet $cli ambient.configure --dwell 50 --edge right | ConvertFrom-Json
    Assert (-not $invalid.success -and (Call-Hub @('ambient.status')).edge -eq 'left') 'Invalid settings partially mutated preferences.'
    [void](Call-Hub @('ambient.configure','--quiet','on'))
    [void](Call-Hub @('ambient.configure','--enabled','off'))
    [void](Call-Hub @('information.publish','--source','fixture-quiet','--title','静默基础信息','--level','basic'))
    Assert (-not (Call-Hub @('system.status')).appearance.pulseActive -and -not (Call-Hub @('information.status')).overlayVisible) 'Global quiet mode leaked legacy alerts.'
    [void](Call-Hub @('ambient.configure','--enabled','on','--quiet','off'))
    Start-Sleep -Milliseconds 500
    [void](Call-Hub @('app.exit')); $started.WaitForExit(5000) | Out-Null
    $started = Start-Process $app -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 1600
    $restored = Call-Hub @('ambient.status')
    Assert ($restored.pending -eq 2 -and $restored.enabled -and $restored.edge -eq 'left' -and $restored.options.dwellMs -eq 350) 'Unread or ambient preferences did not survive restart.'
    [void](Call-Hub @('ambient.read'))
    [void](Call-Hub @('ambient.configure','--enabled','off'))
    [void](Call-Hub @('radar.configure','--ghost','8','--near','0.35','--exit','0.45','--killSound','','--streakSound',''))
    [void](Call-Hub @('radar.demo'))
    Start-Sleep -Milliseconds 5100
    $radar = Call-Hub @('radar.status')
    Assert ($radar.mode -eq 'simulation_only' -and @($radar.contacts | Where-Object lost).Count -ge 1) 'Simulation did not create a Ghost.'
    Start-Sleep -Milliseconds 4500
    $radar = Call-Hub @('radar.status')
    Assert (@($radar.contacts | Where-Object sourceId -eq 'demo-alpha').Count -eq 1 -and -not ($radar.contacts | Where-Object sourceId -eq 'demo-alpha').lost) 'Ghost reappearance did not merge.'
    Assert ($radar.kills.Count -eq 1 -and $radar.streak -eq 1) 'Repeated kill events were counted twice.'
    Start-Sleep -Milliseconds 4800
    Assert (-not (Call-Hub @('radar.status')).connected) 'Disconnected source was not marked frozen.'
    Start-Sleep -Milliseconds 2200
    Assert ((Call-Hub @('radar.status')).connected) 'Simulation did not recover safely.'
    Start-Sleep -Milliseconds 8000
    $radar = Call-Hub @('radar.status')
    Assert (-not $radar.playing -and -not $radar.visible) 'Finite simulation did not stop.'
    Assert ((Call-Hub @('system.status')).focus.overlayActivations -eq 0) 'Preview activated the overlay.'
    Write-Output 'PASS ambient CLI integration, independent unread, source aggregation, safe delivery, global quiet, atomic validation, persistence and finite radar replay with Ghost/merge/dedup/disconnect/recovery.'
}
finally {
    try { [void](Call-Hub @('app.exit')); $started.WaitForExit(5000) | Out-Null } catch { }
    if (-not $started.HasExited) { $started.Kill(); $started.WaitForExit() }
    foreach ($name in $backup.Keys) {
        $file = Join-Path $data $name
        if ($null -ne $backup[$name]) { [IO.File]::WriteAllBytes($file,$backup[$name]) }
        elseif ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    }
}
