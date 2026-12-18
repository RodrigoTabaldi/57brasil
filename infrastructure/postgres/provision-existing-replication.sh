#!/bin/sh
# Execute inside the primary container, after a verified backup, for an existing volume.
set -eu
: "${POSTGRES_REPLICATION_PASSWORD:?Configure POSTGRES_REPLICATION_PASSWORD}"
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'SQL'
\getenv replication_password POSTGRES_REPLICATION_PASSWORD
SELECT format('CREATE ROLE replicator WITH REPLICATION LOGIN PASSWORD %L', :'replication_password')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'replicator')
\gexec
SQL
rule='host replication replicator samenet scram-sha-256'
if ! grep -Fqx "$rule" "$PGDATA/pg_hba.conf"; then
  printf '\n%s\n' "$rule" >> "$PGDATA/pg_hba.conf"
fi
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" -c 'SELECT pg_reload_conf()'
