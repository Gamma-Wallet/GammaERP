#!/bin/sh
# Gamma ERP backup (audit item 30): run by a person, never by the ERP itself.
#   docker compose exec erp /app/backup.sh
# The server's own scheduler (cron, a systemd timer) may call that same line if the operator wants backups on a timetable.
#
# Makes, in /data/backups:
#   gamma-erp-<UTC time>.dump      the database (pg_dump custom format; restore with pg_restore, see deploy/README.md)
#   gamma-erp-<UTC time>-files.tar the uploaded files (/data/files)
# keeps the newest BACKUP_KEEP of each (default 14), and, when BACKUP_REMOTE is set (an rclone remote and folder, e.g. offsite:my-bucket/gamma-erp,
# configured through RCLONE_CONFIG_OFFSITE_* settings), copies both there: a copy off this server, so losing the disk does not lose the books.
# The key ring (/data/keys) is not included: it seals the companies' bank, card and e-invoicing secrets, so it is copied by hand to a safe place
# (see deploy/README.md). Nothing here prints a password.
set -eu

CONNECTION="${ConnectionStrings__ErpOwner:-${ConnectionStrings__Erp:-}}"
if [ -z "$CONNECTION" ]; then
  echo "Set ConnectionStrings__Erp." >&2
  exit 1
fi

# The parts of the .NET connection string that pg_dump needs, passed as PG* settings (never on the command line).
value() { printf '%s' "$CONNECTION" | tr ';' '\n' | sed -n "s/^[[:space:]]*$1[[:space:]]*=//Ip" | head -n 1; }
export PGHOST="$(value Host)"
export PGPORT="$(value Port)"
export PGDATABASE="$(value Database)"
export PGUSER="$(value Username)"
export PGPASSWORD="$(value Password)"
[ -n "$PGPORT" ] || export PGPORT=5432

DIR="${BACKUP_DIR:-/data/backups}"
KEEP="${BACKUP_KEEP:-14}"
STAMP="$(date -u +%Y%m%d-%H%M%S)"
mkdir -p "$DIR"
umask 077

DUMP="$DIR/gamma-erp-$STAMP.dump"
FILES="$DIR/gamma-erp-$STAMP-files.tar"
echo "Backing up database $PGDATABASE on $PGHOST to $DUMP"
pg_dump --format=custom --no-owner --file="$DUMP.part"
mv "$DUMP.part" "$DUMP"
if [ -d /data/files ]; then
  tar -cf "$FILES.part" -C /data files
  mv "$FILES.part" "$FILES"
fi
unset PGPASSWORD

# Keep the newest $KEEP of each kind; older ones are removed from this server only (never from the off-site copy).
for pattern in 'gamma-erp-*[0-9].dump' 'gamma-erp-*-files.tar'; do
  # shellcheck disable=SC2012
  ls -1t "$DIR"/$pattern 2>/dev/null | tail -n +"$((KEEP + 1))" | while read -r old; do rm -f "$old"; done
done

if [ -n "${BACKUP_REMOTE:-}" ]; then
  echo "Copying to $BACKUP_REMOTE"
  rclone copy "$DUMP" "$BACKUP_REMOTE" --no-traverse
  [ -f "$FILES" ] && rclone copy "$FILES" "$BACKUP_REMOTE" --no-traverse
else
  echo "BACKUP_REMOTE is not set: the copy stays on this server's volume only. Set it to keep a copy elsewhere."
fi
echo "Backup done: $(basename "$DUMP")"
