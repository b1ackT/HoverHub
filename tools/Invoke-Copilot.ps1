param(
    [Parameter(Mandatory,Position=0)][string]$Command,
    [Parameter(ValueFromRemainingArguments=$true)][string[]]$CommandArguments
)
# Resolve the installed/current desktop shortcut, never a stale build folder.
$link=Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs/HoverHub.lnk'
if(!(Test-Path -LiteralPath $link)){throw 'HoverHub shortcut is missing; launch the current package and use its hover.exe.'}
$shell=New-Object -ComObject WScript.Shell
$target=$shell.CreateShortcut($link).TargetPath
$cli=Join-Path (Split-Path $target) 'hover.exe'
if(!(Test-Path -LiteralPath $cli)){throw 'The installed HoverHub package has no hover.exe.'}
& $cli $Command @CommandArguments
exit $LASTEXITCODE
