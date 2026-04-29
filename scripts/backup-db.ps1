<#
.SYNOPSIS
    Backup the sk_checkin PostgreSQL database with retention rotation.

.DESCRIPTION
    Runs pg_dump against localhost, compresses the output to a timestamped file,
    and prunes old backups using a grandfather-father-son policy:
      - 7 most recent hourly backups (past 24h)
      - 7 most recent daily backups
      - 4 most recent weekly backups (Monday dumps)
      - 3 most recent monthly backups (1st-of-month dumps)

    Every other backup is deleted. A restore test is NOT performed — run
    `scripts\backup-restore-test.ps1` manually once per week.

.PARAMETER BackupRoot
    Where to store backups. Default C:\backups\sk_checkin.

.EXAMPLE
    .\backup-db.ps1
    .\backup-db.ps1 -BackupRoot D:\db-backups
#>

[CmdletBinding()]
param(
    [string]$BackupRoot = 'C:\backups\sk_checkin',
    [string]$PgDumpPath = 'C:\Program Files\PostgreSQL\16\bin\pg_dump.exe',
    [string]$PgHost = 'localhost',
    [int]$PgPort = 5432,
    [string]$PgDatabase = 'sk_checkin',
    [string]$PgUser = 'postgres'
)

$ErrorActionPreference = 'Stop'

# Telegram alert on failure — reads bot/chat from env vars set by the wrapper .cmd file.
# No-op if vars not set (local dev runs silent).
function Send-FailureAlert($message) {
    $token = $env:TELEGRAM_BOT_TOKEN
    $chat  = $env:TELEGRAM_CHAT_ID
    if (-not $token -or -not $chat) { return }
    try {
        # Vietnamese alert with Vietnam local time. HTML format matches the app's TelegramSink.
        $vnTime = (Get-Date).ToString('HH:mm:ss dd/MM/yyyy')
        $text = "🔥 <b>BACKUP DB THẤT BẠI</b> — sk-checkin`n<i>$vnTime</i>`n`n<b>Lý do:</b>`n<pre>$message</pre>`n`n<b>Hành động:</b> Kiểm tra Task Scheduler + log tại C:\Projects\sk_checkin\publish\logs\"
        $body = @{ chat_id = $chat; text = $text; parse_mode = 'HTML' } | ConvertTo-Json -Compress
        # Force UTF-8 — PowerShell Invoke-RestMethod defaults to UTF-16 which Telegram rejects.
        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($body)
        Invoke-RestMethod -Uri "https://api.telegram.org/bot$token/sendMessage" -Method Post `
            -ContentType 'application/json; charset=utf-8' -Body $bodyBytes -TimeoutSec 5 | Out-Null
    } catch { Write-Warning "Telegram alert failed: $_" }
}

# Password must come from env var — never hard-coded.
if (-not $env:PGPASSWORD) {
    Send-FailureAlert 'Biến môi trường PGPASSWORD chưa được cấu hình. Backup không chạy được.'
    Write-Error 'PGPASSWORD environment variable is required.'
    exit 1
}

if (-not (Test-Path $BackupRoot)) {
    New-Item -ItemType Directory -Path $BackupRoot -Force | Out-Null
}

$timestamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$outputFile = Join-Path $BackupRoot "sk_checkin_$timestamp.sql.gz"

Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Starting backup → $outputFile"

# Step 1: dump to temp SQL file (pg_dump → file).
# cmd.exe redirection shields PowerShell from pg_dump's noisy stderr.
$tempSql = Join-Path $env:TEMP "sk_checkin_dump_$timestamp.sql"
$cmdLine = "`"$PgDumpPath`" --host=$PgHost --port=$PgPort --username=$PgUser --dbname=$PgDatabase --format=plain --no-owner --no-acl --file=`"$tempSql`" 2>nul"
cmd.exe /c $cmdLine

if ($LASTEXITCODE -ne 0 -or -not (Test-Path $tempSql) -or (Get-Item $tempSql).Length -eq 0) {
    Send-FailureAlert "Lệnh pg_dump thất bại (mã lỗi $LASTEXITCODE). Có thể PostgreSQL đang ngừng chạy hoặc sai mật khẩu."
    Write-Error "pg_dump failed with exit code $LASTEXITCODE"
    if (Test-Path $tempSql) { Remove-Item $tempSql -Force }
    exit 1
}

# Step 2: gzip the dump file via .NET, delete the temp file.
try {
    $inFs = [System.IO.File]::OpenRead($tempSql)
    $outFs = [System.IO.File]::Create($outputFile)
    $gz = New-Object System.IO.Compression.GZipStream($outFs, [System.IO.Compression.CompressionMode]::Compress)
    $inFs.CopyTo($gz)
    $gz.Dispose(); $outFs.Dispose(); $inFs.Dispose()
} finally {
    if (Test-Path $tempSql) { Remove-Item $tempSql -Force }
}

if (-not (Test-Path $outputFile) -or (Get-Item $outputFile).Length -eq 0) {
    Send-FailureAlert "Bước nén gzip thất bại. File SQL đã dump xong nhưng nén không được. Kiểm tra dung lượng đĩa."
    Write-Error "gzip step failed"
    exit 1
}

$size = (Get-Item $outputFile).Length / 1MB
Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Backup complete: $([math]::Round($size,2)) MB"

# -----------------------------------------------------------------
# Retention policy: keep 24 hourly + 7 daily + 4 weekly + 3 monthly.
# A backup is retained if it matches ANY of the four criteria.
# -----------------------------------------------------------------
$all = Get-ChildItem $BackupRoot -Filter 'sk_checkin_*.sql.gz' | Sort-Object LastWriteTime -Descending

$keepHourly  = $all | Select-Object -First 24
$keepDaily   = $all | Group-Object { $_.LastWriteTime.ToString('yyyy-MM-dd') } |
               ForEach-Object { $_.Group | Sort-Object LastWriteTime -Descending | Select-Object -First 1 } |
               Sort-Object LastWriteTime -Descending | Select-Object -First 7
$keepWeekly  = $all | Where-Object { $_.LastWriteTime.DayOfWeek -eq 'Monday' } |
               Group-Object { $_.LastWriteTime.ToString('yyyy-ww') } |
               ForEach-Object { $_.Group | Sort-Object LastWriteTime -Descending | Select-Object -First 1 } |
               Sort-Object LastWriteTime -Descending | Select-Object -First 4
$keepMonthly = $all | Where-Object { $_.LastWriteTime.Day -eq 1 } |
               Group-Object { $_.LastWriteTime.ToString('yyyy-MM') } |
               ForEach-Object { $_.Group | Sort-Object LastWriteTime -Descending | Select-Object -First 1 } |
               Sort-Object LastWriteTime -Descending | Select-Object -First 3

$keep = @($keepHourly + $keepDaily + $keepWeekly + $keepMonthly | Select-Object -Unique -Property FullName) | ForEach-Object { $_.FullName }
$delete = $all | Where-Object { $_.FullName -notin $keep }

if ($delete.Count -gt 0) {
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Pruning $($delete.Count) old backup(s)"
    $delete | ForEach-Object {
        Write-Host "  - $($_.Name)"
        Remove-Item $_.FullName -Force
    }
}

$finalCount = (Get-ChildItem $BackupRoot -Filter 'sk_checkin_*.sql.gz').Count
Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Done. $finalCount backup(s) retained in $BackupRoot"
