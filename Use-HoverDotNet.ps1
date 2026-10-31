# Prefer the optional portable SDK beside the project, otherwise use the system SDK.
$portableDotNet = Join-Path (Split-Path $PSScriptRoot -Parent) '.dotnet\dotnet.exe'
if (Test-Path -LiteralPath $portableDotNet) {
    $env:DOTNET_ROOT = Split-Path $portableDotNet -Parent
    $env:PATH = $env:DOTNET_ROOT + [IO.Path]::PathSeparator + $env:PATH
}
