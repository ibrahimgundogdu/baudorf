using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Baudorf.Crm.Data;
using Baudorf.Shared.Storage;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services.App;

public static class AppEreignisse
{
    public const string Geoeffnet = "geoeffnet";
    public const string Angemeldet = "angemeldet";
    public const string Freigeschaltet = "freigeschaltet";
    public const string FalscherCode = "falscher_code";
    public const string Aktualisiert = "aktualisiert";
    public const string Gesperrt = "gesperrt";
    public const string Abgemeldet = "abgemeldet";
    public const string Entfernt = "entfernt";
    public const string CodeErstellt = "code_erstellt";
    public const string Einstellung = "einstellung";

    public static bool Warnung(string art) => art is FalscherCode or Gesperrt;

    public static string Icon(string art) => art switch
    {
        Geoeffnet => "i-arrow-up-right", Angemeldet or CodeErstellt => "i-key", Freigeschaltet => "i-check", FalscherCode => "i-alert",
        Aktualisiert => "i-download", Gesperrt => "i-lock", Abgemeldet => "i-logout", Entfernt => "i-trash", _ => "i-sliders",
    };

    public static string Text(AppEreignis e) => e.Art switch
    {
        Geoeffnet => Sprache.T("App geöffnet"),
        Angemeldet => Sprache.T("Mit Baudorf ID angemeldet"),
        Freigeschaltet => Sprache.T("Telefon freigeschaltet"),
        FalscherCode => Sprache.T("Falscher Code"),
        Aktualisiert => Sprache.TF("Auf Version {0} aktualisiert", TelefonDienst.Kurz(e.Version)),
        Gesperrt => Sprache.T("Telefon gesperrt"),
        Abgemeldet => Sprache.T("Telefon abgemeldet"),
        Entfernt => Sprache.T("Telefon aus der Liste entfernt"),
        CodeErstellt => Sprache.T("Code erstellt"),
        _ => Sprache.T("Einstellung der App geändert"),
    };
}

/// <summary>Dateien der App: eigener Ordner im privaten R2-Bucket, in der Entwicklung auf der Platte.</summary>
public sealed record AppAblage(IDateiSpeicher Speicher);

/// <summary>Bremst das Durchprobieren von Codes und das Laden der App, je Anschluss und insgesamt.</summary>
public sealed class AppBremse : IDisposable
{
    private static readonly TimeSpan Fenster = TimeSpan.FromMinutes(10);
    private readonly PartitionedRateLimiter<string> _codes = Grenze(10), _laden = Grenze(20);
    private readonly FixedWindowRateLimiter _alleCodes = new(new() { PermitLimit = 200, Window = Fenster });

    private static PartitionedRateLimiter<string> Grenze(int anzahl) =>
        PartitionedRateLimiter.Create<string, string>(k => RateLimitPartition.GetFixedWindowLimiter(k, _ => new() { PermitLimit = anzahl, Window = Fenster }));

    public bool Code(IPAddress? ip) => _codes.AttemptAcquire(Anschluss(ip)).IsAcquired && _alleCodes.AttemptAcquire().IsAcquired;
    public bool Laden(IPAddress? ip) => _laden.AttemptAcquire(Anschluss(ip)).IsAcquired;

    // Bei IPv6 gehört einem Anschluss ein ganzes /64-Netz.
    private static string Anschluss(IPAddress? ip)
    {
        if (ip is null) return "";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.AddressFamily == AddressFamily.InterNetworkV6 ? Convert.ToHexString(ip.GetAddressBytes(), 0, 8) : ip.ToString();
    }

    public void Dispose() { _codes.Dispose(); _laden.Dispose(); _alleCodes.Dispose(); }
}

/// <summary>Telefone freischalten, prüfen und sperren, dazu die Versionen der App.</summary>
public class TelefonDienst(CrmDbContext db, AppAblage ablage)
{
    public const int GueltigMinuten = 10;
    public const int TageAufbewahren = 90;

    // ------------------------------------------------------------------ Codes

    /// <summary>Neuer Code für eine Person. Ein früherer, noch offener Code dieser Person gilt danach nicht mehr.</summary>
    public async Task<(AppCode Eintrag, string Code)> CodeErstellenAsync(Benutzer person, string von)
    {
        var jetzt = Zeit.Jetzt;
        var vorbei = jetzt.AddSeconds(-1); // Die Datenbank rundet auf ganze Sekunden.
        await db.AppCodes.Where(c => c.Email == person.Email && c.BenutztAm == null && c.GueltigBis > jetzt).ExecuteUpdateAsync(s => s.SetProperty(c => c.GueltigBis, vorbei));
        string code;
        do code = RandomNumberGenerator.GetInt32(100_000_000).ToString("D8");
        while (await db.AppCodes.AnyAsync(c => c.CodeHash == Hash(code)));
        var eintrag = new AppCode { CodeHash = Hash(code), Email = person.Email, Name = person.Name, ErstelltAm = jetzt, ErstelltVon = Kuerzen(von, 100), GueltigBis = jetzt.AddMinutes(GueltigMinuten) };
        db.AppCodes.Add(eintrag);
        db.AppEreignisse.Add(new() { Zeitpunkt = jetzt, Art = AppEreignisse.CodeErstellt, Email = person.Email, Name = person.Name, Von = Kuerzen(von, 100) });
        await db.SaveChangesAsync();
        return (eintrag, code);
    }

    /// <summary>Code gegen einen Schlüssel für dieses Telefon tauschen. Fehlertext, wenn der Code nicht gilt.</summary>
    /// <param name="vorher">Schlüssel eines gesperrten Telefons, das neu freigeschaltet wird: es behält seine Zeile.</param>
    public async Task<(string? Schluessel, string? Name, string? Fehler)> FreischaltenAsync(string code, string? vorher, string modell, string android, string version, int versionCode)
    {
        var (jetzt, hash) = (Zeit.Jetzt, Hash(code));
        var c = await db.AppCodes.AsNoTracking().FirstOrDefaultAsync(x => x.CodeHash == hash);
        if (c is null || c.BenutztAm is not null || c.GueltigBis <= jetzt)
        {
            db.AppEreignisse.Add(new() { Zeitpunkt = jetzt, Art = AppEreignisse.FalscherCode, Modell = modell, Version = version });
            await db.SaveChangesAsync();
            return (null, null, c is null ? "Dieser Code stimmt nicht. Bitte noch einmal prüfen."
                : c.BenutztAm is not null ? "Dieser Code wurde schon benutzt. Bitte einen neuen anfordern." : "Dieser Code ist abgelaufen. Bitte einen neuen anfordern.");
        }

        await using var tx = await db.Database.BeginTransactionAsync();
        // Zwei Telefone zur selben Zeit: nur eines bekommt den Code.
        if (await db.AppCodes.Where(x => x.Id == c.Id && x.BenutztAm == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.BenutztAm, jetzt)) == 0)
            return (null, null, "Dieser Code wurde schon benutzt. Bitte einen neuen anfordern.");

        var schluessel = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var alt = vorher is null ? null : Hash(vorher);
        var t = alt is null ? null : await db.AppTelefone.FirstOrDefaultAsync(x => x.SchluesselHash == alt);
        if (t is null) db.AppTelefone.Add(t = new());
        else await db.AppGeraete.Where(g => g.TelefonId == t.Id).ExecuteDeleteAsync();
        (t.Email, t.Name, t.SchluesselHash, t.Modell, t.Android, t.Version, t.VersionCode) = (c.Email, c.Name, Hash(schluessel), modell, android, version, versionCode);
        (t.Gesperrt, t.Abgemeldet, t.Wartend, t.Mitteilungen) = (false, false, 0, null);
        (t.FreigeschaltetAm, t.FreigeschaltetVon, t.GesehenAm) = (jetzt, c.ErstelltVon, jetzt);
        await db.SaveChangesAsync();
        await db.AppCodes.Where(x => x.Id == c.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.TelefonId, t.Id));
        db.AppEreignisse.Add(Ereignis(AppEreignisse.Freigeschaltet, t));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return (schluessel, t.Name, null);
    }

    // ------------------------------------------------------------------ Telefone

    public Task<AppTelefon?> FindenAsync(string schluessel, CancellationToken ct)
    {
        var hash = Hash(schluessel);
        return db.AppTelefone.AsNoTracking().FirstOrDefaultAsync(t => t.SchluesselHash == hash, ct);
    }

    public static AppEreignis Ereignis(string art, AppTelefon t, string? von = null) => new()
    {
        Zeitpunkt = Zeit.Jetzt, Art = art, Email = t.Email, Name = t.Name, Von = von is null ? null : Kuerzen(von, 100),
        TelefonId = t.Id, Modell = t.Modell, Version = t.Version,
    };

    /// <summary>Sperren: ab sofort keine Daten und keine Benachrichtigungen mehr.</summary>
    public async Task SperrenAsync(AppTelefon t, string von)
    {
        if (t.Gesperrt) return;
        t.Gesperrt = true;
        await BeendenAsync(t, AppEreignisse.Gesperrt, von);
    }

    /// <summary>Abmelden: das Telefon bleibt freigeschaltet, die Person meldet sich neu mit Baudorf ID an.</summary>
    public async Task AbmeldenAsync(AppTelefon t, string von)
    {
        if (t.Gesperrt || t.Abgemeldet) return;
        t.Abgemeldet = true;
        await BeendenAsync(t, AppEreignisse.Abgemeldet, von);
    }

    private async Task BeendenAsync(AppTelefon t, string art, string von)
    {
        db.AppEreignisse.Add(Ereignis(art, t, von));
        await db.SaveChangesAsync();
        await db.AppGeraete.Where(g => g.TelefonId == t.Id).ExecuteDeleteAsync();
    }

    /// <summary>Nur gesperrte Telefone. Ihr Schlüssel ist danach unbekannt und gilt weiterhin nicht.</summary>
    public async Task EntfernenAsync(AppTelefon t, string von)
    {
        var e = Ereignis(AppEreignisse.Entfernt, t, von);
        e.TelefonId = null;
        db.AppEreignisse.Add(e);
        db.AppTelefone.Remove(t);
        await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ Versionen und Einstellungen

    public Task<AppVersion?> NeuesteAsync(CancellationToken ct = default) => db.AppVersionen.AsNoTracking().OrderByDescending(v => v.Code).FirstOrDefaultAsync(ct);

    public async Task<AppEinstellung> EinstellungAsync(CancellationToken ct = default) =>
        await db.AppEinstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new() { Id = 1, Anbieten = true };

    public async Task EinstellenAsync(Action<AppEinstellung> aendern, string von)
    {
        var e = await db.AppEinstellungen.FirstOrDefaultAsync();
        if (e is null) db.AppEinstellungen.Add(e = new() { Id = 1, Anbieten = true });
        aendern(e);
        if (!db.ChangeTracker.HasChanges()) return;
        db.AppEreignisse.Add(new() { Zeitpunkt = Zeit.Jetzt, Art = AppEreignisse.Einstellung, Name = Kuerzen(von, 100), Von = Kuerzen(von, 100) });
        await db.SaveChangesAsync();
    }

    public Task<GespeicherteDatei?> OeffnenAsync(AppVersion v, CancellationToken ct) => ablage.Speicher.OeffnenAsync(v.Datei, ct);

    /// <summary>Neue Version ablegen und eintragen. Eine Nummer, die es schon gibt, bleibt unverändert.</summary>
    public async Task<AppVersion> VeroeffentlichenAsync(Stream apk, int code, string name, string[] neuDe, string[] neuEn)
    {
        if (code <= 0 || neuDe.Length == 0 || neuDe.Length != neuEn.Length || !Version.TryParse(name, out _)) throw new ArgumentException("Nummer, Name oder Neuerungen (Deutsch und Englisch, gleich viele Punkte) fehlen.");
        if (await NeuesteAsync() is { } letzte && letzte.Code >= code) throw new InvalidOperationException($"Version {letzte.Name} ({letzte.Code}) ist schon veröffentlicht. Die neue Nummer muss größer sein.");
        var v = new AppVersion
        {
            Code = code, Name = name, Datei = $"baudorf-crm-{name}.apk", Groesse = apk.Length, Sha256 = Convert.ToHexString(await SHA256.HashDataAsync(apk)).ToLowerInvariant(),
            NeuDe = string.Join('\n', neuDe), NeuEn = string.Join('\n', neuEn), VeroeffentlichtAm = Zeit.Jetzt,
        };
        apk.Position = 0;
        await ablage.Speicher.SpeichernAsync(apk, v.Datei, ApkTyp);
        db.AppVersionen.Add(v);
        await db.SaveChangesAsync();
        return v;
    }

    /// <summary>Alte Einträge löschen. Läuft einmal in der Stunde mit.</summary>
    public async Task AufraeumenAsync(CancellationToken ct)
    {
        var (tag, alt) = (Zeit.Jetzt.AddDays(-1), Zeit.Jetzt.AddDays(-TageAufbewahren));
        await db.AppCodes.Where(c => c.GueltigBis < tag).ExecuteDeleteAsync(ct);
        await db.AppEreignisse.Where(e => e.Zeitpunkt < alt).ExecuteDeleteAsync(ct);
    }

    // ------------------------------------------------------------------ Kleinigkeiten

    public const string ApkTyp = "application/vnd.android.package-archive";

    public static string[] Neuerungen(AppVersion v) => (Sprache.IstEn ? v.NeuEn : v.NeuDe).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>"1.5.0" wird "1.5", "1.5.1" bleibt.</summary>
    public static string Kurz(string? version) => string.IsNullOrEmpty(version) ? "–" : version.EndsWith(".0", StringComparison.Ordinal) && version.Count(c => c == '.') == 2 ? version[..^2] : version;

    public static string Mb(long bytes) => Math.Max(1, Math.Round(bytes / 1024d / 1024d)).ToString("0", Fmt.De) + " MB";

    public static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    /// <summary>Angaben eines Telefons: nur druckbare Zeichen, begrenzte Länge.</summary>
    public static string Sauber(string? s, int max, string sonst = "") =>
        Kuerzen(new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(), max) is { Length: > 0 } t ? t : sonst;

    private static string Kuerzen(string s, int max) => s.Length > max ? s[..max] : s;
}
