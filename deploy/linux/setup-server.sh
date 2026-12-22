#!/usr/bin/env bash
# ──────────────────────────────────────────────────────────────────────────
# setup-server.sh — one-time setup of a Debian or Ubuntu host for Leash.
# Run as root, from an unpacked release bundle (deploy/publish-linux.sh):
#
#   ./deploy/linux/setup-server.sh <server name> [letsencrypt email]
#
# e.g. ./deploy/linux/setup-server.sh leash.example.com ops@example.com
#
# Safe to re-run: every step keeps what is already there. Never overwrites
# /etc/leash/api.env (the secrets) or /etc/leash-web/config.js.
#
#   1. Packages: nginx, PostgreSQL 18 (PGDG), certbot, ufw, ICU.
#   2. The `leash` system user and the folders.
#   3. PostgreSQL: localhost only, the `leash` role (no superuser) and its two
#      databases, leash and leash_register; connection logging on.
#   4. /etc/leash/api.env with a fresh auth secret and database password.
#   5. The API's systemd unit, journald kept 30 days.
#   6. nginx with a Let's Encrypt certificate; access logs without query
#      strings, kept 30 days.
#   7. The firewall: SSH, 80 and 443 only.
#   8. A nightly pg_dump of both databases, kept 35 days, on this disk.
#
# It does not deploy the app or load the database: install-release.sh and
# migrate.sh do (deploy/README.md, the Linux runbook).
# ──────────────────────────────────────────────────────────────────────────
set -euo pipefail

NAME="${1:?usage: setup-server.sh <server name> [letsencrypt email]}"
EMAIL="${2:-}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PG=18

[[ $EUID -eq 0 ]] || { echo "Run as root." >&2; exit 1; }
# In a subshell: /etc/os-release sets NAME, which would overwrite ours.
OS_ID=$(. /etc/os-release && echo "$ID")
[[ "$OS_ID" == debian || "$OS_ID" == ubuntu ]] || { echo "Debian or Ubuntu only (this is $OS_ID)." >&2; exit 1; }
step() { echo; echo "── $*"; }

# ── 1. Packages ──────────────────────────────────────────────────────────
step "Packages"
export DEBIAN_FRONTEND=noninteractive
apt-get update -qq
apt-get install -y -qq ca-certificates curl gnupg nginx certbot ufw postgresql-common openssl > /dev/null
if [[ ! -f /etc/apt/sources.list.d/pgdg.list && ! -f /etc/apt/sources.list.d/pgdg.sources ]]; then
  /usr/share/postgresql-common/pgdg/apt.postgresql.org.sh -y > /dev/null
fi
apt-get install -y -qq "postgresql-$PG" "postgresql-client-$PG" > /dev/null
# .NET needs ICU; its package name carries the version (libicu72, libicu74…).
ICU=$(apt-cache search --names-only '^libicu[0-9]+$' | awk '{print $1}' | sort -V | tail -1)
apt-get install -y -qq "$ICU" > /dev/null
echo "nginx $(nginx -v 2>&1 | sed 's|.*/||'), PostgreSQL $PG, $ICU"

# ── 2. User and folders ──────────────────────────────────────────────────
step "User and folders"
id leash &>/dev/null || useradd --system --home-dir /var/lib/leash --no-create-home --shell /usr/sbin/nologin leash
install -d -m 0755 -o root -g root /opt/leash /opt/leash/releases /var/www/letsencrypt
# The secrets: the API (group leash) may read them, nginx may not.
install -d -m 0750 -o root -g leash /etc/leash
# config.js is public (nginx serves it), so it lives outside /etc/leash.
install -d -m 0755 -o root -g root /etc/leash-web
install -d -m 0700 -o postgres -g postgres /var/backups/leash
echo "ok"

# ── 3. PostgreSQL ────────────────────────────────────────────────────────
step "PostgreSQL"
cat > "/etc/postgresql/$PG/main/conf.d/leash.conf" <<'EOF'
# Leash (deploy/linux/setup-server.sh). Not reachable from the internet;
# statements never logged (their parameters carry people's data);
# connections logged as evidence after a breach (deploy/README.md §7).
listen_addresses = 'localhost'
log_statement = 'none'
log_connections = on
log_disconnections = on
EOF
systemctl restart postgresql
# SQL goes in on stdin, so no password ever appears in a process list.
as_postgres() { su postgres -c "psql -X -q -t -A -v ON_ERROR_STOP=1"; }

DB_PASSWORD=""
if [[ ! -f /etc/leash/api.env ]]; then
  DB_PASSWORD=$(openssl rand -hex 24)
fi
if [[ -z $(echo "SELECT 1 FROM pg_roles WHERE rolname = 'leash';" | as_postgres) ]]; then
  [[ -n "$DB_PASSWORD" ]] || { echo "Role leash is missing but api.env exists: fix by hand." >&2; exit 1; }
  as_postgres <<EOF
CREATE ROLE leash LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '$DB_PASSWORD';
EOF
  echo "created role leash"
elif [[ -n "$DB_PASSWORD" ]]; then
  as_postgres <<EOF
ALTER ROLE leash PASSWORD '$DB_PASSWORD';
EOF
  echo "role leash exists; new password set for the new api.env"
fi
for db in leash leash_register; do
  if [[ -z $(echo "SELECT 1 FROM pg_database WHERE datname = '$db';" | as_postgres) ]]; then
    su postgres -c "createdb -O leash -E UTF8 -T template0 $db"
    echo "created database $db"
  fi
  # Only its owner may connect.
  echo "REVOKE CONNECT ON DATABASE $db FROM PUBLIC;" | as_postgres
done

# ── 4. Settings ──────────────────────────────────────────────────────────
step "Settings"
if [[ ! -f /etc/leash/api.env ]]; then
  SECRET=$(openssl rand -base64 48 | tr -d '\n')
  umask 027
  sed -e "s|<db password>|$DB_PASSWORD|g" \
      -e "s|<openssl rand -base64 48>|$SECRET|" \
      -e "s|<server name>|$NAME|g" \
      "$HERE/api.env.example" > /etc/leash/api.env
  umask 022
  chown root:leash /etc/leash/api.env
  chmod 0640 /etc/leash/api.env
  unset SECRET DB_PASSWORD
  echo "wrote /etc/leash/api.env (secrets generated; not printed)"
else
  echo "kept /etc/leash/api.env"
fi
if [[ ! -f /etc/leash-web/config.js ]]; then
  cat > /etc/leash-web/config.js <<'EOF'
// Leash runtime settings on this server (deploy/linux/setup-server.sh).
// The API is on this same origin behind nginx, so apiBaseUrl is "".
// stripePublishableKey: Stripe's pk_… key once Payments__Provider=stripe.
window.LEASH_CONFIG = {
  apiBaseUrl: "",
  stripePublishableKey: "",
};
EOF
  chmod 0644 /etc/leash-web/config.js
  echo "wrote /etc/leash-web/config.js"
else
  echo "kept /etc/leash-web/config.js"
fi

# ── 5. The API service, journald ─────────────────────────────────────────
step "Service"
install -m 0644 "$HERE/leash-api.service" /etc/systemd/system/leash-api.service
install -d /etc/systemd/journald.conf.d
cat > /etc/systemd/journald.conf.d/leash.conf <<'EOF'
# The API's console log lands here (deploy/README.md §7): 30 days.
[Journal]
MaxRetentionSec=30day
EOF
systemctl restart systemd-journald
systemctl daemon-reload
systemctl enable leash-api > /dev/null 2>&1
echo "leash-api enabled (starts once a release is installed)"

# ── 6. nginx and the certificate ─────────────────────────────────────────
step "nginx"
rm -f /etc/nginx/sites-enabled/default
SITE=/etc/nginx/sites-available/leash
if [[ ! -f "/etc/letsencrypt/live/$NAME/fullchain.pem" ]]; then
  # http only, for the certificate challenge.
  cat > "$SITE" <<EOF
server {
    listen 80;
    listen [::]:80;
    server_name $NAME;
    location /.well-known/acme-challenge/ { root /var/www/letsencrypt; }
    location / { return 503; }
}
EOF
  ln -sf "$SITE" /etc/nginx/sites-enabled/leash
  nginx -t -q && systemctl reload nginx
  if [[ -n "$EMAIL" ]]; then ACCOUNT=(--email "$EMAIL"); else ACCOUNT=(--register-unsafely-without-email); fi
  certbot certonly --webroot -w /var/www/letsencrypt -d "$NAME" \
    --non-interactive --agree-tos "${ACCOUNT[@]}"
fi
install -d /etc/letsencrypt/renewal-hooks/deploy
printf '#!/bin/sh\nsystemctl reload nginx\n' > /etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh
chmod 0755 /etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh
sed "s|SERVER_NAME|$NAME|g" "$HERE/nginx-leash.conf" > "$SITE"
ln -sf "$SITE" /etc/nginx/sites-enabled/leash
# Access logs: daily, 30 days (deploy/README.md §7).
sed -i -E 's/^(\s*)rotate [0-9]+/\1rotate 30/; s/^(\s*)weekly/\1daily/' /etc/logrotate.d/nginx
nginx -t -q && systemctl reload nginx
echo "https://$NAME"

# ── 7. Firewall ──────────────────────────────────────────────────────────
step "Firewall"
ufw allow OpenSSH > /dev/null
ufw allow 80/tcp > /dev/null
ufw allow 443/tcp > /dev/null
ufw --force enable > /dev/null
ufw status | sed -n '1,12p'

# ── 8. Nightly backup ────────────────────────────────────────────────────
step "Backup"
install -m 0755 "$HERE/backup-db.sh" /usr/local/sbin/leash-backup-db
cat > /etc/systemd/system/leash-backup.service <<'EOF'
[Unit]
Description=Leash database backup (pg_dump of leash and leash_register)
[Service]
Type=oneshot
User=postgres
ExecStart=/usr/local/sbin/leash-backup-db
EOF
cat > /etc/systemd/system/leash-backup.timer <<'EOF'
[Unit]
Description=Leash database backup, nightly
[Timer]
OnCalendar=*-*-* 02:30:00
Persistent=true
[Install]
WantedBy=timers.target
EOF
systemctl daemon-reload
systemctl enable --now leash-backup.timer > /dev/null 2>&1
echo "nightly at 02:30 to /var/backups/leash (35 days)"

echo
echo "✓ Server ready. Next: install-release.sh and migrate.sh (deploy/README.md)."
