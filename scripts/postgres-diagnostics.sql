-- Run with psql against the intended database. Read-only; contains no query text or row data.
\set ON_ERROR_STOP on
BEGIN READ ONLY;

SELECT current_database() AS database, version() AS postgres_version,
       pg_is_in_recovery() AS is_replica;

SELECT name, setting, unit FROM pg_settings
WHERE name IN ('max_connections', 'shared_buffers', 'effective_cache_size',
               'work_mem', 'maintenance_work_mem', 'wal_level', 'max_wal_senders');

SELECT state, count(*) AS connections FROM pg_stat_activity
WHERE datname = current_database() GROUP BY state ORDER BY connections DESC;

SELECT relname, n_live_tup, n_dead_tup, last_autoanalyze, last_autovacuum
FROM pg_stat_user_tables ORDER BY n_live_tup DESC LIMIT 30;

SELECT relname, indexrelname, idx_scan, pg_size_pretty(pg_relation_size(indexrelid)) AS size
FROM pg_stat_user_indexes ORDER BY pg_relation_size(indexrelid) DESC LIMIT 50;

SELECT application_name, state, sync_state, write_lag, flush_lag, replay_lag
FROM pg_stat_replication;

SELECT slot_name, slot_type, active, restart_lsn, wal_status
FROM pg_replication_slots;

SELECT status, last_msg_send_time, last_msg_receipt_time, latest_end_time
FROM pg_stat_wal_receiver;

SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" DESC LIMIT 10;
COMMIT;
