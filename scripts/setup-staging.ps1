<#
.SYNOPSIS
    Provision a staging environment on the same Windows host.

.DESCRIPTION
    Creates a parallel staging instance alongside production:
      - Separate PostgreSQL database: sk_checkin_staging
      - Same Redis instance (different key prefix: sk-checkin-staging:)
      - Separate NSSM service: sk-checkin-staging on port 5002
      - Separate publish folder: C:\Projects\sk_checkin\publish-staging
      - Separate env vars (JWT secret different, DB pointing to staging db)

    Cloudflare tunnel route must be added manually — see OPERATIONS.md.

.PARAMETER StagingDbPassword
    Same postgres password (or a new one for tighter isolation).

.PARAMETER StagingJwtSecret
    New JWT secret for staging. Generate with:
        [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(64))

.EXAMPLE
    .\setup-staging.ps1 `
        -StagingDbPassword 'stagingpass' `
        -StagingJwtSecret 'base64-random-64-bytes'
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$StagingDbPassword,
    [Parameter(Mandatory = $true)][string]$StagingJwtSecret,
    [string]$RepoRoot = 'C:\Projects\sk_checkin',
    [string]$NssmPath = 'C:\Users\Kim Chun Heo\AppData\Local\Microsoft\WinGet\Links\nssm.exe',
    [string]$PsqlPath = 'C:\Program Files\PostgreSQL\16\bin\psql.exe',
    [int]$StagingPort = 5002,
    [string]$StagingServiceName = 'sk-checkin-staging',
    [string]$StagingDbName = 'sk_checkin_staging',
    [string]$RedisPassword = 'Bf4#hN8kQ$mT2wX6'
)

$ErrorActionPreference = 'Stop'
Write-Host "=== Staging environment setup ===" -ForegroundColor Cyan

# ----------------------------------------------------------------
# 1. Create staging PostgreSQL database
# ----------------------------------------------------------------
Write-Host "`n[1/5] Creating staging database..." -ForegroundColor Yellow
$env:PGPASSWORD = $StagingDbPassword

# Drop + recreate for a clean slate. COMMENT OUT the drop if you want to preserve data.
& $PsqlPath --host=localhost --port=5432 --username=postgres --dbname=postgres `
    --command="DROP DATABASE IF EXISTS $StagingDbName;" 2>&1 | Out-Null
& $PsqlPath --host=localhost --port=5432 --username=postgres --dbname=postgres `
    --command="CREATE DATABASE $StagingDbName;" 2>&1 | Out-Null
Write-Host "  ✓ Database $StagingDbName ready"

# ----------------------------------------------------------------
# 2. Publish app to staging folder
# ----------------------------------------------------------------
Write-Host "`n[2/5] Publishing staging build..." -ForegroundColor Yellow
$stagingPublish = Join-Path $RepoRoot 'publish-staging'
if (Test-Path $stagingPublish) { Remove-Item $stagingPublish -Recurse -Force }
& dotnet publish (Join-Path $RepoRoot 'src\SKCheckin.Web\SKCheckin.Web.csproj') -c Release -o $stagingPublish --nologo | Out-Null
Write-Host "  ✓ Published to $stagingPublish"

# ----------------------------------------------------------------
# 3. Install NSSM service for staging
# ----------------------------------------------------------------
Write-Host "`n[3/5] Installing $StagingServiceName NSSM service..." -ForegroundColor Yellow
# Remove existing if present.
$existing = & sc.exe query $StagingServiceName 2>&1
if ($LASTEXITCODE -eq 0) {
    & $NssmPath stop $StagingServiceName 2>&1 | Out-Null
    & $NssmPath remove $StagingServiceName confirm | Out-Null
}

$dllPath = Join-Path $stagingPublish 'SKCheckin.Web.dll'
& $NssmPath install $StagingServiceName 'dotnet' $dllPath | Out-Null
& $NssmPath set $StagingServiceName AppDirectory $stagingPublish | Out-Null
& $NssmPath set $StagingServiceName Description 'SKCheckin STAGING environment' | Out-Null
& $NssmPath set $StagingServiceName Start SERVICE_DEMAND_START | Out-Null
& $NssmPath set $StagingServiceName AppExit Default Restart | Out-Null
& $NssmPath set $StagingServiceName AppRestartDelay 5000 | Out-Null
& $NssmPath set $StagingServiceName AppStopMethodConsole 10000 | Out-Null

# Environment variables — staging isolation
$envVars = @(
    "ASPNETCORE_ENVIRONMENT=Staging",
    "ASPNETCORE_URLS=http://127.0.0.1:$StagingPort",
    "ConnectionStrings__DefaultConnection=Host=localhost;Port=5432;Database=$StagingDbName;Username=postgres;Password=$StagingDbPassword;Maximum Pool Size=50;Minimum Pool Size=5",
    "JwtSettings__Secret=$StagingJwtSecret",
    "Redis__ConnectionString=127.0.0.1:6379,password=$RedisPassword,abortConnect=false,name=sk-checkin-staging"
)
# NSSM env vars are passed as a single string with NUL-separated entries, but the PowerShell
# wrapper accepts a string array — join with newlines as NSSM expects.
$envString = $envVars -join "`0"
& $NssmPath set $StagingServiceName AppEnvironmentExtra $envString | Out-Null
Write-Host "  ✓ Service $StagingServiceName installed on port $StagingPort"

# ----------------------------------------------------------------
# 4. Start staging service
# ----------------------------------------------------------------
Write-Host "`n[4/5] Starting staging service..." -ForegroundColor Yellow
Start-Service $StagingServiceName
Start-Sleep -Seconds 3

# Health check
$healthy = $false
for ($i = 0; $i -lt 10; $i++) {
    try {
        $res = Invoke-WebRequest -Uri "http://127.0.0.1:$StagingPort/health/live" `
            -Headers @{ 'Host' = 'staging.checkin.gianguyen.cloud'; 'X-Forwarded-Proto' = 'https' } `
            -UseBasicParsing -TimeoutSec 2 -ErrorAction Stop
        if ($res.StatusCode -eq 200) { $healthy = $true; break }
    } catch { Start-Sleep -Seconds 1 }
}
if ($healthy) { Write-Host "  ✓ Staging healthy on port $StagingPort" -ForegroundColor Green }
else { Write-Error "Staging did not become healthy. Check logs in $stagingPublish\logs\" }

# ----------------------------------------------------------------
# 5. Next steps reminder
# ----------------------------------------------------------------
Write-Host "`n[5/5] Next manual steps:" -ForegroundColor Yellow
Write-Host ""
Write-Host "  1. Add Cloudflare tunnel route for staging.checkin.gianguyen.cloud → http://localhost:$StagingPort"
Write-Host "     cloudflared tunnel route dns <tunnel-id> staging.checkin.gianguyen.cloud"
Write-Host ""
Write-Host "  2. Update AllowedHosts in appsettings.Staging.json to include staging domain"
Write-Host ""
Write-Host "  3. Create an admin user in the staging database:"
Write-Host "     psql -h localhost -U postgres -d $StagingDbName -f perf-tests\data\seed-test-data.sql"
Write-Host ""
Write-Host "  4. Verify: curl http://127.0.0.1:$StagingPort/health/ready"
Write-Host ""
Write-Host "=== Staging setup complete ===" -ForegroundColor Green

$env:PGPASSWORD = $null
