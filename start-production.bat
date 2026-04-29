@echo off
echo ===================================
echo   SK Check-in - Production Start
echo ===================================

:: Set environment
set ASPNETCORE_ENVIRONMENT=Production
set ASPNETCORE_URLS=http://localhost:5001

:: Build
echo Building...
dotnet build src\SKCheckin.Web -c Release --nologo -q
if errorlevel 1 (
    echo BUILD FAILED!
    pause
    exit /b 1
)

:: Create required directories
if not exist "src\SKCheckin.Web\wwwroot\uploads" mkdir "src\SKCheckin.Web\wwwroot\uploads"
if not exist "src\SKCheckin.Web\logs" mkdir "src\SKCheckin.Web\logs"
if not exist "src\SKCheckin.Web\data-protection-keys" mkdir "src\SKCheckin.Web\data-protection-keys"

:: Start
echo Starting on http://localhost:5000 ...
echo (Ctrl+C to stop)
dotnet run --project src\SKCheckin.Web -c Release --no-build --urls http://localhost:5001
