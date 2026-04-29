# Real-time system metrics for the sk-checkin process.
# Usage:   .\watch-system.ps1
# Logs to: perf-tests/results/system-<timestamp>.log
#
# Captures: CPU %, Working Set RAM, # threads, # handles, GC heap.
# Pair with a k6 run in a separate terminal to correlate load vs. resource usage.

param(
    [int]$IntervalSeconds = 5,
    [string]$ProcessName = 'dotnet'
)

$ErrorActionPreference = 'Stop'

$timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$logDir = Join-Path $PSScriptRoot '..\results'
if (-not (Test-Path $logDir)) { New-Item -ItemType Directory -Path $logDir | Out-Null }
$logFile = Join-Path $logDir "system-$timestamp.log"

Write-Host "Watching $ProcessName every ${IntervalSeconds}s. Logging to: $logFile"
Write-Host 'Press Ctrl+C to stop.'

'timestamp,pid,cpu_pct,ws_mb,pm_mb,threads,handles' | Out-File -FilePath $logFile -Encoding utf8

while ($true) {
    try {
        # Find the sk-checkin process specifically (NSSM hosts it via dotnet.exe)
        $procs = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -and $_.CommandLine -match 'SKCheckin|sk_checkin' }
        if (-not $procs) {
            $procs = Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" |
                Where-Object { $_.CommandLine -match 'SKCheckin' } |
                ForEach-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }
        }

        foreach ($p in $procs) {
            $cpu = try { (Get-Counter "\Process($($p.ProcessName)*)\% Processor Time" -ErrorAction SilentlyContinue).CounterSamples |
                Where-Object { $_.InstanceName -match $p.ProcessName } | Select-Object -First 1 -ExpandProperty CookedValue } catch { 0 }
            $ws = [math]::Round($p.WorkingSet64 / 1MB, 1)
            $pm = [math]::Round($p.PagedMemorySize64 / 1MB, 1)
            $now = Get-Date -Format 'HH:mm:ss'
            $line = "$now,$($p.Id),$([math]::Round($cpu,1)),$ws,$pm,$($p.Threads.Count),$($p.HandleCount)"
            Write-Host $line
            $line | Out-File -FilePath $logFile -Append -Encoding utf8
        }
    } catch {
        Write-Warning "Sample failed: $_"
    }
    Start-Sleep -Seconds $IntervalSeconds
}
