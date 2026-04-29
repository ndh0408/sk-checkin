# SECRETS — sk-checkin

Everything listed here is held **only** in NSSM `AppEnvironmentExtra` or in `C:\backups\*` files. Nothing sensitive is committed to git — `appsettings.json` contains placeholders only.

---

## Inventory

| Name | Used by | Where stored | Rotation cadence |
|---|---|---|---|
| `ConnectionStrings__DefaultConnection` | EF Core | NSSM env | Annually (or on suspected compromise) |
| `JwtSettings__Secret` | JWT signing | NSSM env | Every 6 months (forces re-login) |
| `Redis__ConnectionString` | Cache + SignalR backplane | NSSM env | Annually |
| `Email__Password` | SMTP (Gmail app password) | NSSM env | When Gmail expires it (rare) |
| `Telegram__BotToken` | Alert sink | NSSM env | Only if leaked |
| `Telegram__ChatId` | Alert sink | NSSM env | Not rotated (just an ID) |
| `PGPASSWORD` (backup task) | Scheduled backup job | Task Scheduler wrapper `.cmd` file, ACL admin-only | Match DB password rotation |
| `perftest@skcheckin.test` password | k6 load test only | `perf-tests\data\seed-test-data.sql` | Not sensitive, test-only |

---

## How to rotate

### 1. PostgreSQL password

```powershell
# 1. Change the postgres user password (as superuser)
$env:PGPASSWORD = '<OLD-password>'
$new = 'new-strong-password'
psql -h localhost -U postgres -d postgres -c "ALTER USER postgres PASSWORD '$new';"

# 2. Update the NSSM env var for sk-checkin
nssm edit sk-checkin
# Find ConnectionStrings__DefaultConnection, replace Password=xxx with new value
# Also update Redis__ConnectionString if it's on the same list

# 3. Update the backup wrapper .cmd
notepad C:\Projects\sk_checkin\scripts\backup-db-wrapper.cmd
# Change set PGPASSWORD=... to the new value

# 4. Update the restore-test wrapper
notepad C:\Projects\sk_checkin\scripts\backup-restore-wrapper.cmd

# 5. Restart service
Restart-Service sk-checkin

# 6. Test backup + health
& C:\Projects\sk_checkin\scripts\backup-db-wrapper.cmd
curl -H "Host: checkin.gianguyen.cloud" -H "X-Forwarded-Proto: https" http://127.0.0.1:5001/health/ready

# 7. Clear shell history / ensure no .cmd file is world-readable
```

### 2. JWT secret

**Warning**: Rotating JWT secret **invalidates all active sessions**. Every logged-in user + every scanner app JWT is immediately invalid. Do this off-hours.

```powershell
# 1. Generate a new 64-byte random secret
$new = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(64))
Write-Host $new  # copy to clipboard

# 2. Update NSSM env
nssm edit sk-checkin
# Replace JwtSettings__Secret value

# 3. Restart
Restart-Service sk-checkin

# 4. Users must re-login
```

### 3. Redis password

```powershell
# 1. Stop sk-checkin first (sessions will break briefly)
Stop-Service sk-checkin

# 2. Change Redis password (depends on Redis install)
# If using redis-server.exe, edit redis.conf requirepass line + restart
notepad 'C:\Program Files\Redis\redis.conf'
Restart-Service Redis

# 3. Update sk-checkin env
nssm edit sk-checkin
# Update Redis__ConnectionString=127.0.0.1:6379,password=<new>

# 4. Start
Start-Service sk-checkin

# 5. Verify
curl -H "Host: checkin.gianguyen.cloud" -H "X-Forwarded-Proto: https" http://127.0.0.1:5001/health/ready
# Redis check should be "Healthy"
```

### 4. Telegram bot token

Only rotate if the bot was leaked / compromised.

```powershell
# 1. Talk to @BotFather on Telegram
#    /mybots → select bot → API Token → Revoke current token → copy new token

# 2. Update NSSM env
nssm edit sk-checkin
# Replace Telegram__BotToken

# 3. Restart
Restart-Service sk-checkin

# 4. Test alert
# Trigger a test Error log entry and confirm it reaches the chat
```

### 5. Email app password (Gmail SMTP)

```powershell
# 1. Go to https://myaccount.google.com/apppasswords
#    Generate a new app password for "Mail" → copy 16-char code

# 2. Update NSSM env
nssm edit sk-checkin
# Replace Email__Password=xxx xxxx xxxx xxxx

# 3. Restart
Restart-Service sk-checkin

# 4. Test — create a test user in /Users/Create and confirm invite email arrives
```

---

## Leaked secret — emergency procedure

If a secret is suspected leaked (accidentally committed, forwarded to wrong chat, stolen laptop):

1. **Rotate immediately** (don't wait for scheduled rotation)
2. **Check audit log** for unauthorized access patterns:
   ```sql
   SELECT "Timestamp", "UserName", "Action", "IpAddress", "Detail"
     FROM "AuditLogs"
    WHERE "Timestamp" > NOW() - INTERVAL '7 days'
      AND "Action" = 'Login'
    ORDER BY "Timestamp" DESC;
   ```
3. **Check PostgreSQL session log** for unfamiliar client IPs:
   ```sql
   SELECT datname, usename, client_addr, state, query_start
     FROM pg_stat_activity
    WHERE datname = 'sk_checkin';
   ```
4. **Invalidate all refresh tokens** (JWT rotate forces re-login, but refresh tokens persist in DB):
   ```sql
   UPDATE "Users" SET "RefreshToken" = NULL, "RefreshTokenExpiry" = NULL;
   ```
5. **Force password reset** for any user who may have seen the leaked cred:
   - Admin → Users → Edit → Resend invitation (generates new invite token, blanks password)
6. **Take a backup snapshot** for forensics
7. **Report** to escalation channel (§14 in OPERATIONS.md)

---

## What NOT to do

- ❌ **Never** commit secrets to git — `.gitignore` excludes `appsettings.Production.json`, `.env*`, `*.key`, `*.pem`, `secrets.json`. Double-check with `git log -p` before pushing.
- ❌ **Never** put secrets in PowerShell history — use env vars or prompt.
- ❌ **Never** email/Zalo screenshots that contain the JWT bearer token (visible in DevTools → Application → Cookies).
- ❌ **Never** store the backup wrapper .cmd file in a shared location — it contains `PGPASSWORD` in plain text.

---

## Secret validation on boot

The app validates secrets at startup (`Program.cs` line ~108):
- `JwtSettings:Secret` is required → throws if missing
- `ConnectionStrings:DefaultConnection` is validated → throws if DB unreachable
- `Redis:ConnectionString` is optional → logs a warning and degrades gracefully

If the service fails to start after a rotation, the first place to look is:
```powershell
Get-Content C:\Projects\sk_checkin\publish\logs\log-$(Get-Date -Format 'yyyyMMdd').txt -Tail 20
```

A missing-secret error is usually obvious: `InvalidOperationException: JwtSettings:Secret is not configured`.
