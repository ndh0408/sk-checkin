<#
.SYNOPSIS
    Zero-downtime-ish deploy for sk-checkin with versioned publish + junction rollback.

.DESCRIPTION
    Structure:
        C:\Projects\sk_checkin\releases\
            v1.0.0\  (published output)
            v1.0.1\
            v1.0.2\
        C:\Projects\sk_checkin\publish  → junction link to latest release

    Steps:
      1. Build + publish to releases\v{gitShortHash}
      2. Stop sk-checkin service
      3. Retarget the "publish" junction to the new release
      4. Start sk-checkin service
      5. Probe /health/live → roll back if fails
      6. Prune old releases, keep last 5

.PARAMETER Version
    Override the release tag. Defaults to short git hash + timestamp.

.EXAMPLE
    .\deploy.ps1
    .\deploy.ps1 -Version 1.2.3
#>

[CmdletBinding()]
param(
    [string]$Version,
    [string]$RepoRoot = 'C:\Projects\sk_checkin',
    [string]$ServiceName = 'sk-checkin',
    [int]$KeepReleases = 5,
    [int]$HealthCheckPort = 5001
)

$ErrorActionPreference = 'Stop'

if (-not $Version) {
    $gitHash = (git -C $RepoRoot rev-parse --short HEAD).Trim()
    $ts = Get-Date -Format 'yyyyMMdd-HHmmss'
    $Version = "$ts-$gitHash"
}

$releasesDir = Join-Path $RepoRoot 'releases'
$newRelease = Join-Path $releasesDir $Version
$publishLink = Join-Path $RepoRoot 'publish'

Write-Host "=== Deploy sk-checkin: $Version ===" -ForegroundColor Cyan
Write-Host "Release dir: $newRelease"

# 1. Build + publish
if (-not (Test-Path $releasesDir)) { New-Item -ItemType Directory -Path $releasesDir | Out-Null }

Write-Host "`n[1/6] Building..." -ForegroundColor Yellow
$publishProj = Join-Path $RepoRoot 'src\SKCheckin.Web\SKCheckin.Web.csproj'
& dotnet publish $publishProj -c Release -o $newRelease --nologo | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Error "dotnet publish failed"; exit 1 }

# Ensure logs directory exists in the new release (Serilog creates files here on first write;
# NSSM won't start the service if the directory is missing from a fresh publish output).
$logsDir = Join-Path $newRelease 'logs'
if (-not (Test-Path $logsDir)) { New-Item -ItemType Directory -Path $logsDir -Force | Out-Null }

# 2. Record previous release for rollback
$previousRelease = $null
if (Test-Path $publishLink) {
    $item = Get-Item $publishLink -Force
    if ($item.LinkType -eq 'Junction') {
        $previousRelease = $item.Target[0]
        Write-Host "Previous release: $previousRelease"
    }
}

# 3. Stop service
Write-Host "`n[2/6] Stopping $ServiceName..." -ForegroundColor Yellow
try {
    Stop-Service $ServiceName -ErrorAction Stop
    Start-Sleep -Seconds 2
} catch {
    Write-Warning "Service was not running: $_"
}

# 4. Retarget the junction
Write-Host "`n[3/6] Retargeting publish junction..." -ForegroundColor Yellow
if (Test-Path $publishLink) {
    # Remove the junction — NOT the target.
    (Get-Item $publishLink -Force).Delete()
}
New-Item -ItemType Junction -Path $publishLink -Target $newRelease | Out-Null

# 5. Start service
Write-Host "`n[4/6] Starting $ServiceName..." -ForegroundColor Yellow
Start-Service $ServiceName

# 6. Health check
Write-Host "`n[5/6] Health check..." -ForegroundColor Yellow
$healthy = $false
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Seconds 1
    try {
        $res = Invoke-WebRequest -Uri "http://127.0.0.1:$HealthCheckPort/health/live" `
            -Headers @{ 'Host' = 'checkin.gianguyen.cloud'; 'X-Forwarded-Proto' = 'https' } `
            -UseBasicParsing -TimeoutSec 2 -ErrorAction Stop
        if ($res.StatusCode -eq 200) { $healthy = $true; break }
    } catch { }
}

if (-not $healthy) {
    Write-Host "`n!!! HEALTH CHECK FAILED — ROLLING BACK !!!" -ForegroundColor Red
    if ($previousRelease -and (Test-Path $previousRelease)) {
        Stop-Service $ServiceName -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 2
        (Get-Item $publishLink -Force).Delete()
        New-Item -ItemType Junction -Path $publishLink -Target $previousRelease | Out-Null
        Start-Service $ServiceName
        Write-Host "Rolled back to: $previousRelease" -ForegroundColor Yellow
    } else {
        Write-Error "No previous release to roll back to!"
    }
    exit 1
}
Write-Host "  ✓ Healthy" -ForegroundColor Green

# 7. Prune old releases
Write-Host "`n[6/6] Pruning old releases..." -ForegroundColor Yellow
$all = Get-ChildItem $releasesDir -Directory | Sort-Object LastWriteTime -Descending
$toDelete = $all | Select-Object -Skip $KeepReleases
foreach ($old in $toDelete) {
    Write-Host "  - Removing $($old.Name)"
    Remove-Item $old.FullName -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "`n=== Deploy complete: $Version ===" -ForegroundColor Green
Write-Host "Current release: $newRelease"
