param([string]$OutputRoot = '', [int]$Repeats = 1)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if(-not $OutputRoot){$OutputRoot=Join-Path $repoRoot ('artifacts\render-lab\sampled-'+(Get-Date -Format yyyyMMdd-HHmmss))}
New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
@('src\HoverHub.App\HudMorphCoordinator.cs','src\HoverHub.App\HudSizeResolver.cs','experiments\HoverHub.RenderLab\Program.cs') | ForEach-Object {
    $sourcePath=Join-Path $repoRoot $_
    [pscustomobject]@{File=$_;SHA256=(Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash}
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputRoot 'source-manifest.json') -Encoding utf8
. (Join-Path $repoRoot 'Use-HoverDotNet.ps1')
dotnet build (Join-Path $PSScriptRoot 'HoverHub.RenderLab.csproj') -c Release --nologo -v quiet
if($LASTEXITCODE -ne 0){throw 'RenderLab build failed'}
$labExe=Join-Path $PSScriptRoot 'bin\Release\net10.0-windows10.0.19041.0\HoverHub.RenderLab.exe'
$profiles=@(
    @{Name='A-dark';Args=@('--mode','A','--theme','dark','--no-shadow')},
    @{Name='B-mica-dark';Args=@('--mode','B','--backdrop','mica','--theme','dark')},
    @{Name='B-acrylic-dark';Args=@('--mode','B','--backdrop','acrylic','--theme','dark')}
)
foreach($repeat in 1..$Repeats){foreach($profile in $profiles){
    $folder=Join-Path $OutputRoot ($profile.Name+'-'+$repeat)
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $start=[Diagnostics.ProcessStartInfo]::new($labExe)
    $start.WorkingDirectory=$repoRoot;$start.UseShellExecute=$false;$start.CreateNoWindow=$true
    foreach($argument in $profile.Args){$start.ArgumentList.Add($argument)}
    $start.ArgumentList.Add('--output');$start.ArgumentList.Add($folder)
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $labProcess=[Diagnostics.Process]::Start($start)
    $stdout=$labProcess.StandardOutput.ReadToEndAsync();$stderr=$labProcess.StandardError.ReadToEndAsync()
    $samples=[Collections.Generic.List[object]]::new();$gpuError=$null
    while(-not $labProcess.HasExited){
        try {
            $engines=Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -Filter ("Name LIKE 'pid_"+$labProcess.Id+"_%'") -ErrorAction Stop
            $samples.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Engines=@($engines | Select-Object Name,UtilizationPercentage)})
        }catch{$gpuError=$_.Exception.Message;break}
        Start-Sleep -Milliseconds 400
    }
    $labProcess.WaitForExit()
    $stdout.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $folder 'stdout.json') -Encoding utf8
    $stderr.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $folder 'stderr.txt') -Encoding utf8
    [pscustomobject]@{Pid=$labProcess.Id;Counter='Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine';Scope='Lab process GPU engines; includes warmup/animation/idle. DWM shared GPU excluded. Samples are not game FPS.';Error=$gpuError;Samples=@($samples)} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $folder 'gpu-samples.json') -Encoding utf8
    if($labProcess.ExitCode -ne 0){throw ('Lab failed: '+$profile.Name)}
    Write-Output $folder
}}
Write-Output ('Results: '+$OutputRoot)
