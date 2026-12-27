# Windows PowerShell 5.1 or PowerShell 7. Run this independently of the tray app.
[CmdletBinding()]
param(
    [ValidateRange(1, 10080)][int]$Minutes = 60,
    [ValidateRange(1, 3600)][int]$IntervalSeconds = 15,
    [string]$ProcessName = 'Sd2MetricsTray',
    [switch]$Poll,
    [uri]$Url = 'http://127.0.0.1:5487/metrics',
    [string]$OutputPath = (Join-Path ([IO.Path]::GetTempPath()) ('sd2-memory-{0}.csv' -f (Get-Date -Format 'yyyyMMdd-HHmmss')))
)

$ErrorActionPreference = 'Stop'
$targets = @(Get-Process -Name $ProcessName -ErrorAction SilentlyContinue)
if ($targets.Count -ne 1) { throw "Expected one running $ProcessName process. Found $($targets.Count)." }
if (Test-Path -LiteralPath $OutputPath) { throw "Output file already exists: $OutputPath" }
$process = $targets[0]
$timer = [Diagnostics.Stopwatch]::StartNew()
$lastTime = 0.0
$lastCpu = 0.0
$first = $true
$fields = 'cpu_usage','cpu_freq_mhz','cpu_temp','gpu_usage','gpu_freq_mhz','gpu_temp','mem_used_gb','vram_used_gb','net_up_Bps','net_down_Bps'
Write-Host "Watching $ProcessName (PID $($process.Id)). CSV: $OutputPath"
try {
    while ($true) {
        $process.Refresh()
        if ($process.HasExited) { Write-Warning 'Process exited or restarted. Stopping this recording.'; break }
        $now = $timer.Elapsed.TotalSeconds
        $cpu = $process.TotalProcessorTime.TotalSeconds
        $percent = $null
        if (-not $first -and $now -gt $lastTime) {
            $percent = [Math]::Round(100.0 * ($cpu - $lastCpu) / (($now - $lastTime) * [Environment]::ProcessorCount), 3)
        }
        $lastTime = $now
        $lastCpu = $cpu
        $first = $false

        $http = 'not-polled'
        if ($Poll) {
            try {
                $data = Invoke-RestMethod -Uri $Url -Method Get -UseBasicParsing -TimeoutSec 5
                foreach ($field in $fields) {
                    if ($data.$field -isnot [ValueType] -or $data.$field -is [bool]) { throw "Invalid field: $field" }
                }
                $http = 'OK'
            } catch {
                $http = 'failed'
                Write-Warning $_.Exception.Message
            }
        }

        $row = [pscustomobject][ordered]@{
            Time = (Get-Date).ToString('o')
            ElapsedSec = [Math]::Round($now, 1)
            PID = $process.Id
            PrivateMiB = [Math]::Round($process.PrivateMemorySize64 / 1MB, 2)
            WorkingSetMiB = [Math]::Round($process.WorkingSet64 / 1MB, 2)
            Handles = $process.HandleCount
            Threads = $process.Threads.Count
            CpuPercent = $percent
            Metrics = $http
        }
        $row | Export-Csv -LiteralPath $OutputPath -NoTypeInformation -Encoding UTF8 -Append
        Write-Host ("{0,7}s  Private {1,8} MiB  Working set {2,8} MiB  Handles {3,5}  CPU {4}%  HTTP {5}" -f $row.ElapsedSec,$row.PrivateMiB,$row.WorkingSetMiB,$row.Handles,$row.CpuPercent,$http)
        $remaining = $Minutes * 60 - $timer.Elapsed.TotalSeconds
        if ($remaining -le 0) { break }
        Start-Sleep -Milliseconds ([int][Math]::Ceiling(1000 * [Math]::Min([double]$IntervalSeconds, $remaining)))
    }
} finally {
    $process.Dispose()
    Write-Host "CSV: $OutputPath"
}
