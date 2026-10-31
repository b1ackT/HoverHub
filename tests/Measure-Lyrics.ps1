param([ValidateRange(1,60)][int]$Seconds = 8)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
. (Join-Path $projectRoot 'Use-HoverDotNet.ps1')
if (Get-Process HoverHub.App -ErrorAction SilentlyContinue) { throw '请先退出 HoverHub，避免影响现有会话。' }
$appPath = Join-Path $projectRoot 'src\HoverHub.App\bin\Release\net10.0-windows10.0.19041.0\HoverHub.App.exe'
$cliPath = Join-Path $projectRoot 'src\HoverHub.Cli\bin\Release\net10.0\hover.dll'
$layoutFile = Join-Path $env:LOCALAPPDATA 'HoverHub\layout.json'
$backup = if (Test-Path -LiteralPath $layoutFile) { [IO.File]::ReadAllBytes($layoutFile) } else { $null }
function Call-Lyrics([string[]]$Arguments) {
    $result = (& dotnet $cliPath @Arguments | ConvertFrom-Json)
    if (-not $result.success) { throw $result.message }
    return $result.data
}
function Sample-Lyrics([string]$Label) {
    $started.Refresh()
    $cpu = $started.TotalProcessorTime.TotalMilliseconds
    $watch = [Diagnostics.Stopwatch]::StartNew()
    Start-Sleep -Seconds $Seconds
    $started.Refresh()
    $cpuMs = $started.TotalProcessorTime.TotalMilliseconds - $cpu
    return [ordered]@{ label=$Label; cpuPercent=$cpuMs / $watch.Elapsed.TotalMilliseconds / [Environment]::ProcessorCount * 100;
        workingSetMiB=$started.WorkingSet64 / 1MB; privateMiB=$started.PrivateMemorySize64 / 1MB;
        lyrics=(Call-Lyrics @('lyrics.status')) }
}
$started = Start-Process -FilePath $appPath -WindowStyle Hidden -PassThru
try {
    Start-Sleep -Seconds 8
    [void](Call-Lyrics @('ui.lyrics','--value','off'))
    [void](Call-Lyrics @('ui.module','--value','media'))
    [void](Call-Lyrics @('ui.motion','--value','off'))
    Start-Sleep -Seconds 2
    $baseline = Sample-Lyrics 'off-before-load'
    $started.Refresh(); $beforeLoadCpu = $started.TotalProcessorTime.TotalMilliseconds
    $loadWatch = [Diagnostics.Stopwatch]::StartNew()
    [void](Call-Lyrics @('ui.lyrics','--value','on'))
    do { Start-Sleep -Milliseconds 150; $state = Call-Lyrics @('lyrics.status') }
    while ($state.state -in @('resolving','loading') -and $loadWatch.Elapsed.TotalSeconds -lt 12)
    $started.Refresh()
    $load = [ordered]@{ elapsedMs=$loadWatch.Elapsed.TotalMilliseconds; cpuMs=$started.TotalProcessorTime.TotalMilliseconds-$beforeLoadCpu; state=$state }
    Start-Sleep -Seconds 8
    $enabled = Sample-Lyrics 'on-current-real-session'
    [void](Call-Lyrics @('ui.lyrics','--value','off'))
    $disabled = Sample-Lyrics 'off-after-load'
    [ordered]@{ processorCount=[Environment]::ProcessorCount; sampleSeconds=$Seconds; baseline=$baseline; initialLoad=$load; enabled=$enabled; disabled=$disabled } | ConvertTo-Json -Depth 8
}
finally {
    if (-not $started.HasExited) {
        [void](Call-Lyrics @('app.exit'))
        if (-not $started.WaitForExit(5000)) { throw '退出测试实例失败。' }
    }
    if ($null -ne $backup) { [IO.File]::WriteAllBytes($layoutFile,$backup) }
    elseif (Test-Path -LiteralPath $layoutFile) { Remove-Item -LiteralPath $layoutFile }
}
