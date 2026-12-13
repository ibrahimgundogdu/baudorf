#!/usr/bin/env bash
# ==========================================================================
# Baudorf — Ubuntu 24.04 sunucu kurulumu (root ile bir kez çalıştır)
#
#   sudo bash deploy/setup-server.sh baudorf.de
#
# Kurar: .NET 10 runtime · PostgreSQL (sadece localhost) · Nginx · systemd servisi
#        ufw güvenlik duvarı (aktif) · fail2ban · otomatik güvenlik güncellemeleri
#        restic + gece yedeği (systemd timer)
#
# Tekrar çalıştırılabilir (idempotent): var olan DB şifresi / ayar dosyası EZİLMEZ.
# ==========================================================================
set -euo pipefail

DOMAIN="${1:-_}"
APP_DIR="/var/www/baudorf"
APP_USER="baudorf"
DB_NAME="baudorf"
DB_USER="baudorf"
PROD_SETTINGS="$APP_DIR/appsettings.Production.json"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

[ "$(id -u)" -eq 0 ] || { echo "HATA: root ile çalıştır (sudo)."; exit 1; }

echo "==> 1/9  Sistem paketleri"
export DEBIAN_FRONTEND=noninteractive
apt-get update -y
apt-get install -y nginx curl ca-certificates ufw fail2ban unattended-upgrades \
                   postgresql postgresql-contrib restic openssl

echo "==> 2/9  Otomatik güvenlik güncellemeleri"
dpkg-reconfigure -f noninteractive unattended-upgrades
cat > /etc/apt/apt.conf.d/20auto-upgrades <<'EOF'
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
EOF

echo "==> 3/9  .NET 10 ASP.NET Core runtime"
if ! /usr/local/bin/dotnet --list-runtimes 2>/dev/null | grep -q "Microsoft.AspNetCore.App 10\."; then
  curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
  bash /tmp/dotnet-install.sh --channel 10.0 --runtime aspnetcore --install-dir /usr/share/dotnet
  ln -sf /usr/share/dotnet/dotnet /usr/local/bin/dotnet
fi
/usr/local/bin/dotnet --list-runtimes | grep "AspNetCore.App 10" || { echo "HATA: .NET 10 runtime kurulamadı"; exit 1; }

echo "==> 4/9  Uygulama kullanıcısı + klasörler"
id -u "$APP_USER" >/dev/null 2>&1 || useradd -r -s /usr/sbin/nologin "$APP_USER"
mkdir -p "$APP_DIR" "$APP_DIR/keys" "$APP_DIR/wwwroot/uploads"

echo "==> 5/9  PostgreSQL (yalnızca localhost — internete AÇIK DEĞİL)"
# Ubuntu'nun varsayılanı listen_addresses='localhost'. Yine de açıkça garanti altına al:
PG_CONF="$(ls /etc/postgresql/*/main/postgresql.conf | head -1)"
if grep -qE "^\s*listen_addresses" "$PG_CONF"; then
  sed -i -E "s|^\s*listen_addresses\s*=.*|listen_addresses = 'localhost'|" "$PG_CONF"
else
  echo "listen_addresses = 'localhost'" >> "$PG_CONF"
fi
systemctl enable --now postgresql
systemctl restart postgresql

if [ -f "$PROD_SETTINGS" ]; then
  echo "    $PROD_SETTINGS zaten var — DB şifresine dokunulmuyor."
else
  DB_PASS="$(openssl rand -base64 33 | tr -dc 'A-Za-z0-9' | head -c 40)"
  if sudo -u postgres psql -tAc "SELECT 1 FROM pg_roles WHERE rolname='$DB_USER'" | grep -q 1; then
    sudo -u postgres psql -c "ALTER ROLE $DB_USER WITH LOGIN PASSWORD '$DB_PASS';"
  else
    sudo -u postgres psql -c "CREATE ROLE $DB_USER WITH LOGIN PASSWORD '$DB_PASS';"
  fi
  sudo -u postgres psql -tAc "SELECT 1 FROM pg_database WHERE datname='$DB_NAME'" | grep -q 1 \
    || sudo -u postgres psql -c "CREATE DATABASE $DB_NAME OWNER $DB_USER ENCODING 'UTF8' TEMPLATE template0;"

  # Prod ayar dosyası: DB bağlantısı otomatik; diğer secret'lar elle doldurulacak.
  cat > "$PROD_SETTINGS" <<EOF
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=$DB_NAME;Username=$DB_USER;Password=$DB_PASS"
  },
  "Seed": {
    "AdminEmail": "andrea.krueger@baudorf.de",
    "AdminPassword": "DOLDUR-guclu-bir-sifre"
  },
  "Site": { "BaseUrl": "https://$DOMAIN" },
  "Turnstile": { "SiteKey": "", "SecretKey": "" },
  "Email": {}
}
EOF
  echo "    DB oluşturuldu, bağlantı $PROD_SETTINGS içine yazıldı (şifre sadece bu dosyada)."
fi

chown -R "$APP_USER:$APP_USER" "$APP_DIR"
chmod 600 "$PROD_SETTINGS"

echo "==> 6/9  systemd servisi"
cp "$SCRIPT_DIR/baudorf.service" /etc/systemd/system/baudorf.service
systemctl daemon-reload
systemctl enable baudorf

echo "==> 7/9  Nginx reverse proxy"
sed "s/__DOMAIN__/${DOMAIN}/g" "$SCRIPT_DIR/nginx-baudorf.conf" > /etc/nginx/sites-available/baudorf
ln -sf /etc/nginx/sites-available/baudorf /etc/nginx/sites-enabled/baudorf
rm -f /etc/nginx/sites-enabled/default
nginx -t
systemctl reload nginx

echo "==> 8/9  Güvenlik duvarı (AKTİF) + fail2ban"
# Sadece SSH + web. PostgreSQL (5432) ve Kestrel (5000) dışarıdan erişilemez.
ufw default deny incoming
ufw default allow outgoing
ufw allow 22/tcp
ufw allow 80/tcp
ufw allow 443/tcp
ufw --force enable
cat > /etc/fail2ban/jail.d/sshd.local <<'EOF'
[sshd]
enabled  = true
maxretry = 5
findtime = 10m
bantime  = 1h
EOF
systemctl enable --now fail2ban
systemctl restart fail2ban

# SSH anahtarı tanımlıysa şifreyle girişi kapat (kaba kuvvet riskini sıfırlar).
# Anahtar yoksa dokunma — kendini dışarıda bırakma.
if [ -s /root/.ssh/authorized_keys ]; then
  cat > /etc/ssh/sshd_config.d/10-baudorf-hardening.conf <<'EOF'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin prohibit-password
EOF
  systemctl reload ssh || systemctl reload sshd || true
  echo "    SSH: şifreyle giriş kapatıldı (sadece anahtar)."
else
  echo "    UYARI: /root/.ssh/authorized_keys yok — SSH şifre girişi açık kaldı. SSH anahtarı ekleyip scripti tekrar çalıştır."
fi

echo "==> 9/9  Gece yedeği (restic + systemd timer)"
install -m 750 "$SCRIPT_DIR/backup.sh"  /usr/local/bin/baudorf-backup
install -m 750 "$SCRIPT_DIR/restore.sh" /usr/local/bin/baudorf-restore
mkdir -p /etc/baudorf /var/backups/baudorf
chmod 700 /etc/baudorf /var/backups/baudorf
[ -f /etc/baudorf/backup.env ] || install -m 600 "$SCRIPT_DIR/backup.env.example" /etc/baudorf/backup.env
cp "$SCRIPT_DIR/baudorf-backup.service" /etc/systemd/system/
cp "$SCRIPT_DIR/baudorf-backup.timer"   /etc/systemd/system/
systemctl daemon-reload
systemctl enable --now baudorf-backup.timer

cat <<EOF

==========================================================================
 Kurulum tamam. Sıradaki adımlar (ayrıntı: DEPLOY-LINUX.md):

 1) $PROD_SETTINGS içinde DOLDUR:
      Seed:AdminPassword · Turnstile · Email (SMTP)
    (DB bağlantısı otomatik yazıldı — dokunma.)

 2) Yedek hedefini ayarla:  /etc/baudorf/backup.env
    Sonra test et:          baudorf-backup

 3) Yayın dosyalarını yükle (local'den) → servisi başlat:
      chown -R $APP_USER:$APP_USER $APP_DIR && systemctl restart baudorf

 4) HTTPS:  apt-get install -y certbot python3-certbot-nginx
            certbot --nginx -d $DOMAIN -d www.$DOMAIN
==========================================================================
EOF
