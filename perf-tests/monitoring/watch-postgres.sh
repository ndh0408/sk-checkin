#!/usr/bin/env bash
# Monitor PostgreSQL activity during perf tests.
# Shows: active queries, connection count, lock waits, slowest running queries.
#
# Usage: ./watch-postgres.sh [interval-seconds]

set -euo pipefail

INTERVAL="${1:-5}"
PSQL="/c/Program Files/PostgreSQL/16/bin/psql.exe"
export PGPASSWORD='Q5H0Y8RkC4lrpHAoO6OooMEkUp3s0fwh'

TS=$(date +%Y%m%d-%H%M%S)
LOG_DIR="$(dirname "$0")/../results"
mkdir -p "$LOG_DIR"
LOG="$LOG_DIR/postgres-$TS.log"

echo "Logging to: $LOG"
echo "Press Ctrl+C to stop."

while true; do
    NOW=$(date '+%H:%M:%S')
    {
        echo "==== $NOW ===="
        "$PSQL" -h localhost -U postgres -d sk_checkin -c "
            SELECT state, count(*) FROM pg_stat_activity
             WHERE datname = 'sk_checkin'
             GROUP BY state ORDER BY 2 DESC;"
        "$PSQL" -h localhost -U postgres -d sk_checkin -c "
            SELECT pid, state, wait_event_type, wait_event,
                   EXTRACT(EPOCH FROM (NOW() - query_start))::int AS seconds,
                   LEFT(query, 120) AS query
              FROM pg_stat_activity
             WHERE datname = 'sk_checkin' AND state != 'idle'
             ORDER BY query_start ASC LIMIT 10;"
        "$PSQL" -h localhost -U postgres -d sk_checkin -c "
            SELECT count(*) AS lock_waits FROM pg_locks WHERE NOT granted;"
    } | tee -a "$LOG"
    sleep "$INTERVAL"
done
