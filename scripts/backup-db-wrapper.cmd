@echo off
REM Production credentials are read from process-environment variables set by NSSM (AppEnvironmentExtra).
REM Required env vars: PGPASSWORD, TELEGRAM_BOT_TOKEN, TELEGRAM_CHAT_ID
REM See SECRETS.md "Backup credentials" section for the rotation runbook.
if "%PGPASSWORD%"=="" (
    echo ERROR: PGPASSWORD environment variable is not set. Configure via NSSM AppEnvironmentExtra.
    exit /b 1
)
if "%TELEGRAM_BOT_TOKEN%"=="" (
    echo WARN: TELEGRAM_BOT_TOKEN not set — backup will run but failure alerts will not be sent.
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Projects\sk_checkin\scripts\backup-db.ps1"
