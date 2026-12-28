using Baudorf.Crm.Services.Protokollierung;
using System.Security.Claims;
using System.Text.Json;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Push;
using Baudorf.Shared.Eingang;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Baudorf.Crm.Services;

/// <summary>Nimmt Formulare der Websites an und ordnet sie einem Kontakt zu.</summary>
public class EingangService(CrmDbContext db, PushDienst push, ILogger<EingangService> logger)
{
    /// <summary>Verfasser der automatischen Einträge im Aktivitätsfeed.</summary>
    public const string Verfasser = "Website";

    /// <summary>Property-Care-Formulare betreffen Kundenhäuser: nur für den Kreis, der auch /care sieht.</summary>
    public IQueryable<Eingang> Sichtbar(ClaimsPrincipal u) =>
        u.DarfCare() ? db.Eingaenge : db.Eingaenge.Where(e => e.Quelle != EingangQuellen.Care);

    /// <summary>Status ändern: wer sich zuerst kümmert, wird zuständig. Speichern muss der Aufrufer.</summary>
    public static void StatusSetzen(Eingang e, string status, string ich)
    {
        e.Status = status;
        var fertig = status == EingangStatus.Erledigt;
        e.ErledigtAm = fertig ? Zeit.Jetzt : null;
        e.ErledigtVon = fertig ? ich : null;
        if (status != EingangStatus.Neu) e.Zustaendig ??= ich;
    }

    public static string ArtTon(string art) => art switch
    {
        EingangArten.Widerruf => "red",
        EingangArten.Objektanfrage => "gold",
        EingangArten.Registrierung or EingangArten.Zugangsanfrage => "violet",
        EingangArten.Anfrage => "blue",
        _ => "gray",
    };

    public static string StatusTon(string status) => status switch { EingangStatus.Neu => "amber", EingangStatus.Erledigt => "green", _ => "blue" };

    public static string AntwortBetreff(Eingang e) => "Re: " + (e.Betreff ?? e.Art) + (e.Quelle == EingangQuellen.Care ? "" : " · Baudorf Immobilien");

    /// <summary>Nummer für tel:-Links, null ohne Ziffern.</summary>
    public static string? Waehlbar(string? nummer)
    {
        var z = new string((nummer ?? "").Replace("(0)", "").Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
        return z.Any(char.IsAsciiDigit) ? z : null;
    }

    /// <summary>Nummer für wa.me, nur bei deutschen Mobilnummern.</summary>
    public static string? WhatsApp(string? nummer) => IstMobil(nummer ?? "") ? "49" + Ziffern(nummer)[1..] : null;

    /// <summary>null = in Ordnung, sonst Grund der Ablehnung.</summary>
    public static string? Pruefen(EingangDaten d)
    {
        if (d.Schluessel == Guid.Empty) return "Schluessel fehlt";
        if (!EingangArten.Alle.Contains(d.Art)) return "Art unbekannt";
        if (Kurz(d.Name, 1) is null && Kurz(d.Vorname, 1) is null && Kurz(d.Nachname, 1) is null && Kurz(d.Email, 1) is null) return "Name und E-Mail fehlen";
        if (d.Felder.Count > 40) return "zu viele Felder";
        return null;
    }

    /// <summary>Legt das Formular genau einmal an (gleicher Schlüssel = derselbe Eingang).</summary>
    public async Task<int> AnnehmenAsync(EingangDaten d, string quelle, CancellationToken ct = default)
    {
        if (await VorhandenAsync(d.Schluessel, ct) is int schon) return schon;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var (vorname, nachname) = Namen(d);
            var email = Kurz(d.Email, 400);
            var telefon = Kurz(d.Telefon, 100);
            var name = Kurz($"{vorname} {nachname}", 300) ?? email!;

            var kontakt = await FindenAsync(email, telefon, nachname, ct);
            var neu = kontakt is null;
            kontakt ??= await AnlegenAsync(d, quelle, vorname, nachname, email, telefon, ct);

            // Der Feed am Kontakt ist für alle CRM-Rollen sichtbar: Texte aus Kundenhäusern bleiben im Eingang.
            var aktivitaet = new Aktivitaet
            {
                Typ = AktivitaetTypen.Notiz, KontaktId = kontakt.Id, ErstelltVon = Verfasser, ErstelltAm = Ortszeit.Lokal(d.ErstelltAm),
                Titel = $"{d.Art} über {quelle}",
                Beschreibung = quelle == EingangQuellen.Care ? null : Kurz(d.Nachricht, 8000),
            };
            db.Aktivitaeten.Add(aktivitaet);
            var tag = DateOnly.FromDateTime(aktivitaet.ErstelltAm.Value);
            if (kontakt.LetzterKontaktAm is null || kontakt.LetzterKontaktAm < tag) kontakt.LetzterKontaktAm = tag;
            await db.SaveChangesAsync(ct);

            var e = new Eingang
            {
                Schluessel = d.Schluessel, Quelle = quelle, Art = d.Art, Name = name, Firma = Kurz(d.Firma, 300), Email = email, Telefon = telefon,
                Anschrift = Kurz(string.Join(", ", new[] { d.Strasse, $"{d.Plz} {d.Ort}" }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim())), 500),
                Betreff = Kurz(d.Betreff, 300), Nachricht = Kurz(d.Nachricht, 8000),
                Felder = JsonSerializer.Serialize(d.Felder.Where(f => !string.IsNullOrWhiteSpace(f.Wert)).Select(f => new EingangFeld(Kurz(f.Name, 80) ?? "", Kurz(f.Wert, 2000)!)), JsonSerializerOptions.Web),
                Link = Uri.TryCreate(d.Link, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? Kurz(u.ToString(), 500) : null,
                Sprache = d.Sprache == "en" ? "en" : "de",
                DatenschutzAm = d.DatenschutzAm is DateTime ds ? Ortszeit.Lokal(ds) : null,
                KontaktId = kontakt.Id, KontaktNeu = neu, AktivitaetId = aktivitaet.Id,
                ErstelltAm = Ortszeit.Lokal(d.ErstelltAm), EmpfangenAm = Zeit.Jetzt,
            };
            db.Eingaenge.Add(e);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            logger.LogInformation("Eingang {Id}: {Art} von {Quelle}, Kontakt {KontaktId} ({Neu}).", e.Id, e.Art, quelle, kontakt.Id, neu ? "neu" : "vorhanden");
            await push.AnfrageAsync(e);
            return e.Id;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UQ_Eingang_Schluessel" })
        {
            // Zwei gleichzeitige Zustellungen desselben Formulars: die erste gilt.
            db.ChangeTracker.Clear();
            return await VorhandenAsync(d.Schluessel, ct) ?? throw new InvalidOperationException("Eingang nicht gefunden.", ex);
        }
    }

    private Task<int?> VorhandenAsync(Guid schluessel, CancellationToken ct) =>
        db.Eingaenge.Where(e => e.Schluessel == schluessel).Select(e => (int?)e.Id).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Zuerst die E-Mail-Adresse, bei mehreren Treffern der mit demselben Nachnamen. Die Telefonnummer
    /// zählt nur zusammen mit dem Nachnamen, weil sich Familien und Büros einen Anschluss teilen.
    /// Bestehende Kontaktdaten werden nie durch ein Formular geändert.
    /// </summary>
    private async Task<Kontakt?> FindenAsync(string? email, string? telefon, string? nachname, CancellationToken ct)
    {
        var aktiv = db.Kontakte.Where(k => !k.Archiviert);
        if (email is not null)
        {
            var klein = email.ToLowerInvariant();
            var treffer = await aktiv.Where(k => k.Kommunikation.Any(c => c.Kanal == Kanaele.EMail && c.Wert.ToLower() == klein))
                .OrderBy(k => k.Kontaktart == Kontaktarten.Unternehmen).ThenBy(k => k.Id).Take(20).ToListAsync(ct);
            if (treffer.Count > 0)
                return treffer.FirstOrDefault(k => string.Equals(k.Nachname, nachname, StringComparison.OrdinalIgnoreCase)) ?? treffer[0];
        }
        var nummer = Ziffern(telefon);
        if (nummer.Length < 6 || nachname is null) return null;
        var name = nachname.ToLowerInvariant();
        var gleich = await aktiv.Include(k => k.Kommunikation).Where(k => k.Nachname != null && k.Nachname.ToLower() == name)
            .OrderBy(k => k.Id).Take(200).ToListAsync(ct);
        return gleich.FirstOrDefault(k => k.Kommunikation.Any(c => c.Kanal is Kanaele.Telefon or Kanaele.Mobil && Ziffern(c.Wert) == nummer));
    }

    private async Task<Kontakt> AnlegenAsync(EingangDaten d, string quelle, string? vorname, string? nachname, string? email, string? telefon, CancellationToken ct)
    {
        var quellenName = "Website " + quelle;
        var jetzt = Zeit.Jetzt;
        var k = new Kontakt
        {
            Kontaktart = Kontaktarten.Person,
            Vorname = Kurz(vorname, 150),
            Nachname = Kurz(nachname, 150) ?? (vorname is null ? Kurz(email, 150) : null),
            QuelleId = await db.Quellen.Where(q => q.Name == quellenName).Select(q => (int?)q.Id).FirstOrDefaultAsync(ct),
            ErstelltAm = jetzt,
        };
        if (email is not null) k.Kommunikation.Add(new Kommunikation { Kanal = Kanaele.EMail, Wert = email, IstPrimaer = true });
        if (telefon is not null)
            k.Kommunikation.Add(new Kommunikation { Kanal = IstMobil(telefon) ? Kanaele.Mobil : Kanaele.Telefon, Wert = telefon, IstPrimaer = true });
        // Nur eine Anschrift der Person selbst. Der Ort einer Immobilie steht in den Feldern.
        if (Kurz(d.Strasse, 300) is not null || Kurz(d.Plz, 10) is not null)
            k.Adressen.Add(new Adresse { Adressart = "Privat", IstPrimaer = true, Strasse = Kurz(d.Strasse, 300), Plz = Kurz(d.Plz, 10), Ort = Kurz(d.Ort, 150) });
        db.Kontakte.Add(k);
        await db.SaveChangesAsync(ct);
        db.Verlauf.Add(new Verlauf { Entitaet = "Kontakt", EntitaetId = k.Id, Zeitpunkt = jetzt, Benutzer = Verfasser, Aktion = "Kontakt angelegt" });
        return k;
    }

    /// <summary>
    /// Spam oder Löschwunsch: Eingang samt Feed-Eintrag löschen. Den Kontakt nur dann mit, wenn ihn genau
    /// dieses Formular angelegt hat und sonst nichts an ihm hängt. Rückgabe: ob der Kontakt gelöscht wurde.
    /// </summary>
    public async Task<bool> LoeschenAsync(Eingang e, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (id, kontaktId, aktivitaetId, neu) = (e.Id, e.KontaktId, e.AktivitaetId, e.KontaktNeu);
        await db.Eingaenge.Where(x => x.Id == id).ProtokolliertAsync(db, q => q.ExecuteDeleteAsync(ct), ct);
        if (aktivitaetId is int a) await db.Aktivitaeten.Where(x => x.Id == a).ProtokolliertAsync(db, q => q.ExecuteDeleteAsync(ct), ct, spurlos: true);

        var kontaktWeg = false;
        if (neu && kontaktId is int k)
        {
            var benutzt = await db.Kontakte.AnyAsync(x => x.Id == k && (x.GeaendertAm != null || x.Mitarbeiter.Any() || x.Deals.Any() || x.Suchprofile.Any() || x.Rollen.Any() || x.Merkmale.Any()), ct)
                || await db.Eingaenge.AnyAsync(x => x.KontaktId == k, ct)
                || await db.Aktivitaeten.AnyAsync(x => x.KontaktId == k, ct)
                || await db.ObjektKontakte.AnyAsync(x => x.KontaktId == k, ct)
                || await db.KontaktBeziehungen.AnyAsync(x => x.KontaktId == k || x.ZielKontaktId == k, ct)
                || await db.Dateien.AnyAsync(x => x.KontaktId == k, ct);
            if (!benutzt)
            {
                await db.Verlauf.Where(v => v.Entitaet == "Kontakt" && v.EntitaetId == k).ExecuteDeleteAsync(ct);
                await db.Kontakte.Where(x => x.Id == k).ProtokolliertAsync(db, q => q.ExecuteDeleteAsync(ct), ct); // Kommunikation und Adressen: ON DELETE CASCADE
                kontaktWeg = true;
            }
        }
        await tx.CommitAsync(ct);
        return kontaktWeg;
    }

    /// <summary>Getrennte Angaben haben Vorrang, sonst ist das letzte Wort der Nachname.</summary>
    public static (string? Vorname, string? Nachname) Namen(EingangDaten d)
    {
        if (Kurz(d.Vorname, 150) is not null || Kurz(d.Nachname, 150) is not null) return (Kurz(d.Vorname, 150), Kurz(d.Nachname, 150));
        if (Kurz(d.Name, 300) is not string n) return (null, null);
        var i = n.LastIndexOf(' ');
        return i < 0 ? (null, Kurz(n, 150)) : (Kurz(n[..i], 150), Kurz(n[(i + 1)..], 150));
    }

    /// <summary>"+49 177 838…", "0049177838…" und "0177 / 838…" ergeben dieselbe Ziffernfolge.</summary>
    public static string Ziffern(string? nummer)
    {
        if (string.IsNullOrWhiteSpace(nummer)) return "";
        var z = new string(nummer.Replace("(0)", "").Where(char.IsAsciiDigit).ToArray());
        if (z.StartsWith("0049")) return "0" + z[4..];
        return nummer.TrimStart().StartsWith('+') && z.StartsWith("49") ? "0" + z[2..] : z;
    }

    private static bool IstMobil(string nummer) => Ziffern(nummer) is ['0', '1', '5' or '6' or '7', ..];

    private static string? Kurz(string? s, int max)
    {
        s = s?.Replace("\0", "").Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length <= max ? s : s[..max];
    }
}
