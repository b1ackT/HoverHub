param([Parameter(ValueFromRemainingArguments = $true)][string[]]$CommandArguments)
. (Join-Path $PSScriptRoot 'Use-HoverDotNet.ps1')
$cliPath = Join-Path $PSScriptRoot 'src\HoverHub.Cli\bin\Release\net10.0\hover.dll'
if (-not (Test-Path -LiteralPath $cliPath)) { throw '请先运行 .\Start-HoverHub.ps1 -BuildOnly' }
dotnet $cliPath @CommandArguments
exit $LASTEXITCODE
