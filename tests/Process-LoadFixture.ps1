param([string]$Ready)
$memory = New-Object byte[] (16MB)
for ($index = 0; $index -lt $memory.Length; $index += 4096) { $memory[$index] = 1 }
[IO.File]::WriteAllText($Ready, 'ready')
$watch = [Diagnostics.Stopwatch]::StartNew()
while ($watch.Elapsed.TotalSeconds -lt 6) { [Threading.Thread]::SpinWait(100000) }
[GC]::KeepAlive($memory)
