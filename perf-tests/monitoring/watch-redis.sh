#!/usr/bin/env bash
# Monitor Redis during perf tests.
# Shows: ops/sec, connected clients, memory usage, hit/miss, pub/sub channels.
#
# Usage: ./watch-redis.sh [interval-seconds]

set -euo pipefail

INTERVAL="${1:-5}"
REDIS_CLI='redis-cli'
REDIS_PASS='Bf4#hN8kQ$mT2wX6'

TS=$(date +%Y%m%d-%H%M%S)
LOG_DIR="$(dirname "$0")/../results"
mkdir -p "$LOG_DIR"
LOG="$LOG_DIR/redis-$TS.log"

echo "Logging to: $LOG"

while true; do
    NOW=$(date '+%H:%M:%S')
    {
        echo "==== $NOW ===="
        $REDIS_CLI -a "$REDIS_PASS" --no-auth-warning INFO stats | grep -E 'instantaneous_ops_per_sec|total_commands_processed|rejected_connections|expired_keys'
        $REDIS_CLI -a "$REDIS_PASS" --no-auth-warning INFO clients | grep -E 'connected_clients|blocked_clients'
        $REDIS_CLI -a "$REDIS_PASS" --no-auth-warning INFO memory | grep -E 'used_memory_human|used_memory_peak_human|mem_fragmentation_ratio'
        $REDIS_CLI -a "$REDIS_PASS" --no-auth-warning INFO keyspace
        echo "--- pubsub channels ---"
        $REDIS_CLI -a "$REDIS_PASS" --no-auth-warning PUBSUB CHANNELS
    } | tee -a "$LOG"
    sleep "$INTERVAL"
done
