$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'Use-HoverDotNet.ps1')
$cli = Join-Path $root 'src\HoverHub.Cli\bin\Release\net10.0\hover.dll'
$folder = Join-Path $root ('artifacts\file-lock-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($folder)
$path = Join-Path $folder 'test.txt'
$ready = Join-Path $folder 'ready'
$release = Join-Path $folder 'release'
[IO.File]::WriteAllText($path, 'HoverHub file diagnosis test')
$shell = (Get-Process -Id $PID).Path
$child = Start-Process $shell -ArgumentList @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Hold-TestFile.ps1'), '-Path', $path, '-Ready', $ready, '-Release', $release) -WindowStyle Hidden -PassThru
function Query([string]$Target) {
    $result = & dotnet $cli files.locks.query --path $Target | ConvertFrom-Json
    if (-not $result.success) { throw ($result | ConvertTo-Json -Depth 6) }
    return $result.data
}
$monitorBefore = (& dotnet $cli files.explorer.status | ConvertFrom-Json).data.enabled
try {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not [IO.File]::Exists($ready) -and $watch.Elapsed.TotalSeconds -lt 5) { Start-Sleep -Milliseconds 100 }
    if (-not [IO.File]::Exists($ready)) { throw 'Test holder failed to open fixture.' }
    $held = Query $path
    if ($held.deleteAccessError -ne 32 -or -not ($held.owners | Where-Object pid -eq $child.Id)) { throw ('Held file owner was not identified: ' + ($held | ConvertTo-Json -Depth 5)) }
    $directory = Query $folder
    if (-not ($directory.owners | Where-Object pid -eq $child.Id)) { throw 'Directory query did not include the fixture owner.' }
    [IO.File]::WriteAllText($release, 'release')
    if (-not $child.WaitForExit(5000)) { throw 'Test holder did not exit.' }
    $freed = Query $path
    if ($freed.deleteAccessError -ne 0 -or ($freed.owners | Where-Object pid -eq $child.Id)) { throw 'Released file remained locked in the report.' }
    $ready2 = Join-Path $folder 'ready2'; $release2 = Join-Path $folder 'release2'
    $child = Start-Process $shell -ArgumentList @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Hold-TestFile.ps1'), '-Path', $path, '-Ready', $ready2, '-Release', $release2) -WindowStyle Hidden -PassThru
    $release = $release2; $watch.Restart()
    while (-not [IO.File]::Exists($ready2) -and $watch.Elapsed.TotalSeconds -lt 5) { Start-Sleep -Milliseconds 100 }
    if (-not [IO.File]::Exists($ready2)) { throw 'Second fixture holder failed to start.' }
    $owner = (Query $path).owners | Where-Object pid -eq $child.Id | Select-Object -First 1
    $stale = & dotnet $cli files.locks.release --path $path --pid $child.Id --started ([string]($owner.startTime + 1)) --mode force | ConvertFrom-Json
    if (-not $stale.success -or $stale.data.state -ne 'not_owner' -or $child.HasExited) { throw 'Stale process identity was not rejected.' }
    $normal = & dotnet $cli files.locks.release --path $path --pid $child.Id --started ([string]$owner.startTime) --mode close | ConvertFrom-Json
    if (-not $normal.success -or $normal.data.exited -or $child.HasExited) { throw 'Windowless process was falsely reported closed.' }
    $ended = & dotnet $cli files.locks.release --path $path --pid $child.Id --started ([string]$owner.startTime) --mode force | ConvertFrom-Json
    if (-not $ended.success -or -not $ended.data.exited -or -not $child.WaitForExit(5000) -or $ended.data.refreshed.deleteAccessError -ne 0) { throw ('Force release failed: ' + ($ended | ConvertTo-Json -Depth 5)) }
    if ([IO.File]::ReadAllText($path) -ne 'HoverHub file diagnosis test') { throw 'The diagnostic action modified the fixture.' }
    foreach ($mode in @('off','on')) {
        $toggle = & dotnet $cli files.explorer.enable --value $mode | ConvertFrom-Json
        $status = & dotnet $cli files.explorer.status | ConvertFrom-Json
        if (-not $toggle.success -or $status.data.enabled -ne ($mode -eq 'on')) { throw 'Explorer hook configuration did not match its status.' }
    }
    $invalid = & dotnet $cli files.locks.query --path (Join-Path $folder 'missing.txt') | ConvertFrom-Json
    if ($invalid.success) { throw 'Missing file was accepted.' }
    Write-Output 'PASS actual file owner/sharing probe, directory query, normal-close result, stale identity rejection, scoped force termination, released-file refresh and Explorer hook install/uninstall'
} finally {
    & dotnet $cli files.explorer.enable --value $(if ($monitorBefore) { 'on' } else { 'off' }) | Out-Null
    [IO.File]::WriteAllText($release, 'release')
    if (-not $child.WaitForExit(3000)) { Stop-Process -Id $child.Id }
}
