# OPERATIONS RUNBOOK — sk-checkin

Vận hành production cho `sk-checkin` trên Windows Server + NSSM + PostgreSQL + Redis + Cloudflare Tunnel.

> **Escalation**: service down → call on-call trước → check health → restart → rollback → restore backup.

---

## 1. Topology

```
Internet
   │
Cloudflare Edge  (checkin.gianguyen.cloud)
   │  (Cloudflare Tunnel)
   ▼
Windows Server
   ├── NSSM service: sk-checkin           → http://127.0.0.1:5001
   ├── NSSM service: sk-checkin-staging   → http://127.0.0.1:5002  (if provisioned)
   ├── PostgreSQL 16:    localhost:5432   (sk_checkin, sk_checkin_staging)
   └── Redis:            localhost:6379   (shared, ACL via password)
```

| Piece | Depends on | Managed via |
|---|---|---|
| `sk-checkin` service | PostgreSQL, Redis | NSSM |
| PostgreSQL | — | Windows Service `postgresql-x64-16` |
| Redis | — | Windows Service `Redis` |
| Cloudflare Tunnel | internet, Cloudflare account | `cloudflared` Windows service |

---

## 2. Daily health check (2 minutes)

Every morning, run:

```powershell
# 1. Service status
sc query sk-checkin
sc query postgresql-x64-16
sc query Redis
sc query cloudflared

# 2. App liveness
curl.exe -s -H "Host: checkin.gianguyen.cloud" -H "X-Forwarded-Proto: https" http://127.0.0.1:5001/health/live
# Expected: HTTP 200

# 3. Ready check (requires admin login, use browser)
#    https://checkin.gianguyen.cloud/health/ready
#    Expected: "Healthy" + DB + Redis + disk all green

# 4. Backup check — most recent should be < 90 minutes old
Get-ChildItem C:\backups\sk_checkin\sk_checkin_*.sql.gz |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 3 Name, @{N='Age';E={(Get-Date) - $_.LastWriteTime}}, @{N='SizeMB';E={[math]::Round($_.Length/1MB, 2)}}
```

Red flags:
- Any service `STOPPED` unexpectedly → go to §3
- `/health/live` returns non-200 → go to §3
- Latest backup > 2 hours old → go to §7
- Disk space < 2 GB → go to §8

---

## 3. Service down — restart procedure

```powershell
# A. Stop cleanly first (service may be in a limbo state)
Stop-Service sk-checkin -Force

# B. Tail last 30 lines of today's log to see WHY it died
Get-Content C:\Projects\sk_checkin\publish\logs\log-$(Get-Date -Format 'yyyyMMdd').txt -Tail 30

# C. Check Windows Event Log for crash
Get-EventLog -LogName Application -Source sk-checkin -Newest 5

# D. Start service
Start-Service sk-checkin

# E. Verify
Start-Sleep -Seconds 5
curl.exe -s -o nul -w "%{http_code}" -H "Host: checkin.gianguyen.cloud" -H "X-Forwarded-Proto: https" http://127.0.0.1:5001/health/live
# Expected: 200
```

**If restart loop (NSSM keeps trying, service never stays up)**:
- Check logs for a recurring exception — usually DB/Redis connection
- Verify PostgreSQL + Redis are running
- Check migration status: try `dotnet ef database update` manually from repo root
- If migration failed: restore latest backup (§7) and re-run deploy

**If service runs but returns 500**:
- Go to §4 (rollback)

---

## 4. Rollback to previous release

```powershell
# List all available releases
C:\Projects\sk_checkin\scripts\rollback.ps1 -List

# Rollback to previous (default — one step back)
C:\Projects\sk_checkin\scripts\rollback.ps1

# Or rollback to a specific version
C:\Projects\sk_checkin\scripts\rollback.ps1 -Version 20260411-abc1234
```

The script:
1. Stops `sk-checkin`
2. Retargets the `publish/` junction to the chosen release folder
3. Starts `sk-checkin`
4. Probes `/health/live`, aborts if unhealthy

**If rollback itself fails**:
- The script will print `MANUAL INTERVENTION REQUIRED`
- Manually delete `C:\Projects\sk_checkin\publish` (junction only, NOT target)
- Point it at the oldest known-good release:
  ```powershell
  New-Item -ItemType Junction -Path C:\Projects\sk_checkin\publish -Target C:\Projects\sk_checkin\releases\<version>
  Start-Service sk-checkin
  ```

---

## 5. Deploy a new version

```powershell
# Full deploy: build + publish + swap junction + health check + prune old releases
C:\Projects\sk_checkin\scripts\deploy.ps1
```

The script auto-generates a version tag from the git hash + timestamp. Override with `-Version 1.2.3`.

**Deploy window recommendations**:
- NEVER deploy within 2 hours of an event start time
- Always run `scripts\backup-db.ps1` manually right before deploy
- Watch `/health/ready` immediately after — DB migration runs on first request

---

## 6. Restore from backup

```powershell
# A. Stop the service so no new data is written
Stop-Service sk-checkin

# B. List available backups
Get-ChildItem C:\backups\sk_checkin\sk_checkin_*.sql.gz | Sort-Object LastWriteTime -Descending

# C. Decompress the chosen backup
$backup = 'C:\backups\sk_checkin\sk_checkin_20260411_120000.sql.gz'
$sqlFile = "$env:TEMP\restore.sql"
$fs = [System.IO.File]::OpenRead($backup)
$gz = New-Object System.IO.Compression.GZipStream($fs, [System.IO.Compression.CompressionMode]::Decompress)
$out = [System.IO.File]::Create($sqlFile)
$gz.CopyTo($out)
$out.Dispose(); $gz.Dispose(); $fs.Dispose()

# D. Drop + recreate the prod DB (DANGER — this deletes current data)
$env:PGPASSWORD = '<prod-password>'
& "C:\Program Files\PostgreSQL\16\bin\psql.exe" -h localhost -U postgres -d postgres `
    -c "DROP DATABASE sk_checkin; CREATE DATABASE sk_checkin;"

# E. Restore
& "C:\Program Files\PostgreSQL\16\bin\psql.exe" -h localhost -U postgres -d sk_checkin -f $sqlFile

# F. Clean up temp file
Remove-Item $sqlFile

# G. Start service
Start-Service sk-checkin

# H. Verify
Start-Sleep -Seconds 5
curl.exe -s -H "Host: checkin.gianguyen.cloud" -H "X-Forwarded-Proto: https" http://127.0.0.1:5001/health/ready
```

**Restore test is run automatically every Sunday 03:00** via `sk-checkin-backup-restore-test` Task Scheduler task. Check `logs\restore-test-last.log` if the alert channel reports a failure.

---

## 7. Backup not running / outdated

Check the scheduled task:

```powershell
Get-ScheduledTask -TaskName 'sk-checkin-backup-hourly' | Get-ScheduledTaskInfo
# Look at LastRunTime, LastTaskResult (0 = ok), NextRunTime
```

If `LastTaskResult` is non-zero:
- Open Task Scheduler → find the task → History tab → read the error
- Common causes:
  - PGPASSWORD not set in the wrapper `.cmd` file
  - Disk full (no space for new backup)
  - `pg_dump` path changed (new PostgreSQL version)
- Fix, then run manually:
  ```powershell
  & C:\Projects\sk_checkin\scripts\backup-db-wrapper.cmd
  ```

Re-register the task from scratch:
```powershell
C:\Projects\sk_checkin\scripts\setup-ops.ps1 -PgPassword '<prod-password>'
```

---

## 8. Disk space low

```powershell
# See what's taking space under the project
Get-ChildItem C:\Projects\sk_checkin -Directory |
    ForEach-Object { [PSCustomObject]@{
        Path = $_.FullName
        SizeMB = [math]::Round((Get-ChildItem $_.FullName -Recurse -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum / 1MB, 1)
    }} | Sort-Object SizeMB -Descending
```

Common fat folders:
- `publish\logs\` — Serilog retains 30 days × 50MB = up to 1.5 GB
- `releases\` — prod keeps last 5 releases ≈ 500 MB
- `C:\backups\sk_checkin\` — hourly + daily + weekly + monthly

**Quick wins**:
- Delete release folders older than 30 days (prod only keeps 5 anyway)
- Trim Serilog log files older than 7 days from `publish\logs\`
- Old backups are auto-pruned by `backup-db.ps1` — if not, run it manually

---

## 9. Telegram alert noisy / not firing

**Noisy** (flooded with same message):
- The sink has 30s cool-down per distinct message. If the same exception fires >1/min, you still see >30 msgs/hr
- Identify root cause via log file, fix

**Not firing**:
```powershell
# Check env vars on the service
& 'C:\Users\Kim Chun Heo\AppData\Local\Microsoft\WinGet\Links\nssm.exe' get sk-checkin AppEnvironmentExtra
# Look for Telegram__BotToken and Telegram__ChatId
```

If missing, add them via NSSM and restart:
```powershell
# (current env vars + new ones, joined with NUL \0 — easier to edit via GUI)
nssm edit sk-checkin
```

Test from PowerShell:
```powershell
$token = '<bot-token>'
$chat = '<chat-id>'
Invoke-RestMethod "https://api.telegram.org/bot$token/sendMessage" -Method Post -Body @{ chat_id = $chat; text = 'sk-checkin test alert' }
```

---

## 10. Rotate a secret (JWT / DB password / Redis password)

See [SECRETS.md](SECRETS.md).

---

## 11. Add a new scanner device

Scanner app auth works via JWT bearer. To give a new phone/tablet access:

1. **Admin creates a user** with role `NhanVien` via `/Users/Create` in the admin UI
2. **Copy the invitation link** from the success banner
3. **Send link to scanner user** (Zalo / Messenger). They set their password
4. **User logs in** on the scanner app with username + password — app receives JWT
5. Test by scanning a test QR

If the scanner is used in offline/poor connectivity: enable the app's retry queue (scanner app responsibility).

---

## 12. Scale during a big event (>3000 guests)

Our current setup is **single-instance**. For events >3000 guests:

**Pre-event**:
1. Increase Npgsql pool: NSSM env var `ConnectionStrings__DefaultConnection` → add `Maximum Pool Size=300`
2. Increase Redis memory if `redis-cli info memory` shows > 60% of limit
3. Run `perf-tests\scripts\tc02-load.js` against staging to confirm p95 < 500ms at expected load
4. Take a backup right before doors open
5. Start monitoring dashboard (Grafana — see §13)

**During event**:
- Watch `/metrics` for request rate, error rate, DB pool usage
- Watch `logs\log-YYYYMMDD.txt` for WARN/ERROR patterns
- If scan endpoint slows down: check `pg_stat_activity` for long queries

**After event**:
- Take a backup
- Review audit log for anomalies
- Export check-in report for partner

---

## 13. Metrics dashboard

Prometheus scrape endpoint: `/metrics` (requires SuperAdmin auth). Expose to Prometheus:

```yaml
# prometheus.yml
scrape_configs:
  - job_name: sk-checkin
    scrape_interval: 15s
    metrics_path: /metrics
    basic_auth:
      username: '<admin-user>'
      password: '<admin-token-or-session-cookie>'
    static_configs:
      - targets: ['127.0.0.1:5001']
```

Grafana dashboards (recommended panels):
- HTTP p50/p95/p99 by route
- Request rate by status code
- In-flight requests
- DB connection pool usage
- Redis ops/sec
- Checkin scan rate (custom counter, future)

Alert rules (see `monitoring/alerts.yml` if configured):
- p95 > 500ms for 5 min
- error rate > 1% for 3 min
- DB pool > 80% for 2 min
- Disk free < 2 GB

---

## 14. Escalation

| Severity | Response time | Who | Channel |
|---|---|---|---|
| P0 (site down) | 5 min | On-call | Phone + Telegram |
| P1 (degraded) | 15 min | On-call | Telegram |
| P2 (non-critical) | 4 hours | Assignee | Email / Zalo |
| P3 (nice-to-fix) | 1-2 weeks | Backlog | GitHub issue |

**On-call contact**:
- **Primary**: Nguyễn Đức Huy — Telegram [@ndh0408](https://t.me/ndh0408) — chat ID `6862779638`
- **Alert channel**: Telegram bot [@GiaNguyenAPT_bot](https://t.me/GiaNguyenAPT_bot) — sends ERROR/FATAL logs + backup failures automatically
- **For P0**: also call directly on registered phone (add SĐT khi có)
