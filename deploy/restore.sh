#!/usr/bin/env bash
# ==========================================================================
# Baudorf — yedekten geri yükleme (restic).
#
#   sudo baudorf-restore            → en son yedek
#   sudo baudorf-restore 4f2a9c1e   → belirli snapshot (liste: restic snapshots)
#
# DİKKAT: Mevcut veritabanının ve medyanın ÜZERİNE yazar. Onay ister.
# Yeni/boş bir sunucuda: önce setup-server.sh, sonra backup.env, sonra bu script.
# ==========================================================================
set -euo pipefail

APP_DIR="/var/www/baudorf"
APP_USER="baudorf"
DB_NAME="baudorf"
DB_USER="baudorf"
ENV_FILE="/etc/baudorf/backup.env"
SNAP="${1:-latest}"

[ -f "$ENV_FILE" ] || { echo "HATA: $ENV_FILE yok."; exit 1; }
set -a; . "$ENV_FILE"; set +a

echo "Mevcut snapshot'lar:"
restic snapshots --host baudorf --tag baudorf
echo
read -r -p "Snapshot '$SNAP' geri yüklenecek; mevcut DB ve medyanın ÜZERİNE yazılacak. Devam? (evet/hayır) " ok
[ "$ok" = "evet" ] || { echo "İptal edildi."; exit 1; }

WORK="$(mktemp -d /var/tmp/baudorf-restore.XXXX)"
trap 'rm -rf "$WORK"' EXIT

echo "==> restic restore → $WORK"
restic restore "$SNAP" --host baudorf --tag baudorf --target "$WORK"

DUMP="$(ls -1 "$WORK"/var/backups/baudorf/db-*.dump | sort | tail -1)"
[ -f "$DUMP" ] || { echo "HATA: yedekte DB dökümü bulunamadı."; exit 1; }
echo "    Kullanılacak döküm: $(basename "$DUMP")"

echo "==> Uygulama durduruluyor"
systemctl stop baudorf

echo "==> Veritabanı geri yükleniyor"
# Not: Yeni sunucuda DB şifresi farklı olabilir; tablolar dökümden, sahiplik uygulama rolüne.
runuser -u postgres -- pg_restore --clean --if-exists --no-owner --role="$DB_USER" -d "$DB_NAME" "$DUMP"

echo "==> Medya ve anahtarlar geri yükleniyor"
mkdir -p "$APP_DIR/wwwroot/uploads" "$APP_DIR/keys"
cp -a "$WORK$APP_DIR/wwwroot/uploads/." "$APP_DIR/wwwroot/uploads/"
cp -a "$WORK$APP_DIR/keys/." "$APP_DIR/keys/"
echo "    (appsettings.Production.json yedekte: $WORK$APP_DIR/appsettings.Production.json"
echo "     — mevcut dosya EZİLMEDİ; gerekirse secret'ları oradan elle al.)"
cp "$WORK$APP_DIR/appsettings.Production.json" "/root/appsettings.Production.from-backup.json" 2>/dev/null && \
  chmod 600 /root/appsettings.Production.from-backup.json && \
  echo "     Kopyası: /root/appsettings.Production.from-backup.json"

chown -R "$APP_USER:$APP_USER" "$APP_DIR"

echo "==> Uygulama başlatılıyor"
systemctl start baudorf
sleep 3
systemctl --no-pager --lines=5 status baudorf || true
echo "Geri yükleme tamam."
