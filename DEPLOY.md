# DEPLOY — sk-checkin

Step-by-step deploy procedure. **Never skip the pre-flight checklist.**

---

## Pre-flight checklist (5 min)

- [ ] **Git clean**: `git status` — no uncommitted changes
- [ ] **On `main` branch**: `git branch --show-current` = `main`
- [ ] **CI passing**: last commit green on GitHub Actions
- [ ] **Not within 2 hours of a live event**: check calendar
- [ ] **Take a fresh backup**: `C:\Projects\sk_checkin\scripts\backup-db.ps1`
- [ ] **Staging deployed + smoke tested**: push to staging first if change touches DB

---

## Quick deploy (happy path)

```powershell
# Run as Administrator
cd C:\Projects\sk_checkin
.\scripts\deploy.ps1
```

This does:
1. `dotnet publish` to `releases\<version>\`
2. Stops `sk-checkin`
3. Retargets `publish\` junction to the new release
4. Starts `sk-checkin`
5. Probes `/health/live` up to 20 seconds
6. **If unhealthy → automatic rollback** to previous release
7. Prunes releases, keeps last 5

The version tag defaults to `{timestamp}-{git-short-hash}`. Override with `-Version 1.2.3`.

---

## Manual deploy (if the script fails)

```powershell
# 1. Publish
dotnet publish src\SKCheckin.Web\SKCheckin.Web.csproj -c Release -o C:\Projects\sk_checkin\releases\manual-20260412

# 2. Stop service
Stop-Service sk-checkin

# 3. Retarget junction — preserve existing folder
$junction = 'C:\Projects\sk_checkin\publish'
if (Test-Path $junction) { (Get-Item $junction -Force).Delete() }
New-Item -ItemType Junction -Path $junction -Target 'C:\Projects\sk_checkin\releases\manual-20260412'

# 4. Start service
Start-Service sk-checkin

# 5. Verify
Start-Sleep -Seconds 5
curl.exe -H "Host: checkin.gianguyen.cloud" -H "X-Forwarded-Proto: https" http://127.0.0.1:5001/health/live
```

---

## Post-deploy verification (3 min)

```powershell
# 1. Health check
curl.exe -H "Host: checkin.gianguyen.cloud" -H "X-Forwarded-Proto: https" http://127.0.0.1:5001/health/live
# Expected: 200

# 2. Smoke test (if k6 installed)
cd C:\Projects\sk_checkin
& 'C:\Program Files\k6\k6.exe' run perf-tests\scripts\tc01-smoke.js
# Expected: 100% checks pass

# 3. Check logs for errors
Get-Content publish\logs\log-$(Get-Date -Format 'yyyyMMdd').txt -Tail 50 | Select-String -Pattern 'ERR|FATAL'
# Expected: nothing (or only pre-existing entries)
```

**If any step fails**: `.\scripts\rollback.ps1`

---

## First-time setup (new server)

1. **Install prerequisites**:
   - Windows Server 2019+
   - .NET 8 Runtime (ASP.NET Core)
   - PostgreSQL 16
   - Redis for Windows (or WSL)
   - NSSM (via winget)
   - Cloudflared (Windows service)

2. **Clone repo**:
   ```powershell
   git clone <repo-url> C:\Projects\sk_checkin
   ```

3. **Create databases**:
   ```powershell
   $env:PGPASSWORD = '<postgres-password>'
   psql -U postgres -c "CREATE DATABASE sk_checkin;"
   ```

4. **First deploy** (creates the junction from scratch):
   ```powershell
   .\scripts\deploy.ps1 -Version initial
   ```

5. **Install NSSM service**:
   ```powershell
   nssm install sk-checkin dotnet C:\Projects\sk_checkin\publish\SKCheckin.Web.dll
   nssm set sk-checkin AppDirectory C:\Projects\sk_checkin\publish
   # Set env vars — ASPNETCORE_ENVIRONMENT, ASPNETCORE_URLS, ConnectionStrings__DefaultConnection,
   # JwtSettings__Secret, Redis__ConnectionString, Email__*, Telegram__BotToken, Telegram__ChatId
   nssm edit sk-checkin  # use GUI for env vars
   ```

6. **Apply ops setup** (NSSM recovery + backup tasks):
   ```powershell
   .\scripts\setup-ops.ps1 -PgPassword '<postgres-password>'
   ```

7. **Cloudflare tunnel route**:
   ```powershell
   cloudflared tunnel route dns <tunnel-id> checkin.gianguyen.cloud
   # Edit config.yml to forward to http://localhost:5001 with Host header
   ```

8. **Start + verify**:
   ```powershell
   Start-Service sk-checkin
   curl https://checkin.gianguyen.cloud/health/live
   ```

---

## Deploy to staging

Staging is a separate NSSM service (`sk-checkin-staging`) on port 5002 with its own DB (`sk_checkin_staging`).

```powershell
# First time — provision staging
.\scripts\setup-staging.ps1 `
    -StagingDbPassword 'staging-pass' `
    -StagingJwtSecret '<generate 64-byte base64>'

# Subsequent deploys to staging
dotnet publish src\SKCheckin.Web\SKCheckin.Web.csproj -c Release -o C:\Projects\sk_checkin\publish-staging
Restart-Service sk-checkin-staging
```

Staging should always be deployed **first** when a change touches DB migrations, concurrency, or hot paths. Let it run overnight before promoting to production.
