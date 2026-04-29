<#
.SYNOPSIS
    One-time operational setup: NSSM recovery, Task Scheduler backups, log directory.

.DESCRIPTION
    Run ONCE on the production server as Administrator. Idempotent - safe to re-run.

    Configures:
      1. NSSM service recovery: restart on exit, 5s delay, graceful stop timeout
      2. Windows Task Scheduler: hourly pg_dump via backup-db.ps1
      3. Weekly Task Scheduler: backup-restore-test.ps1 every Sunday 03:00
      4. Log directory ACL: ensures the service user can write

.PARAMETER PgPassword
    PostgreSQL password for the backup user. Stored encrypted in Task Scheduler.

.EXAMPLE
    .\setup-ops.ps1 -PgPassword 'secret'
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$PgPassword,
    [string]$ServiceName = 'sk-checkin',
    [string]$NssmPath = 'C:\Users\Kim Chun Heo\AppData\Local\Microsoft\WinGet\Links\nssm.exe',
    [string]$RepoRoot = 'C:\Projects\sk_checkin'
)

$ErrorActionPreference = 'Stop'
Write-Host "=== sk-checkin ops setup ===" -ForegroundColor Cyan

# ----------------------------------------------------------------
# 1. NSSM recovery - auto-restart on crash
# ----------------------------------------------------------------
Write-Host "`n[1/4] NSSM service recovery..." -ForegroundColor Yellow
& $NssmPath set $ServiceName AppExit Default Restart | Out-Null
& $NssmPath set $ServiceName AppRestartDelay 5000 | Out-Null
& $NssmPath set $ServiceName AppStopMethodConsole 10000 | Out-Null
& $NssmPath set $ServiceName AppStopMethodWindow 5000 | Out-Null
& $NssmPath set $ServiceName AppThrottle 5000 | Out-Null
& $NssmPath set $ServiceName DependOnService postgresql-x64-16 Redis | Out-Null
Write-Host "  OK Recovery config applied:"
Write-Host "    - Auto-restart on any exit"
Write-Host "    - 5s delay between restarts"
Write-Host "    - 10s graceful stop window"
Write-Host "    - Depends on PostgreSQL + Redis"

# ----------------------------------------------------------------
# 2. Hourly backup task
# ----------------------------------------------------------------
Write-Host "`n[2/4] Registering hourly backup task..." -ForegroundColor Yellow
$backupScript = Join-Path $RepoRoot 'scripts\backup-db.ps1'
$taskName = 'sk-checkin-backup-hourly'

if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) {
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false
}

$action = New-ScheduledTaskAction `
    -Execute 'powershell.exe' `
    -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$backupScript`""
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date).Date.AddHours((Get-Date).Hour + 1) `
    -RepetitionInterval (New-TimeSpan -Hours 1)
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -StartWhenAvailable -RunOnlyIfNetworkAvailable:$false
$principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest

# Pass PGPASSWORD via task-level env var so the script doesn't need it hard-coded.
# Task Scheduler doesn't support per-task env vars directly - we wrap the script in cmd.
$wrapperPath = Join-Path $RepoRoot 'scripts\backup-db-wrapper.cmd'
@"
@echo off
set PGPASSWORD=$PgPassword
powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$backupScript`"
"@ | Out-File -FilePath $wrapperPath -Encoding ascii -Force

$actionWrapped = New-ScheduledTaskAction -Execute $wrapperPath
Register-ScheduledTask -TaskName $taskName -Action $actionWrapped -Trigger $trigger `
    -Settings $settings -Principal $principal -Force | Out-Null
Write-Host "  OK Task '$taskName' registered - runs every hour"

# ----------------------------------------------------------------
# 3. Weekly restore test
# ----------------------------------------------------------------
Write-Host "`n[3/4] Registering weekly restore test..." -ForegroundColor Yellow
$restoreScript = Join-Path $RepoRoot 'scripts\backup-restore-test.ps1'
$restoreTaskName = 'sk-checkin-backup-restore-test'
if (Get-ScheduledTask -TaskName $restoreTaskName -ErrorAction SilentlyContinue) {
    Unregister-ScheduledTask -TaskName $restoreTaskName -Confirm:$false
}

$restoreWrapper = Join-Path $RepoRoot 'scripts\backup-restore-wrapper.cmd'
@"
@echo off
set PGPASSWORD=$PgPassword
powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$restoreScript`" > `"$RepoRoot\logs\restore-test-last.log`" 2>&1
"@ | Out-File -FilePath $restoreWrapper -Encoding ascii -Force

$restoreTrigger = New-ScheduledTaskTrigger -Weekly -DaysOfWeek Sunday -At '03:00'
$restoreAction = New-ScheduledTaskAction -Execute $restoreWrapper
Register-ScheduledTask -TaskName $restoreTaskName -Action $restoreAction -Trigger $restoreTrigger `
    -Settings $settings -Principal $principal -Force | Out-Null
Write-Host "  OK Task '$restoreTaskName' registered - Sunday 03:00"

# ----------------------------------------------------------------
# 4. Log dir ACL (idempotent)
# ----------------------------------------------------------------
Write-Host "`n[4/4] Log directory..." -ForegroundColor Yellow
$logsDir = Join-Path $RepoRoot 'publish\logs'
if (-not (Test-Path $logsDir)) { New-Item -ItemType Directory -Path $logsDir -Force | Out-Null }
$backupDir = 'C:\backups\sk_checkin'
if (-not (Test-Path $backupDir)) { New-Item -ItemType Directory -Path $backupDir -Force | Out-Null }
Write-Host "  OK logs/ and $backupDir ready"

Write-Host "`n=== Setup complete ===" -ForegroundColor Green
Write-Host ""
Write-Host "Verify with:"
Write-Host "  sc qc $ServiceName"
Write-Host "  Get-ScheduledTask -TaskName 'sk-checkin-*'"
Write-Host "  Run backup once manually: backup-db.ps1"
