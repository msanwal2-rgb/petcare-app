#!/usr/bin/env bash
# ──────────────────────────────────────────────────────────────────────────
# install-release.sh — put a release bundle live on the Linux host. Run as
# root, from the bundle's own unpacked folder:
#
#   tar -xzf leash-<stamp>.tar.gz -C /opt/leash/releases/ && \
#   /opt/leash/releases/leash-<stamp>/deploy/linux/install-release.sh [--migrate]
#
# 1. Refuses if db/changes has scripts this database has not had, unless
#    --migrate is given: then it applies them first. The API from a build
#    expects its migrations in place before it starts (deploy/README.md).
# 2. Points /opt/leash/current at this release and restarts the API.
# 3. Waits for /health. If the API does not come up within 60 seconds, points
#    /opt/leash/current back at the previous release and restarts that.
#    (A migration already applied stays applied; each one so far is additive.)
# 4. Keeps the five newest releases.
#
# Never touches /etc/leash/api.env or /etc/leash-web/config.js: the server's settings.
# ──────────────────────────────────────────────────────────────────────────
set -euo pipefail

RELEASE="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
MIGRATE="${1:-}"
CURRENT=/opt/leash/current

[[ $EUID -eq 0 ]] || { echo "Run as root." >&2; exit 1; }
[[ "$RELEASE" == /opt/leash/releases/* ]] || { echo "Unpack the bundle under /opt/leash/releases first (it is in $RELEASE)." >&2; exit 1; }
[[ -x "$RELEASE/api/Leash.Api" || -f "$RELEASE/api/Leash.Api" ]] || { echo "No api/Leash.Api in $RELEASE." >&2; exit 1; }

# Built on Windows, so the archive carries no execute bits.
chmod 0755 "$RELEASE/api/Leash.Api" "$RELEASE"/deploy/linux/*.sh
chown -R root:root "$RELEASE"
chmod -R a+rX "$RELEASE"

# ── 1. Migrations ────────────────────────────────────────────────────────
status=$("$RELEASE/deploy/linux/migrate.sh" status)
if grep -q "is empty" <<< "$status"; then
  echo "$status" >&2; exit 1
fi
pending=$(grep PENDING <<< "$status" || true)
if [[ -n "$pending" ]]; then
  if [[ "$MIGRATE" == "--migrate" ]]; then
    "$RELEASE/deploy/linux/migrate.sh" apply
  else
    echo "This database is missing:" >&2
    echo "$pending" >&2
    echo "Read deploy/README.md (Database), then re-run with --migrate." >&2
    exit 1
  fi
fi

# ── 2. Switch ────────────────────────────────────────────────────────────
previous=$(readlink -f "$CURRENT" 2>/dev/null || true)
switch_to() { ln -sfn "$1" "$CURRENT.new" && mv -T "$CURRENT.new" "$CURRENT"; }
switch_to "$RELEASE"
systemctl restart leash-api

# ── 3. Health ────────────────────────────────────────────────────────────
up=""
for _ in $(seq 1 30); do
  if curl -fsS --max-time 2 http://127.0.0.1:5000/health > /dev/null 2>&1; then up=1; break; fi
  sleep 2
done
if [[ -z "$up" ]]; then
  echo "The API did not come up. Its last words:" >&2
  journalctl -u leash-api -n 30 --no-pager >&2 || true
  if [[ -n "$previous" && "$previous" != "$RELEASE" && -d "$previous" ]]; then
    echo "Rolling back to $previous" >&2
    switch_to "$previous"
    systemctl restart leash-api
  fi
  exit 1
fi
echo "✓ $(basename "$RELEASE") is live"

# ── 4. Old releases ──────────────────────────────────────────────────────
ls -1dt /opt/leash/releases/*/ | tail -n +6 | while read -r old; do
  [[ "$(readlink -f "$old")" == "$(readlink -f "$CURRENT")" ]] || rm -rf "$old"
done
