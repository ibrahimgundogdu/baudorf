#!/usr/bin/env bash
# ==========================================================================
# Baudorf — gece yedeği. systemd timer'ı (baudorf-backup.timer) her gece çalıştırır.
# Elle:  sudo baudorf-backup
#
# Yedeklenen: PostgreSQL dump · wwwroot/uploads (medya) · data-protection keys
#             · appsettings.Production.json (restic deposu şifreli olduğu için güvenli)
# Hedef: /etc/baudorf/backup.env içindeki restic deposu (sunucu DIŞINDA olmalı).
# ==========================================================================
set -euo pipefail

APP_DIR="/var/www/baudorf"
DB_NAME="baudorf"
LOCAL_DIR="/var/backups/baudorf"
ENV_FILE="/etc/baudorf/backup.env"

log() { echo "[baudorf-backup] $*"; }

[ -f "$ENV_FILE" ] || { log "HATA: $ENV_FILE yok."; exit 1; }
set -a; . "$ENV_FILE"; set +a

mkdir -p "$LOCAL_DIR"; chmod 700 "$LOCAL_DIR"
STAMP="$(date -u +%Y%m%d-%H%M)"
DUMP="$LOCAL_DIR/db-$STAMP.dump"

# 1) Veritabanı dökümü (custom format: sıkıştırılmış, pg_restore ile seçici geri yükleme)
log "pg_dump → $DUMP"
runuser -u postgres -- pg_dump -Fc -d "$DB_NAME" > "$DUMP.part"
mv "$DUMP.part" "$DUMP"
chmod 600 "$DUMP"
# Döküm okunabilir mi? (bozuk dosyayı yedek sanmayalım)
pg_restore --list "$DUMP" > /dev/null
log "DB dökümü tamam ($(du -h "$DUMP" | cut -f1))."

# Yerelde son 3 günün dökümü kalsın (hızlı geri dönüş için; asıl yedek uzakta).
find "$LOCAL_DIR" -name 'db-*.dump' -mtime +3 -delete

# 2) Uzak, şifreli yedek
if [ -z "${RESTIC_REPOSITORY:-}" ] || [ -z "${RESTIC_PASSWORD:-}" ]; then
  log "HATA: RESTIC_REPOSITORY / RESTIC_PASSWORD boş — yedek SADECE bu sunucuda!"
  log "      Sunucu kaybolursa bu yedek de kaybolur. $ENV_FILE dosyasını doldur."
  exit 1
fi

restic cat config > /dev/null 2>&1 || { log "restic deposu ilk kez oluşturuluyor"; restic init; }

log "restic backup"
restic backup --host baudorf --tag baudorf \
  "$LOCAL_DIR" \
  "$APP_DIR/wwwroot/uploads" \
  "$APP_DIR/keys" \
  "$APP_DIR/appsettings.Production.json"

# 3) Saklama politikası: 14 gün + 8 hafta + 12 ay
restic forget --host baudorf --tag baudorf \
  --keep-daily 14 --keep-weekly 8 --keep-monthly 12 --prune

# 4) Haftada bir depo bütünlük kontrolü (Pazar)
if [ "$(date +%u)" = "7" ]; then
  log "restic check"
  restic check
fi

date -u +%FT%TZ > "$LOCAL_DIR/.last-success"
log "Yedek başarıyla tamamlandı."
