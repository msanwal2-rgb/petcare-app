#!/usr/bin/env bash
# ──────────────────────────────────────────────────────────────────────────
# migrate.sh — the Leash database on the Linux host. Run as root from an
# unpacked release bundle; connects as the `leash` role with the connection
# string in /etc/leash/api.env (the password never reaches the command line).
#
#   ./deploy/linux/migrate.sh status        which db/changes are applied, which pending
#   ./deploy/linux/migrate.sh apply         apply the pending ones, in order
#   ./deploy/linux/migrate.sh init          load an EMPTY database: the schema
#                                           (petapp.sql, which already holds every
#                                           change) and the reference data
#   ./deploy/linux/migrate.sh init --demo   the same, plus the demo accounts and
#                                           data (db/devseed). Review servers ONLY,
#                                           never a database with real people in it.
#
# Each change script records itself in schema_version and refuses to run
# twice, so `apply` is safe to repeat. Read deploy/README.md ("Database")
# before applying one on a large database: some build indexes.
# ──────────────────────────────────────────────────────────────────────────
set -euo pipefail

CMD="${1:-status}"
DEMO="${2:-}"
DB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../db" && pwd)"
ENV_FILE="${LEASH_ENV_FILE:-/etc/leash/api.env}"

# ConnectionStrings__Default=Host=…;Port=…;Database=…;Username=…;Password=…
# Read, never sourced: the ';' would end the shell assignment.
conn=$(grep -E '^ConnectionStrings__Default=' "$ENV_FILE" | head -1 | cut -d= -f2-)
[[ -n "$conn" ]] || { echo "No ConnectionStrings__Default in $ENV_FILE" >&2; exit 1; }
part() { tr ';' '\n' <<< "$conn" | grep -i "^$1=" | head -1 | cut -d= -f2-; }
export PGHOST="$(part Host)" PGPORT="$(part Port)" PGDATABASE="$(part Database)" PGUSER="$(part Username)"
export PGPASSWORD="$(part Password)"
export PGPORT="${PGPORT:-5432}"
# The SQL files are UTF-8 (009 holds non-ASCII text).
export PGCLIENTENCODING=UTF8

q() { psql -X -q -t -A -v ON_ERROR_STOP=1 -c "$1"; }
run() { echo "→ $(basename "$1")"; psql -X -q -v ON_ERROR_STOP=1 -f "$1" > /dev/null; }

has_schema() { [[ -n $(q "SELECT 1 FROM information_schema.tables WHERE table_name = 'schema_version'") ]]; }
applied() { [[ -n $(q "SELECT 1 FROM schema_version WHERE script = '$1'") ]]; }

pending() {
  for f in "$DB_DIR"/changes/[0-9][0-9][0-9]_*.sql; do
    applied "$(basename "$f" .sql)" || echo "$f"
  done
}

case "$CMD" in
  status)
    has_schema || { echo "$PGDATABASE is empty: run 'migrate.sh init' (or 'init --demo')."; exit 0; }
    echo "Database $PGDATABASE on $PGHOST, as $PGUSER"
    for f in "$DB_DIR"/changes/[0-9][0-9][0-9]_*.sql; do
      name=$(basename "$f" .sql)
      if applied "$name"; then echo "  ✓ $name"; else echo "  · $name   PENDING"; fi
    done
    ;;
  apply)
    has_schema || { echo "$PGDATABASE is empty: run 'migrate.sh init' first." >&2; exit 1; }
    todo=$(pending)
    [[ -n "$todo" ]] || { echo "Nothing pending."; exit 0; }
    for f in $todo; do run "$f"; done
    echo "✓ applied"
    ;;
  init)
    has_schema && { echo "$PGDATABASE already has a schema; init loads an empty database only." >&2; exit 1; }
    run "$DB_DIR/petapp.sql"
    for f in "$DB_DIR"/reference/*.sql; do run "$f"; done
    if [[ "$DEMO" == "--demo" ]]; then
      for f in "$DB_DIR"/devseed/*.sql; do run "$f"; done
      echo "✓ loaded, with the demo accounts (password leashdemo123)"
    else
      echo "✓ loaded, without demo data"
    fi
    ;;
  *)
    echo "usage: migrate.sh status | apply | init [--demo]" >&2; exit 2 ;;
esac
