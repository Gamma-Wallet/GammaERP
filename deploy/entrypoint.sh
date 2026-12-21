#!/bin/sh
# Brings the business schema to the image's migrations (unless MIGRATE_ON_START=false), checks the database against the code, then starts the API.
# The API migrates its own sign-in tables itself. The connection string comes from the host, never from the image.
set -e
if [ -z "$ConnectionStrings__Erp" ]; then
  echo "Set ConnectionStrings__Erp." >&2
  exit 1
fi
if [ "${MIGRATE_ON_START:-true}" = "true" ]; then
  /app/migrate --connection "$ConnectionStrings__Erp"
fi
# Schema check: anything the code needs and the database lacks stops the start here, with the list, instead of failing on the first screen.
# SCHEMA_REPAIR=true: back the database up to /data/backups (pg_dump), add only what is missing (never change or drop), check again.
# Then the statistics are refreshed (ANALYZE).
# A server that leaves the migrations to the ERP (MIGRATE_ON_START=false, MCP_MIGRATIONS=true) starts even when the check fails: the API then answers
# only the administrator's database tools until apply_migrations has run.
if [ "${MIGRATE_ON_START:-true}" != "true" ] && [ "${MCP_MIGRATIONS:-false}" = "true" ]; then
  LIMITED_START=true
fi
if [ "${SCHEMA_CHECK_ON_START:-true}" = "true" ]; then
  if [ "${SCHEMA_REPAIR:-false}" = "true" ]; then
    dotnet /app/Gamma.Erp.Api.dll schema-check --repair --backup-dir /data/backups || [ "${LIMITED_START:-false}" = "true" ] || exit 1
  else
    dotnet /app/Gamma.Erp.Api.dll schema-check || [ "${LIMITED_START:-false}" = "true" ] || exit 1
  fi
fi
exec dotnet /app/Gamma.Erp.Api.dll
