param([string]$Path, [string]$Ready, [string]$Release)
$file = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
try {
    [IO.File]::WriteAllText($Ready, 'ready')
    while (-not [IO.File]::Exists($Release)) { Start-Sleep -Milliseconds 100 }
} finally { $file.Dispose() }
