# SKCheckin Performance Test Suite

Load, stress, spike, soak, and reliability tests for the 3000-guest film check-in event.
Runs against the **local** NSSM-hosted instance (`http://127.0.0.1:5001`) bypassing the
Cloudflare tunnel so measurements reflect true server capacity.

## Prerequisites

1. **k6** installed (`winget install --id GrafanaLabs.k6`)
2. **PostgreSQL client** (`psql.exe` at `C:\Program Files\PostgreSQL\16\bin\`)
3. **Redis client** (`redis-cli` on PATH) — optional, only for `watch-redis.sh`
4. **dotnet-counters** (`dotnet tool install -g dotnet-counters`) — for memory tests
5. The **sk-checkin** NSSM service must be running on 127.0.0.1:5001

## Directory layout

```
perf-tests/
├── data/
│   ├── seed-test-data.sql      # Creates 1 user, 1 event, 3000 guests + HMAC tokens
│   ├── reset-checkins.sql      # Rewinds all checkins to NotCheckedIn
│   └── GenHash/                # One-off console to generate BCrypt password hash
├── scripts/
│   ├── lib/
│   │   ├── config.js           # BASE_URL, credentials, event id, guest helpers
│   │   ├── auth.js             # login() + authHeaders() (cookie-based)
│   │   └── qrtoken.js          # HMAC-SHA256 QR token builder (matches QrCodeService)
│   ├── tc01-smoke.js           # 1 VU × 30s — sanity check all endpoints
│   ├── tc02-load.js            # 20 → 100 VU realistic mixed load (7 min)
│   ├── tc03-stress.js          # Ladder 50 → 800 VU to find breaking point (10 min)
│   ├── tc04-spike.js           # 0 → 300 VU in 10s, sudden door-opens burst
│   ├── tc05-soak.js            # 30 VU constant, default 2h (configurable)
│   ├── tc06-auth.js            # Login throughput + rate limiter verification
│   ├── tc07-import-export.js   # QR bulk regen + paged guest reads
│   ├── tc08-db-pressure.js     # Deep pagination, sort, search, filter queries
│   ├── tc09-memory.js          # Long low-concurrency — leak detection (30m default)
│   ├── tc10-queue-backlog.js   # Background job queue saturation
│   ├── tc11-failure-recovery.md  # MANUAL — infra faults (pg/redis/service restart)
│   └── tc12-concurrent-race.js   # N VUs × same guest — double-checkin prevention
├── monitoring/
│   ├── watch-system.ps1        # CPU / RAM / threads / handles of dotnet process
│   ├── watch-dotnet.ps1        # GC, threadpool, Kestrel counters via dotnet-counters
│   ├── watch-postgres.sh       # pg_stat_activity + lock waits
│   └── watch-redis.sh          # ops/sec, mem, clients, pubsub channels
└── results/                    # All monitoring logs + k6 json summaries land here
```

## First-time setup

```bash
# 1. Seed the database (creates user + 3000 guests with HMAC QR tokens)
PGPASSWORD='Q5H0Y8RkC4lrpHAoO6OooMEkUp3s0fwh' \
  "/c/Program Files/PostgreSQL/16/bin/psql.exe" -h localhost -U postgres -d sk_checkin \
  -f perf-tests/data/seed-test-data.sql

# 2. Verify
PGPASSWORD='...' psql ... -c \
  "SELECT COUNT(*) FROM \"Guests\" WHERE \"EventId\" = '22222222-2222-2222-2222-222222222222';"
# → 3000

# 3. Run smoke to validate auth + endpoint reachability
"/c/Program Files/k6/k6.exe" run perf-tests/scripts/tc01-smoke.js
```

## Running a test

The canonical workflow is: **reset → start monitors → run k6**.

```bash
# Reset checkin state (destructive tests only)
PGPASSWORD='...' psql ... -f perf-tests/data/reset-checkins.sql

# Terminal 1 — system metrics
powershell perf-tests/monitoring/watch-system.ps1

# Terminal 2 — postgres
bash perf-tests/monitoring/watch-postgres.sh

# Terminal 3 — k6 test
"/c/Program Files/k6/k6.exe" run perf-tests/scripts/tc02-load.js \
    --summary-export=perf-tests/results/tc02-$(date +%Y%m%d-%H%M).json
```

## Test case matrix

| ID   | Name               | VU      | Duration | Destructive? | Reset before? |
|------|--------------------|---------|----------|--------------|---------------|
| TC-01| Smoke              | 1       | 30 s     | No           | No            |
| TC-02| Load               | 20–100  | 7 min    | Yes          | **Yes**       |
| TC-03| Stress             | 50–800  | 10 min   | Yes          | **Yes**       |
| TC-04| Spike              | 300     | 90 s     | Yes          | **Yes**       |
| TC-05| Soak               | 30      | 2–24 h   | Yes          | **Yes**       |
| TC-06| Auth               | 20      | 2 min    | No           | No            |
| TC-07| Import/Export      | 5       | 5 min    | Side effects | No            |
| TC-08| DB pressure        | 20–50   | 3 min    | No           | No            |
| TC-09| Memory             | 10      | 30 min+  | Yes          | **Yes**       |
| TC-10| Queue backlog      | 10      | ≤ 50 it  | Files        | No            |
| TC-11| Failure/Recovery   | manual  | ~20 min  | **Fault inj**| **Yes**       |
| TC-12| Concurrent race    | 1000    | ≤ 2 min  | Yes          | **Yes**       |

## Environment overrides

All scripts honor these env vars (`k6 run -e KEY=value ...`):

| Var            | Default                                   | Purpose                        |
|----------------|-------------------------------------------|--------------------------------|
| `BASE_URL`     | `http://127.0.0.1:5001`                   | Kestrel direct URL             |
| `FORWARD_HOST` | `checkin.gianguyen.cloud`                 | Host header (AllowedHosts)     |
| `PERF_USER`    | `perftest@skcheckin.test`                 | Login user                     |
| `PERF_PASS`    | `PerfTest@2026`                           | Login password                 |
| `PERF_EVENT_ID`| `22222222-2222-2222-2222-222222222222`    | Perf event GUID                |
| `DURATION`     | (per test) `2h` / `30m`                   | Soak/memory total run time     |

## Interpreting results

**Pass criteria** (production-readiness targets):

- **TC-02 Load**: `p(95) < 500ms` for scan, `< 300ms` for stats, error rate `< 1%`.
- **TC-03 Stress**: must survive 200 VU without 5xx. 5xx at 800 VU is acceptable
  (the test goal is to *find* the breaking point, not avoid it).
- **TC-04 Spike**: recovery to baseline latency within 30s after spike ends.
- **TC-05 Soak**: no monotonic memory growth, no slow p95 creep, zero 5xx.
- **TC-12 Race**: exactly `RACE_GUESTS` (20) successful checkins; zero 5xx; zero
  duplicate `Checkins` rows (verified via SQL after run).

## Gotchas

- **Antiforgery + HTTPS**: local Kestrel is HTTP, but production config sets
  `Antiforgery.SecurePolicy = Always`. Every request in `lib/auth.js` and
  `lib/config.js` forwards `X-Forwarded-Proto: https` + the real `Host` header.
  Do **not** hit the service with plain curl / browser on localhost — it will 500.
- **Login rate limit**: 5/min/IP. We `login()` once in `setup()` and share the
  cookie across all VUs. Do not call login from the default function.
- **Single-user auth**: all VUs use the same test admin. We're measuring endpoint
  throughput, not per-user isolation. Concurrency limits on the user itself are
  covered separately by TC-12.
- **State between runs**: TC-02/03/04/05/09/12 all mutate `Checkins`. Always run
  `reset-checkins.sql` between runs or the "already checked in" 400s will skew
  your success-rate metric.
- **Cloudflare tunnel**: never run perf tests through `https://checkin.gianguyen.cloud`
  — tunnel adds 50-150ms of jitter and saturates the free tier. Always hit
  `127.0.0.1:5001` with the forwarded headers.
