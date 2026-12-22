#!/usr/bin/env bash
# ──────────────────────────────────────────────────────────────────────────
# publish-linux.sh — build a Leash release bundle for the Linux host, and
# optionally put it live there. Runs in Git Bash on the development PC (or
# any machine with the .NET 10 SDK and Node).
#
#   ./deploy/publish-linux.sh                          build deploy/out/leash-<stamp>.tar.gz
#   ./deploy/publish-linux.sh --deploy root@HOST       …then upload, unpack and install it
#   ./deploy/publish-linux.sh --deploy root@HOST --migrate
#                                                      …applying pending db/changes first
#   SSH_KEY=~/.ssh/key ./deploy/publish-linux.sh --deploy root@HOST
#
# The bundle:
#   api/            dotnet publish, linux-x64, self-contained (no .NET on the host),
#                   without appsettings.Development.json (it holds the dev key)
#   web/            web/dist, without config.js (the server keeps its own in
#                   /etc/leash/web) and web.config (IIS only)
#   db/             petapp.sql, changes/, reference/, devseed/*.sql
#   deploy/linux/   the server scripts, the nginx site and the systemd unit
#   RELEASE         the commit it was built from
#
# deploy/README.md ("Linux host") is the runbook.
# ──────────────────────────────────────────────────────────────────────────
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
TARGET=""; MIGRATE=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --deploy) TARGET="${2:?--deploy needs user@host}"; shift 2 ;;
    --migrate) MIGRATE="--migrate"; shift ;;
    *) echo "unknown option $1" >&2; exit 2 ;;
  esac
done

COMMIT=$(git -C "$ROOT" rev-parse --short HEAD)
DIRTY=$(git -C "$ROOT" status --porcelain -- API web db deploy | grep -v '^??' || true)
STAMP="$(date -u +%Y%m%d-%H%M)-$COMMIT"
NAME="leash-$STAMP"
OUT="$ROOT/deploy/out"
STAGE="$OUT/$NAME"
rm -rf "$STAGE"; mkdir -p "$STAGE"

echo "── web"
( cd "$ROOT/web" && { [[ -d node_modules ]] || npm ci; } && npm run build )
cp -r "$ROOT/web/dist" "$STAGE/web"
rm -f "$STAGE/web/config.js" "$STAGE/web/web.config"

echo "── api (linux-x64, self-contained)"
dotnet publish "$ROOT/API/src/Leash.Api/Leash.Api.csproj" -c Release -r linux-x64 --self-contained true \
  -p:DebugType=none -o "$STAGE/api" --nologo -v quiet
rm -f "$STAGE/api/appsettings.Development.json"
rm -rf "$STAGE/api/wwwroot"

echo "── db and scripts"
mkdir -p "$STAGE/db/devseed" "$STAGE/deploy"
cp "$ROOT/db/petapp.sql" "$STAGE/db/"
cp -r "$ROOT/db/changes" "$ROOT/db/reference" "$STAGE/db/"
cp "$ROOT"/db/devseed/*.sql "$STAGE/db/devseed/"
cp -r "$ROOT/deploy/linux" "$STAGE/deploy/"
{ echo "commit $COMMIT"; echo "built $(date -u +%Y-%m-%dT%H:%M:%SZ)"; [[ -z "$DIRTY" ]] || echo "with uncommitted changes"; } > "$STAGE/RELEASE"

# Line endings: the shell scripts must reach Linux with LF.
for f in "$STAGE"/deploy/linux/*.sh "$STAGE"/deploy/linux/*.service "$STAGE"/deploy/linux/*.conf "$STAGE"/deploy/linux/*.example; do
  sed -i 's/\r$//' "$f"
done

tar -czf "$OUT/$NAME.tar.gz" -C "$OUT" "$NAME"
rm -rf "$STAGE"
echo "✓ $OUT/$NAME.tar.gz"
[[ -z "$DIRTY" ]] || echo "  (built with uncommitted changes in API/, web/, db/ or deploy/)"

[[ -n "$TARGET" ]] || exit 0

echo "── deploying to $TARGET"
SSH_OPTS=(-o BatchMode=yes)
[[ -z "${SSH_KEY:-}" ]] || SSH_OPTS+=(-i "$SSH_KEY" -o IdentitiesOnly=yes)
scp "${SSH_OPTS[@]}" "$OUT/$NAME.tar.gz" "$TARGET:/tmp/$NAME.tar.gz"
ssh "${SSH_OPTS[@]}" "$TARGET" "set -e
  mkdir -p /opt/leash/releases
  tar -xzf /tmp/$NAME.tar.gz -C /opt/leash/releases/
  rm -f /tmp/$NAME.tar.gz
  /opt/leash/releases/$NAME/deploy/linux/install-release.sh $MIGRATE"
