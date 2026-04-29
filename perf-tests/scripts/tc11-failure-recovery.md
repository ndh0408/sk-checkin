# TC-11: Failure & Recovery — Manual Procedure

This is a **manual** test case. k6 cannot induce infrastructure failures safely, so
execute these steps by hand while a baseline TC-02 load test is running in another
terminal.

## Setup

Terminal A — start TC-02 at steady 50 VU:

```bash
k6 run -e DURATION=15m perf-tests/scripts/tc02-load.js
```

Terminal B — monitoring:

```powershell
# Windows
Get-Counter '\Process(dotnet)\Working Set - Private' -Continuous
```

## Scenarios

### 11.1 — PostgreSQL restart mid-load
1. At T+2min, restart PostgreSQL: `Restart-Service postgresql-x64-16`
2. **Expect**: Scan requests return 503/500 for ~10-30s then recover. No process crash.
3. **Verify**: EF Core retries kick in (serializable retry logic in CheckinService).
4. **Fail if**: sk-checkin crashes, or recovery takes >60s after postgres is up.

### 11.2 — Redis restart mid-load
1. At T+4min: `Restart-Service Redis`  (or kill redis-server.exe)
2. **Expect**: SignalR clients disconnect; cached stats fall back to DB. Scanning continues.
3. **Verify**: Redis backplane reconnects within 5s (via `PUBSUB CHANNELS`).
4. **Fail if**: SignalR permanently broken, or cache corruption.

### 11.3 — sk-checkin service restart
1. At T+6min: `Restart-Service sk-checkin`
2. **Expect**: 15-30s of errors, then full recovery. In-flight export jobs resume via
   `Pending → Processing` state check.
3. **Verify**: No duplicate checkins created (DB constraint test).
4. **Fail if**: Duplicate `Checkins` rows exist for a single guest.

### 11.4 — Disk full
1. Before test, fill the log disk to 95%: `fsutil file createnew filler 5000000000`
2. Run TC-02 for 1 minute.
3. **Expect**: Log rotation + retention kicks in; older logs deleted before new writes block.
4. **Fail if**: service locks up on log write, or log data silently dropped.

### 11.5 — CPU starvation
1. `Start-Process -FilePath "C:\Windows\System32\cmd.exe" -ArgumentList "/c for /l %i in (1,1,4) do start /B ping -t 127.0.0.1 > nul"` (peg ~4 cores)
2. **Expect**: p95 latency grows but no 5xx errors.
3. **Fail if**: health check fails.

## Reporting

For each scenario, record:
- Time to first error (after fault injected)
- Error rate during fault
- Time to recovery
- Any data integrity issues (duplicates, missing rows, orphaned records)
- Service crash? (yes/no)

Results go in `perf-tests/results/tc11-<date>.md`.
