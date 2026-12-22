#!/usr/bin/env bash
# ──────────────────────────────────────────────────────────────────────────
# leash-backup-db — nightly pg_dump of the two Leash databases, run as the
# postgres user by leash-backup.timer (deploy/linux/setup-server.sh).
#
# Writes /var/backups/leash/<db>-<date>.dump (custom format, pg_restore) and
# deletes dumps older than 35 days (D14).
#
# ⚠ These dumps are on the same disk as the database. They cover a mistake,
#   not the loss of the server, and they are not encrypted. Before real
#   people's data: copy them off the server, encrypted, to EU storage
#   (deploy/README.md §6, EU hosting checklist).
#
# The register is dumped separately and must never be restored to an older
# point (deploy/README.md, "Restoring a backup").
# ──────────────────────────────────────────────────────────────────────────
set -euo pipefail
DIR=/var/backups/leash
STAMP=$(date -u +%Y-%m-%dT%H%MZ)
umask 077
for db in leash leash_register; do
  pg_dump -Fc -f "$DIR/$db-$STAMP.dump.part" "$db"
  mv "$DIR/$db-$STAMP.dump.part" "$DIR/$db-$STAMP.dump"
done
find "$DIR" -name '*.dump' -mtime +35 -delete
find "$DIR" -name '*.part' -mtime +1 -delete
