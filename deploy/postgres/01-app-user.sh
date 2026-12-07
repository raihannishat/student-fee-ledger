#!/bin/sh
# Runs once, when the database volume is first created.
# The API connects as a normal role that owns its database (it can migrate its own schema),
# not as the PostgreSQL superuser.
set -eu
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres <<SQL
CREATE ROLE ${APP_DB_USER} LOGIN PASSWORD '${APP_DB_PASSWORD}' NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE DATABASE ${APP_DB_NAME} OWNER ${APP_DB_USER};
REVOKE ALL ON DATABASE ${APP_DB_NAME} FROM PUBLIC;
SQL
