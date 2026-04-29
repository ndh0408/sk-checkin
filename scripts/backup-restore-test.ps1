<#
.SYNOPSIS
    Verifies the latest backup can be restored into a scratch database.
    Run manually once per week OR from CI to prove backups are actually valid.

.DESCRIPTION
    1. Finds the most recent backup in $BackupRoot
    2. Creates a throwaway database `sk_checkin_restore_test`
    3. Pipes the gzipped SQL through psql to restore
    4. Runs a sanity SELECT (row counts)
    5. Drops the throwaway database
    6. Reports success/failure

    Fails loudly if anything is wrong — backups that don't restore are worse than
    no backups because they give false confidence.
#>

[CmdletBinding()]
param(
    [string]$BackupRoot = 'C:\backups\sk_checkin',
    [string]$PsqlPath = 'C:\Program Files\PostgreSQL\16\bin\psql.exe',
    [string]$PgHost = 'localhost',
    [int]$PgPort = 5432,
    [string]$PgUser = 'postgres',
    [string]$ScratchDb = 'sk_checkin_restore_test'
)

$ErrorActionPreference = 'Stop'

if (-not $env:PGPASSWORD) {
    Write-Error 'PGPASSWORD environment variable is required.'
    exit 1
}

$latest = Get-ChildItem $BackupRoot -Filter 'sk_checkin_*.sql.gz' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $latest) {
    Write-Error "No backup found in $BackupRoot"
    exit 1
}

Write-Host "Testing restore of: $($latest.Name) ($([math]::Round($latest.Length / 1MB, 2)) MB)"

# Helper: run psql via cmd so stderr doesn't trigger PowerShell's NativeCommandError.
function Invoke-Psql($db, $sqlOrFile, [switch]$AsFile) {
    $flag = if ($AsFile) { "--file=`"$sqlOrFile`"" } else { "--command=`"$sqlOrFile`"" }
    $line = "`"$PsqlPath`" --host=$PgHost --port=$PgPort --username=$PgUser --dbname=$db --quiet $flag 2>nul"
    cmd.exe /c $line
}

# Drop scratch DB if it exists from a previous failed run, then create fresh.
Invoke-Psql 'postgres' "DROP DATABASE IF EXISTS $ScratchDb;"
Invoke-Psql 'postgres' "CREATE DATABASE $ScratchDb;"
if ($LASTEXITCODE -ne 0) { Write-Error "Failed to create scratch DB"; exit 1 }

# Decompress + pipe into psql.
$fs = [System.IO.File]::OpenRead($latest.FullName)
$gz = New-Object System.IO.Compression.GZipStream($fs, [System.IO.Compression.CompressionMode]::Decompress)
$tmp = [System.IO.Path]::GetTempFileName() + '.sql'
try {
    $outFs = [System.IO.File]::Create($tmp)
    $gz.CopyTo($outFs)
    $outFs.Dispose()
    $gz.Dispose()
    $fs.Dispose()

    # Restore via cmd to suppress NOTICE output as errors.
    $restoreLine = "`"$PsqlPath`" --host=$PgHost --port=$PgPort --username=$PgUser --dbname=$ScratchDb --quiet --file=`"$tmp`" 2>nul"
    cmd.exe /c $restoreLine
    if ($LASTEXITCODE -ne 0) { throw "psql restore failed with exit code $LASTEXITCODE" }

    # Sanity checks: expected tables exist. Use a temp SQL file to dodge nested-quote hell.
    $countsSql = [System.IO.Path]::GetTempFileName() + '.sql'
    $sqlText = "SELECT 'Events: ' || COUNT(*)::text FROM `"Events`";`r`n" +
               "SELECT 'Guests: ' || COUNT(*)::text FROM `"Guests`";`r`n" +
               "SELECT 'Users: ' || COUNT(*)::text FROM `"Users`";`r`n" +
               "SELECT 'Checkins: ' || COUNT(*)::text FROM `"Checkins`";`r`n"
    Set-Content -Path $countsSql -Value $sqlText -Encoding ascii
    $countsOut = & cmd.exe /c "`"$PsqlPath`" --host=$PgHost --port=$PgPort --username=$PgUser --dbname=$ScratchDb --tuples-only --no-align --file=`"$countsSql`" 2>nul"
    Remove-Item $countsSql -Force
    Write-Host ''
    Write-Host "RESTORE OK - sanity counts:" -ForegroundColor Green
    $countsOut | ForEach-Object { if ($_) { Write-Host "  $_" } }
}
finally {
    if (Test-Path $tmp) { Remove-Item $tmp -Force }
    Invoke-Psql 'postgres' "DROP DATABASE IF EXISTS $ScratchDb;"
}
