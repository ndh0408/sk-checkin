# Stream live .NET runtime counters (GC, threadpool, exceptions, sockets) for sk-checkin.
# Requires: dotnet-counters (dotnet tool install -g dotnet-counters)
#
# Usage: .\watch-dotnet.ps1

$ErrorActionPreference = 'Stop'

$proc = Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" |
    Where-Object { $_.CommandLine -match 'SKCheckin' } |
    Select-Object -First 1

if (-not $proc) {
    Write-Error 'sk-checkin dotnet process not found. Is the service running?'
    exit 1
}

Write-Host "Attaching dotnet-counters to PID $($proc.ProcessId) ..."
& dotnet-counters monitor -p $proc.ProcessId --counters System.Runtime,Microsoft.AspNetCore.Hosting,Microsoft-AspNetCore-Server-Kestrel
