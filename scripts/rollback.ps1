<#
.SYNOPSIS
    Rollback sk-checkin to a previous release.

.DESCRIPTION
    Lists available releases in C:\Projects\sk_checkin\releases\ and retargets the
    "publish" junction to the one specified. If no -Version given, rolls back to
    the release IMMEDIATELY BEFORE the current one.

.EXAMPLE
    .\rollback.ps1                           # previous release
    .\rollback.ps1 -Version 20260412-abc1234 # specific release
    .\rollback.ps1 -List                     # just list releases
#>

[CmdletBinding()]
param(
    [string]$Version,
    [switch]$List,
    [string]$RepoRoot = 'C:\Projects\sk_checkin',
    [string]$ServiceName = 'sk-checkin',
    [int]$HealthCheckPort = 5001
)

$ErrorActionPreference = 'Stop'

$releasesDir = Join-Path $RepoRoot 'releases'
$publishLink = Join-Path $RepoRoot 'publish'

$all = Get-ChildItem $releasesDir -Directory | Sort-Object LastWriteTime -Descending

if ($all.Count -eq 0) {
    Write-Error "No releases found in $releasesDir"
    exit 1
}

# Identify current release via the junction target.
$currentRelease = $null
if (Test-Path $publishLink) {
    $item = Get-Item $publishLink -Force
    if ($item.LinkType -eq 'Junction') {
        $currentRelease = Split-Path $item.Target[0] -Leaf
    }
}

if ($List) {
    Write-Host "Available releases (newest first):"
    foreach ($r in $all) {
        $marker = if ($r.Name -eq $currentRelease) { ' ← current' } else { '' }
        Write-Host ("  {0}  {1:yyyy-MM-dd HH:mm}{2}" -f $r.Name, $r.LastWriteTime, $marker)
    }
    exit 0
}

# Resolve target version
if (-not $Version) {
    # Default: previous release (skip current, take next).
    $Version = ($all | Where-Object { $_.Name -ne $currentRelease } | Select-Object -First 1).Name
    if (-not $Version) {
        Write-Error "No previous release available (only the current release exists)."
        exit 1
    }
}

$target = Join-Path $releasesDir $Version
if (-not (Test-Path $target)) {
    Write-Error "Release '$Version' not found in $releasesDir"
    Write-Host "Run with -List to see available releases."
    exit 1
}

Write-Host "Rolling back: $currentRelease → $Version" -ForegroundColor Yellow
$confirm = Read-Host "Continue? (y/N)"
if ($confirm -ne 'y') { Write-Host "Aborted."; exit 0 }

Stop-Service $ServiceName -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

(Get-Item $publishLink -Force).Delete()
New-Item -ItemType Junction -Path $publishLink -Target $target | Out-Null

Start-Service $ServiceName
Start-Sleep -Seconds 3

for ($i = 0; $i -lt 15; $i++) {
    try {
        $res = Invoke-WebRequest -Uri "http://127.0.0.1:$HealthCheckPort/health/live" `
            -Headers @{ 'Host' = 'checkin.gianguyen.cloud'; 'X-Forwarded-Proto' = 'https' } `
            -UseBasicParsing -TimeoutSec 2 -ErrorAction Stop
        if ($res.StatusCode -eq 200) {
            Write-Host "Rollback OK. Service is healthy on $Version." -ForegroundColor Green
            exit 0
        }
    } catch { Start-Sleep -Seconds 1 }
}

Write-Error "Service did not become healthy after rollback. MANUAL INTERVENTION REQUIRED."
exit 1
