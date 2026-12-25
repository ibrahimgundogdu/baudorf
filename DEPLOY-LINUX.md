# Deploy — Ubuntu 24.04 + PostgreSQL + Nginx + systemd

Hedef: **tek Linux VPS** (önerilen Hetzner Cloud, Almanya). Kestrel arkada (`127.0.0.1:5000`),
önünde **Nginx**, TLS **Let's Encrypt**. Veritabanı **PostgreSQL aynı sunucuda, sadece localhost**.
E-posta All-Inkl'de kalır — yayına alırken **yalnızca web'in `A` kaydı** değişir, **MX'e dokunulmaz**.

Dosyalar: `deploy/setup-server.sh` · `deploy/baudorf.service` · `deploy/nginx-baudorf.conf`
· `deploy/backup.sh` · `deploy/restore.sh` · `deploy/backup.env.example` · `deploy/baudorf-backup.{service,timer}`

> **Aralık 2026 olayı:** Eski Windows VPS'te SQL Server (1433) internete açıktı ve fidye yazılımıyla
> şifrelendi; yedek yoktu. Bu kurulumun üç kuralı bu yüzden **pazarlıksız**:
> 1. **Veritabanı internete açık değil** (PostgreSQL sadece `localhost`, ufw 5432'yi kapatır).
> 2. **Her gece sunucu DIŞINA, silinemez yedek** (restic → Storage Box snapshot'ları).
> 3. **Kimse canlı DB'ye kendi bilgisayarından doğrudan bağlanmaz.** Gerekirse SSH tüneli kullanılır (aşağıda).

---

## 1) Sunucu oluştur
- **console.hetzner.cloud** → Add Server → **Nürnberg/Falkenstein**, **Ubuntu 24.04**, **CX22** (2 vCPU / 4 GB)
- **SSH Key ekle** (şifre yerine anahtar — kaba kuvvet riskini kaldırır). Windows'ta anahtar yoksa:
  `ssh-keygen -t ed25519` → `C:\Users\<sen>\.ssh\id_ed25519.pub` içeriğini Hetzner'e yapıştır.
- Hetzner **Firewall**: sadece 22, 80, 443 gelen. (Sunucuda ufw de aynısını yapar — çift kat.)
- Bağlan: `ssh root@SUNUCU_IP`

## 2) Kurulum scripti
```bash
apt-get update -y && apt-get install -y git
git clone https://github.com/ibrahimgundogdu/baudorf.git /opt/baudorf-src
cd /opt/baudorf-src
sudo bash deploy/setup-server.sh baudorf.de
```
Script şunları yapar: .NET 10 runtime · **PostgreSQL** (`baudorf` DB + rolü, **rastgele 40 karakterlik şifre**)
· `appsettings.Production.json` (DB bağlantısı otomatik yazılır, `chmod 600`) · Nginx · systemd servisi
· **ufw aktif** (22/80/443) · **fail2ban** (SSH) · **otomatik güvenlik güncellemeleri**
· SSH anahtarı varsa **şifreli girişi kapatır** · **gece yedek timer'ı**.

## 3) Prod ayarlarını tamamla
`/var/www/baudorf/appsettings.Production.json` — DB bağlantısına **dokunma**, şunları doldur:
- `Seed:AdminPassword` → güçlü, **yeni** bir şifre (eskisi kullanılmasın)
- `Turnstile:SiteKey` / `SecretKey` → Cloudflare'de **yeni secret** üret (eskisi sızmış olabilir)
- `Email` → SMTP (All-Inkl), **yeni şifre**
- **Cloudflare R2 (zorunlu, yoksa uygulama başlamaz):** baudorf.de'nin **kendi** R2 hesabı/bucket'ı
  (Property Care'den ayrı). `R2:AccountId`, `R2:AccessKeyId`, `R2:SecretAccessKey`, `R2:Bucket`
  ve `Site:MedienUrl` (bucket'a bağlı public domain, ör. `https://medien.baudorf.de`).
  Token yetkisi: yalnızca bu bucket, "Object Read & Write".

### Eski yüklemeleri R2'ye taşıma (bir kez)
`wwwroot/uploads` sunucuda dururken:
```bash
cd /var/www/baudorf
sudo -u baudorf ASPNETCORE_ENVIRONMENT=Production dotnet Baudorf.Web.dll --uploads-nach-r2 --dry-run   # sadece rapor
sudo -u baudorf ASPNETCORE_ENVIRONMENT=Production dotnet Baudorf.Web.dll --uploads-nach-r2             # yükle + DB URL'lerini yaz
```
Tekrar çalıştırılabilir (R2'de aynı boyutta olan dosya atlanır, yazılmış URL'ler değişmez).
Önce dosyalar yüklenir; tek bir hata bile varsa DB'ye dokunulmaz. Kontrol sonrası
`wwwroot/uploads` silinebilir (yedek alınmış olsun).

## 4) Uygulamayı yükle (local — Windows)
```powershell
dotnet publish src/Baudorf.Web/Baudorf.Web.csproj -c Release -o publish
Remove-Item publish/appsettings.Development.json -ErrorAction SilentlyContinue   # secret sızıntısı!
Remove-Item publish/wwwroot/uploads/* -Recurse -Exclude .gitkeep -ErrorAction SilentlyContinue
scp -r publish/* root@SUNUCU_IP:/var/www/baudorf/
```
Medya artık R2'de. Eski `uploads` dosyaları sunucuda yoksa önce oraya kopyala, sonra
yukarıdaki `--uploads-nach-r2` komutunu çalıştır:
```powershell
scp -r src/Baudorf.Web/wwwroot/uploads/* root@SUNUCU_IP:/var/www/baudorf/wwwroot/uploads/
```
```bash
chown -R baudorf:baudorf /var/www/baudorf
systemctl restart baudorf
journalctl -u baudorf -n 50 --no-pager     # ilk açılış: migration + seed loglarını gör
curl -I http://127.0.0.1:5000              # 200/302 beklenir
```
**İlk açılışta** uygulama tabloları kendisi kurar ve seed eder: admin kullanıcısı, örnek ilanlar,
hukuki sayfalar, Leistungen, blog, ana sayfa bölümleri, Objektart listesi.

## 5) Yedekleme (ATLANMAZ — yayına almadan önce)
**Hedef:** Hetzner **Storage Box** (BX11, ~3–4 €/ay). Robot panelinde:
- **SSH/SFTP erişimini aç**, **otomatik snapshot'ları aç** (ör. günlük, 14 adet sakla).
  → Sunucu ele geçirilse bile saldırgan bu snapshot'ları silemez. Fidyeye karşı asıl koruma bu.

Sunucuda (root):
```bash
ssh-keygen -t ed25519 -f /root/.ssh/storagebox -N ""
# Anahtarı Storage Box'a yükle (port 23, şifresini Robot'tan al):
cat /root/.ssh/storagebox.pub | ssh -p 23 uXXXXX@uXXXXX.your-storagebox.de install-ssh-key
cat >> /root/.ssh/config <<'EOF'
Host storagebox
  HostName uXXXXX.your-storagebox.de
  User uXXXXX
  Port 23
  IdentityFile /root/.ssh/storagebox
EOF
nano /etc/baudorf/backup.env      # RESTIC_PASSWORD = openssl rand -base64 32
baudorf-backup                    # ilk yedek — "Yedek başarıyla tamamlandı" görmelisin
restic snapshots                  # (önce: set -a; . /etc/baudorf/backup.env; set +a)
systemctl list-timers baudorf-backup.timer   # her gece 03:15
```
> **`RESTIC_PASSWORD`'ı şifre yöneticisine kaydet.** Kaybolursa yedekler açılamaz.

**Geri yükleme testi (ayda bir önerilir):** `baudorf-restore` — en son yedeği geri yükler, onay ister.
Yeni bir sunucuya taşırken: `setup-server.sh` → `backup.env` + SSH anahtarı → `baudorf-restore`.

**Yedek çalışıyor mu?** `cat /var/backups/baudorf/.last-success` (son başarılı zaman) ·
`journalctl -u baudorf-backup -n 30`.

## 6) HTTPS
```bash
apt-get install -y certbot python3-certbot-nginx
certbot --nginx -d baudorf.de -d www.baudorf.de --redirect -m web@baudorf.de --agree-tos
```
Sonra `/etc/nginx/sites-available/baudorf` içinde `listen 443 ssl;` satırının altına (SEO kanonik):
```nginx
    if ($host = www.baudorf.de) { return 301 https://baudorf.de$request_uri; }
```
`nginx -t && systemctl reload nginx`. Yenileme otomatik (`certbot.timer`); test: `certbot renew --dry-run`.

## 7) DNS (en son — mail kesintisiz)
All-Inkl (KAS) → **sadece `A`** (ve `www`) kaydını yeni IP'ye çevir. **MX'e DOKUNMA.**

---

## Tekrar deploy (güncelleme)
```powershell
dotnet publish src/Baudorf.Web/Baudorf.Web.csproj -c Release -o publish
Remove-Item publish/appsettings.Development.json -ErrorAction SilentlyContinue
Remove-Item publish/wwwroot/uploads/* -Recurse -Exclude .gitkeep -ErrorAction SilentlyContinue
scp -r publish/* root@SUNUCU_IP:/var/www/baudorf/
ssh root@SUNUCU_IP "chown -R baudorf:baudorf /var/www/baudorf && systemctl restart baudorf"
```
> `uploads` her deploy'da boşaltılır ki sunucudaki gerçek medyanın üzerine yazılmasın.

## Canlı DB'ye erişim gerekirse (SSH tüneli — portu ASLA açma)
```powershell
ssh -L 5433:localhost:5432 root@SUNUCU_IP
# Başka bir pencerede: Host=localhost;Port=5433;Database=baudorf;Username=baudorf;Password=...
```
Tünel kapanınca erişim biter. 5432 internete hiçbir zaman açılmaz.

## Kod notları
- `Program.cs` **ForwardedHeaders** kullanır (Nginx arkasında HTTPS redirect döngüsü olmaz, gerçek IP loglanır).
- Data-protection anahtarları `/var/www/baudorf/keys` (restart'ta logout yok; yedeğe dahil).
- PostgreSQL `timestamptz` sadece UTC kabul eder → `ApplicationDbContext.SaveChanges` tüm
  `DateTimeOffset` değerlerini kaydetmeden önce UTC'ye çevirir.
- Arama `ILIKE` ile (büyük/küçük harf duyarsız), bkz. `Models/SearchPattern.cs`.
