#!/bin/sh
# Runs once, when the database volume is first created.
# Creates the restricted role the API connects with; table privileges are granted by the migrate step.
set -eu

psql --set ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
     --set app_password="$APP_DB_PASSWORD" <<'SQL'
CREATE ROLE medgraph_app LOGIN PASSWORD :'app_password';
SQL
