#!/bin/sh
# Replaces the database with a dump. Everything written after the dump is lost.
# Usage: CONFIRM_RESTORE=yes restore.sh <dump file>
set -eu

COMPOSE=${COMPOSE:-"docker compose -f docker-compose.yml -f docker-compose.prod.yml --env-file .env.production"}
file=${1:?usage: restore.sh <dump file>}
[ -s "$file" ] || { echo "No such backup: $file" >&2; exit 1; }
if [ "${CONFIRM_RESTORE:-}" != "yes" ]; then
  echo "This deletes the current database. Run again with CONFIRM_RESTORE=yes." >&2
  exit 1
fi

$COMPOSE exec -T db pg_restore --list < "$file" > /dev/null   # fail before touching anything
$COMPOSE stop web api
$COMPOSE exec -T db dropdb -U medgraph_owner --force --if-exists medgraph
$COMPOSE exec -T db createdb -U medgraph_owner medgraph
$COMPOSE exec -T db pg_restore -U medgraph_owner -d medgraph --exit-on-error < "$file"
# Applies newer migrations and the runtime role's privileges, then starts the application.
$COMPOSE up -d --wait
echo "Restored $file"
