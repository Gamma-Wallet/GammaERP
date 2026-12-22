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
# Runtime login (ERP_APP_USER + ERP_APP_PASSWORD): the API connects with a login that owns no table, so it cannot change, drop or unprotect
# a table; the owner's connection above is used only for the steps before this line. Every start grants the tables new migrations added.
if [ -n "${ERP_APP_USER:-}" ]; then
  if [ -z "${ERP_APP_PASSWORD:-}" ]; then
    echo "Set ERP_APP_PASSWORD together with ERP_APP_USER." >&2
    exit 1
  fi
  RUNTIME_FILE=$(umask 077 && mktemp)
  dotnet /app/Gamma.Erp.Api.dll runtime-login --connection-file "$RUNTIME_FILE" || { rm -f "$RUNTIME_FILE"; exit 1; }
  RUNTIME_CONNECTION=$(cat "$RUNTIME_FILE")
  rm -f "$RUNTIME_FILE"
  # Migrations from the ERP (MCP apply_migrations) still run as the owner: only then does the API keep the owner's connection.
  if [ "${MCP_MIGRATIONS:-false}" = "true" ]; then
    export ConnectionStrings__ErpOwner="$ConnectionStrings__Erp"
  fi
  export ConnectionStrings__Erp="$RUNTIME_CONNECTION"
  unset ERP_APP_PASSWORD RUNTIME_CONNECTION
fi
exec dotnet /app/Gamma.Erp.Api.dll
