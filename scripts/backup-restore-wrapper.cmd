@echo off
REM Production credentials are read from process-environment variables set by NSSM (AppEnvironmentExtra).
REM Required env vars: PGPASSWORD
if "%PGPASSWORD%"=="" (
    echo ERROR: PGPASSWORD environment variable is not set. Configure via NSSM AppEnvironmentExtra.
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Projects\sk_checkin\scripts\backup-restore-test.ps1" > "C:\Projects\sk_checkin\logs\restore-test-last.log" 2>&1
