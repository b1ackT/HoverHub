param([int]$Port = 18769)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'Use-HoverDotNet.ps1')
$cli = Join-Path $root 'src\HoverHub.Cli\bin\Release\net10.0\hover.dll'
function Call-Web([string[]]$Arguments, [bool]$Success = $true) {
    $r = & dotnet $cli @Arguments | ConvertFrom-Json
    if ($r.success -ne $Success) { throw ($r | ConvertTo-Json -Depth 5) }
    return $r
}
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
$server = Start-Process python -ArgumentList @((Join-Path $PSScriptRoot 'web_fixture.py'), $Port) -WindowStyle Hidden -PassThru
$visuals = (Call-Web @('system.status')).data.appearance
try {
    Start-Sleep -Milliseconds 600
    [void](Call-Web @('web.open', '--url', "http://127.0.0.1:$Port/"))
    Start-Sleep -Seconds 2
    $initial = (Call-Web @('web.media.status')).data
    Assert ($initial.duration -eq 30 -and $initial.paused) 'HTML5 media metadata was not loaded.'
    [void](Call-Web @('web.media.toggle'))
    Start-Sleep -Seconds 2
    $playing = (Call-Web @('web.media.status')).data
    Assert (-not $playing.paused -and $playing.position -gt 1) 'HTML5 playback did not advance.'
    [void](Call-Web @('web.media.toggle'))
    $paused = (Call-Web @('web.media.status')).data
    [void](Call-Web @('web.media.seek', '--seconds', '10'))
    $seek = (Call-Web @('web.media.status')).data
    Assert ($seek.paused -and $seek.position -gt ($paused.position + 9)) 'HTML5 pause or seek failed.'
    [void](Call-Web @('ui.opacity', '--value', '73'))
    [void](Call-Web @('web.content', '--value', 'on'))
    $web = (Call-Web @('web.status')).data
    Assert ($web.opacityPercent -eq 73 -and $web.contentOnly -and $web.renderer -eq 'composition') 'Global opacity or content-only mode did not reach the composited web window.'
    [void](Call-Web @('web.content', '--value', 'off'))
    Assert (-not (Call-Web @('web.status')).data.contentOnly) 'The web toolbar could not be restored.'
    [void](Call-Web @('web.images') $false)
    [void](Call-Web @('web.open', '--url', 'file:///C:/Windows/win.ini') $false)
    [void](Call-Web @('overlay.hide'))
    Assert (-not (Call-Web @('web.status')).data.visible) 'Overlay hide did not hide the web window.'
    [void](Call-Web @('overlay.show'))
    [void](Call-Web @('web.close'))
    Assert (-not (Call-Web @('web.status')).data.open) 'Web window did not close.'
    Write-Output 'PASS local WebView2 metadata, playback, pause, seek, unsupported-page errors, URL rejection, hide and disposal'
} finally {
    [void](Call-Web @('ui.opacity', '--value', [string]$visuals.opacityPercent))
    [void](Call-Web @('web.content', '--value', $(if ($visuals.webContentOnly) { 'on' } else { 'off' })))
    if (-not $server.HasExited) { Stop-Process -Id $server.Id }
}
