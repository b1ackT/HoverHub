param([switch]$BuildOnly)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Use-HoverDotNet.ps1')
$projectRoot = $PSScriptRoot
dotnet build (Join-Path $projectRoot 'HoverHub.sln') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'HoverHub build failed.' }
if (-not $BuildOnly) {
    $appPath = Join-Path $projectRoot 'src\HoverHub.App\bin\Release\net10.0-windows10.0.19041.0\HoverHub.App.exe'
    Start-Process -FilePath $appPath -WorkingDirectory $projectRoot -WindowStyle Hidden
}
