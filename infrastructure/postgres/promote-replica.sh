#!/bin/sh
# Execute inside the db-replica container only during a confirmed primary outage.
set -eu

if [ "$(psql -U postgres -tAc 'SELECT pg_is_in_recovery()' | tr -d '[:space:]')" != "t" ]; then
  echo "Instancia ja esta em modo leitura/escrita."
  exit 0
fi

psql -v ON_ERROR_STOP=1 -U postgres -tAc "SELECT pg_promote(wait => true);"
echo "Replica promovida para primaria."
