param([string]$OutputDirectory = (Join-Path $PSScriptRoot '../artifacts/8111-capture'))
# Read-only loopback HTTP responses, not game-process or network interception.
$captureDirectory = Join-Path $OutputDirectory (Get-Date -Format 'yyyyMMdd-HHmmss-fff')
New-Item -ItemType Directory -Path $captureDirectory -Force | Out-Null
$records = foreach ($endpoint in @('state','indicators','map_info.json','map_obj.json','mission.json')) {
    try {
        $response = Invoke-WebRequest -Uri ('http://127.0.0.1:8111/' + $endpoint) -NoProxy -MaximumRedirection 0 -TimeoutSec 3
        $body = $response.Content
        if ($body -is [byte[]]) { $body = [Text.Encoding]::UTF8.GetString($body) }
        if ([Text.Encoding]::UTF8.GetByteCount([string]$body) -gt 262144) { throw 'Response exceeds 256 KiB' }
        $fileName = ($endpoint -replace '\.json$','') + '.json'
        [IO.File]::WriteAllText((Join-Path $captureDirectory $fileName), [string]$body)
        [pscustomobject]@{ endpoint=$endpoint; capturedAt=[DateTimeOffset]::Now.ToString('O'); status=[int]$response.StatusCode; file=$fileName; error=$null }
    } catch {
        [pscustomobject]@{ endpoint=$endpoint; capturedAt=[DateTimeOffset]::Now.ToString('O'); status=$null; file=$null; error=$_.Exception.Message }
    }
}
[IO.File]::WriteAllText((Join-Path $captureDirectory 'capture.json'), (ConvertTo-Json -InputObject @($records) -Depth 4))
Write-Output $captureDirectory
