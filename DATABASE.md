# DATABASE — sk-checkin

PostgreSQL 16 schema reference, migration strategy, backup/restore.

---

## Schema overview

8 tables (after cleanup of dead Templates/Export modules):

```
Users ──┐
        │
Events ─┼── EventUsers ── (n:n user×event with Role)
        │
        ├── Guests ────── Checkins
        │
        ├── Gates (vestigial — no admin UI, keep for schema compat)
        │
        ├── Devices (vestigial)
        │
        └── AuditLogs (append-only, not BaseEntity)
```

| Table | Rows (3k event) | Soft-delete | Audit |
|---|---|---|---|
| Users | ~10-20 | yes | yes |
| Events | 1-50 | yes | yes |
| Guests | 3000 | yes | yes |
| Checkins | 3000 | yes | yes |
| EventUsers | 10-50 | yes | yes |
| Gates | 0 (vestigial) | yes | yes |
| Devices | 0 (vestigial) | yes | yes |
| AuditLogs | grows (180d retention) | **no** (append-only) | n/a |

---

## Key constraints

- `Guests`: unique `(EventId, GuestCode)`, unique `(EventId, InvitationCode)`, unique `QrToken`
- `Guests`: **partial unique** `(EventId, SeatNumber) WHERE SeatNumber IS NOT NULL AND NOT IsDeleted`
- `Events`: unique `EventCode`
- `EventUsers`: unique `(EventId, UserId)`
- `Users`: unique `Username`, unique `Email`
- All `BaseEntity` tables have `xmin` as concurrency token (PostgreSQL system column)
- `AuditLogs`: `Timestamp` indexed for retention pruning + filtering

---

## Indexes (hot path)

```
Guests:
  IX_Guests_EventId
  IX_Guests_EventId_CheckinStatus          — stats + filter
  IX_Guests_CheckinTime                    — date range filter
  UX_Guests_EventId_SeatNumber (partial)   — seat uniqueness defense

Checkins:
  IX_Checkins_EventId_IsValid_ScannedAt    — recent checkins feed
  IX_Checkins_EventId_ScannedAt            — stats aggregation

Events:
  IX_Events_Status_EventDate               — "active events" query
  IX_Events_CreatedBy_EventDate            — QuanLy role filter

AuditLogs:
  IX_AuditLogs_Timestamp                   — retention cron + date filter
  IX_AuditLogs_EntityType_EntityId         — per-entity history
  IX_AuditLogs_UserId                      — per-user activity feed
```

---

## Migration strategy

**Auto-migrate on startup**: `Program.cs` calls `db.Database.Migrate()` at boot. Safe for small migrations, backed by concurrency retry.

**For risky migrations** (data loss, long-running ALTER, concurrent writes):
1. Deploy with `--no-migrate` flag first
2. Stop old service
3. Run migration manually: `dotnet ef database update --project src/SKCheckin.Infrastructure --startup-project src/SKCheckin.Web`
4. Start new service

**Creating a new migration**:
```powershell
$env:ConnectionStrings__DefaultConnection = 'Host=localhost;Port=5432;Database=sk_checkin;Username=postgres;Password=<pwd>'
dotnet ef migrations add <MigrationName> --project src/SKCheckin.Infrastructure --startup-project src/SKCheckin.Web
```

Always review the generated migration for:
- `DropTable` — never lose data accidentally
- `DropColumn` — check no active code reads it
- Default values on `AddColumn NOT NULL` — need a valid default or separate data-fill step

---

## Backup strategy

**Automatic**:
- Hourly `pg_dump` via Task Scheduler → `C:\backups\sk_checkin\*.sql.gz`
- Retention: 24 hourly + 7 daily + 4 weekly + 3 monthly (see `scripts\backup-db.ps1`)
- Weekly restore test: Sunday 03:00 (Task Scheduler `sk-checkin-backup-restore-test`)

**Manual (before deploy / risky operation)**:
```powershell
& C:\Projects\sk_checkin\scripts\backup-db.ps1
```

**Restore**: see [OPERATIONS.md §6](OPERATIONS.md#6-restore-from-backup)

---

## Performance tuning

Current Npgsql pool: `Maximum Pool Size=200;Minimum Pool Size=10;Connection Idle Lifetime=60` (set via NSSM env var).

For events > 3000 guests, consider:
```
Maximum Pool Size=300
Minimum Pool Size=20
Command Timeout=10
```

Command timeout is 10s by default. Long-running queries (bulk export, reports aggregation) opt in via `CommandTimeout(60)` per-command.

---

## Maintenance queries

### Guest count reconciliation
Event counters (`TotalGuestCount`, `TotalSlotCount`) are denormalized. Reconcile if drift suspected:

```sql
SELECT
    e."Id", e."EventName",
    e."TotalGuestCount" AS stored_guests,
    COUNT(g."Id") AS actual_guests,
    e."TotalSlotCount" AS stored_slots,
    COALESCE(SUM(g."SlotCount"), 0) AS actual_slots
FROM "Events" e
LEFT JOIN "Guests" g ON g."EventId" = e."Id" AND NOT g."IsDeleted"
WHERE NOT e."IsDeleted"
GROUP BY e."Id", e."EventName", e."TotalGuestCount", e."TotalSlotCount"
HAVING e."TotalGuestCount" != COUNT(g."Id")
    OR e."TotalSlotCount" != COALESCE(SUM(g."SlotCount"), 0);
```

Fix drift:
```sql
UPDATE "Events" e
   SET "TotalGuestCount" = sub.cnt,
       "TotalSlotCount"  = sub.slots
  FROM (
      SELECT "EventId", COUNT(*) AS cnt, SUM("SlotCount") AS slots
        FROM "Guests"
       WHERE NOT "IsDeleted"
       GROUP BY "EventId"
  ) sub
 WHERE e."Id" = sub."EventId";
```

### Checkin integrity
Find guests marked `CheckedIn` without a valid Checkin row (shouldn't happen but…):
```sql
SELECT g."Id", g."GuestCode", g."FullName", g."CheckinTime"
  FROM "Guests" g
 WHERE g."CheckinStatus" = 1  -- CheckedIn
   AND NOT EXISTS (
       SELECT 1 FROM "Checkins" c
        WHERE c."GuestId" = g."Id" AND c."IsValid" = true AND NOT c."IsDeleted"
   );
```

### Soft-delete audit
Items soft-deleted in the last 24h:
```sql
SELECT 'Event' AS type, "Id", "EventName" AS name, "DeletedAt", "DeletedBy"
  FROM "Events" WHERE "IsDeleted" AND "DeletedAt" > NOW() - INTERVAL '24 hours'
UNION ALL
SELECT 'Guest', "Id", "FullName", "DeletedAt", "DeletedBy"
  FROM "Guests" WHERE "IsDeleted" AND "DeletedAt" > NOW() - INTERVAL '24 hours'
ORDER BY "DeletedAt" DESC;
```

### Audit log size
```sql
SELECT
    COUNT(*) AS total,
    MIN("Timestamp") AS oldest,
    MAX("Timestamp") AS newest,
    pg_size_pretty(pg_total_relation_size('"AuditLogs"')) AS disk_size
FROM "AuditLogs";
```

Retention cron (`AuditCleanupService`) deletes rows older than 180 days every 6 hours.

---

## Disaster recovery tiers

| Scenario | Recovery | RTO | RPO |
|---|---|---|---|
| Service crash | `Start-Service sk-checkin` | 30s | 0 |
| DB data corruption | Restore latest backup | 5-10 min | < 1h |
| Disk failure | Restore backup to fresh disk, replay WAL if available | 30-60 min | < 1h |
| Whole server lost | Provision new server, restore backup, update DNS | 2-4 hours | < 1h |
| Backup also lost | Seed from test data, event data is lost | n/a | total |

**RPO goal**: 1 hour (matches backup cadence).
**RTO goal**: 10 min for DB, 30 min for whole service.

To improve:
- Replicate backups off-site (S3, another host)
- Hot standby Postgres (`pg_basebackup` + `primary_conninfo` → streaming replication)
- Multi-region Cloudflare routing (requires app changes for read replicas)
