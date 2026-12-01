#!/bin/sh
# Writes a compressed database dump. Usage: backup.sh [directory]
# COMPOSE overrides the compose command, for example for a differently named project.
set -eu

COMPOSE=${COMPOSE:-"docker compose -f docker-compose.yml -f docker-compose.prod.yml --env-file .env.production"}
directory=${1:-backups}
mkdir -p "$directory"
umask 077
file="$directory/medgraph-$(date -u +%Y%m%dT%H%M%SZ).dump"

# Written under a temporary name so that a failed dump is never mistaken for a backup.
$COMPOSE exec -T db pg_dump -U medgraph_owner -d medgraph --format=custom > "$file.partial"
# A dump that cannot be listed cannot be restored.
$COMPOSE exec -T db pg_restore --list < "$file.partial" > /dev/null
mv "$file.partial" "$file"
echo "$file"
