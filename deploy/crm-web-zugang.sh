#!/usr/bin/env bash
# ==========================================================================
# CRM'e baudorf.de ilanlarını yönetme erişimi verir (çalışma alanı /web/immobilien).
#   sudo ./crm-web-zugang.sh
#
# - baudorf veritabanında kısıtlı rol baudorf_crm_web: yalnızca ilanlar, fotoğraf bağlantıları,
#   medya listesi, ilan türleri, blog, ekip, hizmetler, ana sayfa, hukuki metinler, sosyal medya, yönlendirmeler ve site ayarları.
#   Eski talep ve cayma tablolarına erişemez (formlar CRM gelen kutusuna gelir). Çerez onayları ve istatistik yalnızca okunur.
#   Müşteri hesaplarında yalnızca profil alanlarını okur ve gizli ilan onayını değiştirir (sütun bazında);
#   güvenlik alanlarını ve IP adreslerini göremez, hesap ekleyemez. Silme yalnızca kundenkonto_loeschen ile olur, personel hesaplarını reddeder.
# - Bağlantıyı ve R2 değerlerini /etc/baudorf/baudorf-crm.env'e ekler (değerler ekrana yazılmaz).
# - Tekrar çalıştırılırsa yalnızca izinleri günceller (yeni bölüm eklendiğinde gerekir).
# ==========================================================================
set -euo pipefail
ROLE=baudorf_crm_web; DB=baudorf; WEB=/etc/baudorf/baudorf.env; CRM=/etc/baudorf/baudorf-crm.env
psql_pg() { runuser -u postgres -- psql -v ON_ERROR_STOP=1 -qtA "$@"; }
wert() { grep -m1 "^$1=" "$WEB" | cut -d= -f2-; }

rechte() {
  psql_pg -d "$DB" --single-transaction <<SQL
GRANT CONNECT ON DATABASE "$DB" TO $ROLE;
GRANT USAGE ON SCHEMA public TO $ROLE;
GRANT SELECT, INSERT, UPDATE, DELETE ON "Properties", "PropertyMedia", "BlogPosts", "TeamMembers", "Leistungen", "HomeSectionItems" TO $ROLE;
GRANT SELECT, UPDATE ON "HomeSections" TO $ROLE;
GRANT SELECT, UPDATE ("Titel", "Overline", "BodyHtml", "UpdatedAt") ON "LegalPages" TO $ROLE;
GRANT SELECT, INSERT, DELETE, UPDATE ("Alt", "SizeBytes", "ContentType") ON "MediaAssets" TO $ROLE;
GRANT SELECT, INSERT, UPDATE, DELETE ON "LookupOptions", "SocialLinks" TO $ROLE;
GRANT SELECT, INSERT, DELETE, UPDATE ("VonPfad", "NachPfad", "Code", "IstAktiv", "Notiz") ON "Redirects" TO $ROLE;
GRANT SELECT, UPDATE ("Erledigt") ON "NotFoundHits" TO $ROLE;
GRANT SELECT, INSERT, UPDATE ("Value") ON "SiteSettings" TO $ROLE;
GRANT SELECT ("Id", "Referenz", "Aktion", "Kategorien", "Version", "CreatedAt") ON "ConsentLogs" TO $ROLE;
GRANT SELECT ("Id", "UserId", "Email", "CreatedAt") ON "LoginEvents" TO $ROLE;
GRANT SELECT ("Id", "UserId", "PropertyId", "Quelle", "CreatedAt") ON "WhatsAppClicks" TO $ROLE;
GRANT EXECUTE ON FUNCTION kundenkonto_loeschen(text) TO $ROLE;
GRANT SELECT ("Id", "AnzeigeName", "Firma", "Beruf", "Investorentyp", "Registrierungsgrund", "AgbAkzeptiertAm", "IstFreigegeben", "CreatedAt", "FreigegebenAm", "Email", "PhoneNumber") ON "AspNetUsers" TO $ROLE;
GRANT UPDATE ("IstFreigegeben", "FreigegebenAm") ON "AspNetUsers" TO $ROLE;
GRANT SELECT ("UserId", "RoleId") ON "AspNetUserRoles" TO $ROLE;
GRANT SELECT ("Id", "Name") ON "AspNetRoles" TO $ROLE;
GRANT SELECT ("Id", "PropertyId", "UserId", "CreatedAt") ON "PropertyViews" TO $ROLE;
SQL
}

if grep -q '^WEB_DB_CONNECTION=' "$CRM"; then rechte; echo "Zaten kurulu, izinler güncellendi."; exit 0; fi
if psql_pg -c "SELECT 1 FROM pg_roles WHERE rolname = '$ROLE'" | grep -q 1; then echo "Rol $ROLE zaten var, dokunulmadı."; exit 1; fi
for k in R2__AccountId R2__AccessKeyId R2__SecretAccessKey R2__Bucket Site__MedienUrl; do
  [[ -n "$(wert "$k" || true)" ]] || { echo "$WEB içinde $k yok."; exit 1; }
done

PASS="$(openssl rand -base64 48 | tr -d '/+=\n' | cut -c1-40)"
psql_pg <<SQL
CREATE ROLE $ROLE LOGIN PASSWORD '$PASS';
SQL
rechte

umask 077
cp -p "$CRM" "$CRM.bak-$(date -u +%Y%m%d%H%M)"
{
  printf '\n# baudorf.de (Arbeitsbereich /web): eigene DB-Rolle nur für Immobilien, öffentlicher Medien-Bucket\n'
  printf 'WEB_DB_CONNECTION=Host=localhost;Database=%s;Username=%s;Password=%s\n' "$DB" "$ROLE" "$PASS"
  printf 'WebR2__AccountId=%s\nWebR2__AccessKeyId=%s\nWebR2__SecretAccessKey=%s\nWebR2__Bucket=%s\nWeb__MedienUrl=%s\n' \
    "$(wert R2__AccountId)" "$(wert R2__AccessKeyId)" "$(wert R2__SecretAccessKey)" "$(wert R2__Bucket)" "$(wert Site__MedienUrl)"
} >> "$CRM"
echo "OK: rol $ROLE oluşturuldu, $CRM güncellendi. CRM yeniden başlatılmalı."
