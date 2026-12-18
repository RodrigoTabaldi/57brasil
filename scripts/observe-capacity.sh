#!/usr/bin/env bash
set -euo pipefail

# Read-only snapshot. Run on the deployment host while an authorized staging test runs.
# Container names can be overridden for a dedicated Compose project.
db="${CAPACITY_DB_CONTAINER:-brasil57-vps-db-1}"
replica="${CAPACITY_REPLICA_CONTAINER:-brasil57-vps-db-replica-1}"
redis="${CAPACITY_REDIS_CONTAINER:-brasil57-vps-redis-1}"
interval="${CAPACITY_INTERVAL_SECONDS:-10}"
[[ "$interval" =~ ^[0-9]+$ ]] && (( interval >= 5 )) || { echo 'Interval must be at least 5 seconds.' >&2; exit 1; }

while true; do
  date -u '+%Y-%m-%dT%H:%M:%SZ'
  uptime
  free -m
  docker stats --no-stream --format '{{.Name}} cpu={{.CPUPerc}} memory={{.MemUsage}}'
  docker exec "$db" psql -X -U brasil57 -d brasil57 -c "SELECT state, wait_event_type, count(*) FROM pg_stat_activity WHERE datname = current_database() GROUP BY state, wait_event_type ORDER BY count(*) DESC;" </dev/null
  docker exec "$db" psql -X -U brasil57 -d brasil57 -c "SELECT state, sync_state, write_lag, flush_lag, replay_lag FROM pg_stat_replication;" </dev/null
  docker exec "$replica" psql -X -U brasil57 -d brasil57 -c "SELECT status, now() - last_msg_receipt_time AS since_last_message, pg_last_wal_receive_lsn(), pg_last_wal_replay_lsn() FROM pg_stat_wal_receiver;" </dev/null
  docker exec "$redis" redis-cli INFO stats </dev/null | awk -F: '/^(keyspace_hits|keyspace_misses|evicted_keys|expired_keys):/ {gsub(/\r/, "", $2); print $1 "=" $2}'
  sleep "$interval"
done
