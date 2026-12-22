#!/usr/bin/env bash
# ==========================================================================
# Yeni uygulama veritabanı: kendi rolü + kendi DB'si (uygulamalar birbirinin verisine erişemez).
#   sudo ./create-app-db.sh <db-adı> <rol-adı>
#   örn: sudo ./create-app-db.sh baudorf-auth baudorf_auth
#
# - Rastgele şifre üretir, connection string'i /etc/baudorf/<db-adı>.env'e yazar (root, 600).
# - DB: UTF8, ICU de-DE sıralama, sahibi rol; PUBLIC erişimi kapalı.
# - Gece yedeği (baudorf-backup) sunucudaki tüm DB'leri otomatik alır.
# ==========================================================================
set -euo pipefail

DB="${1:?DB adı gerekli}"
ROLE="${2:?Rol adı gerekli}"
ENV_OUT="/etc/baudorf/$DB.env"

[[ "$DB" =~ ^[a-z][a-z0-9-]*$ ]]   || { echo "Geçersiz DB adı: $DB"; exit 1; }
[[ "$ROLE" =~ ^[a-z][a-z0-9_]*$ ]] || { echo "Geçersiz rol adı: $ROLE"; exit 1; }

psql_pg() { runuser -u postgres -- psql -v ON_ERROR_STOP=1 -qtA "$@"; }

if psql_pg -c "SELECT 1 FROM pg_roles WHERE rolname = '$ROLE'" | grep -q 1; then
  echo "Rol $ROLE zaten var — dokunulmadı."; exit 1
fi
if psql_pg -c "SELECT 1 FROM pg_database WHERE datname = '$DB'" | grep -q 1; then
  echo "DB $DB zaten var — dokunulmadı."; exit 1
fi

PASS="$(openssl rand -base64 48 | tr -d '/+=\n' | cut -c1-40)"
psql_pg -c "CREATE ROLE $ROLE LOGIN PASSWORD '$PASS'"
psql_pg -c "CREATE DATABASE \"$DB\" OWNER $ROLE TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER icu ICU_LOCALE 'de-DE' LOCALE 'C.UTF-8'"
psql_pg -c "REVOKE ALL ON DATABASE \"$DB\" FROM PUBLIC; GRANT CONNECT, TEMPORARY ON DATABASE \"$DB\" TO $ROLE;"
psql_pg -d "$DB" -c "REVOKE ALL ON SCHEMA public FROM PUBLIC; ALTER SCHEMA public OWNER TO $ROLE;"

install -d -m 750 /etc/baudorf
umask 077
printf '# %s PostgreSQL (angelegt %s)\nDB_CONNECTION=Host=localhost;Database=%s;Username=%s;Password=%s\n' \
  "$DB" "$(date -u +%F)" "$DB" "$ROLE" "$PASS" > "$ENV_OUT"
echo "OK: DB $DB, Rolle $ROLE, Verbindung in $ENV_OUT"
