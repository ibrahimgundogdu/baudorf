using Baudorf.Crm.Services.Protokollierung;
using System.Globalization;
using System.Net;
using Baudorf.Crm.Models;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Email;
using Baudorf.Shared.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.Care;

/// <summary>Eingabe passt nicht (Text geht direkt an die Bedienung).</summary>
public sealed class CareEingabeException(string text) : Exception(Sprache.T(text));

/// <summary>Entwurf eines Kontrollberichts: anlegen, abschnittsweise speichern, prüfen, veröffentlichen.</summary>
public sealed class BerichtService(PcDbContext db, IDateiSpeicher speicher, IEmailService mail,
    IOptions<EmailOptions> emailOptions, IOptions<CareOptions> care, IWebHostEnvironment env, ILogger<BerichtService> logger)
{
    /// <summary>Standard-Rundgang. Der dritte Wert ist der Text, der beim Abhaken vorgeschlagen wird.</summary>
    public static readonly (string Gruppe, string Name, string InOrdnung)[] Standardpunkte =
    [
        ("Haustechnik", "Wasserhaupthahn", "geschlossen"), ("Haustechnik", "Heizung / Frostschutz", "aktiv"), ("Haustechnik", "Elektrik", "unauffällig"),
        ("Gebäude", "Fenster & Türen", "verschlossen"), ("Gebäude", "Feuchtigkeit Keller", "unauffällig"), ("Gebäude", "Dach & Rinnen", "unauffällig"),
        ("Außen & Post", "Briefkasten", "geleert"), ("Außen & Post", "Garten & Wege", "begehbar"), ("Außen & Post", "Beleuchtung", "funktioniert"),
    ];
    private static readonly string[] Standardraeume = ["Eingang", "Wohnzimmer", "Küche", "Bad", "Keller", "Außen"];
    private static readonly (string Art, string Einheit)[] Standardzaehler = [("Strom", "kWh"), ("Wasser", "m³"), ("Gas", "m³")];

    public static string InOrdnung(string punkt) => Standardpunkte.FirstOrDefault(p => p.Name == punkt).InOrdnung ?? "unauffällig";

    // ------------------------------------------------------------------ Anlegen

    /// <summary>Bericht zum geplanten Besuch. Gibt es schon einen, wird dieser geöffnet (Doppeltippen, zweites Gerät).</summary>
    public async Task<int?> StartenAsync(int besuchId, string wer)
    {
        var besuch = await db.Besuche.AsNoTracking().FirstOrDefaultAsync(b => b.Id == besuchId);
        if (besuch is null) return null;
        var vorhanden = await db.Berichte.Where(b => b.BesuchId == besuchId).Select(b => (int?)b.Id).FirstOrDefaultAsync();
        return vorhanden ?? await AnlegenAsync(besuch.ObjektId, besuch, wer);
    }

    public async Task<int?> OhneTerminAsync(int objektId, string wer) =>
        await db.Objekte.AnyAsync(o => o.Id == objektId && o.Aktiv) ? await AnlegenAsync(objektId, null, wer) : null;

    private async Task<int> AnlegenAsync(int objektId, Besuch? besuch, string wer)
    {
        // Eigene Punkte des Objekts (aus dem letzten Bericht) kommen zu den Standardpunkten dazu
        var letzte = await db.Berichte.AsNoTracking().Where(b => b.ObjektId == objektId).OrderByDescending(b => b.Nummer)
            .Select(b => b.PruefPunkte.OrderBy(p => p.Reihenfolge).Select(p => new { p.Gruppe, p.Bezeichnung }).ToList()).FirstOrDefaultAsync();
        var punkte = Standardpunkte.Select(p => (p.Gruppe, p.Name))
            .Concat((letzte ?? []).Select(p => (p.Gruppe, Name: p.Bezeichnung))).DistinctBy(p => p.Name).ToList();
        var gruppen = punkte.Select(p => p.Gruppe).Distinct().ToList();

        for (var versuch = 0; ; versuch++)
        {
            var jetzt = DateTime.UtcNow;
            var b = new Bericht
            {
                ObjektId = objektId, BesuchId = besuch?.Id, Beginn = jetzt, Ende = jetzt, DurchgefuehrtVon = Kuerzen(wer, 120)!,
                Nummer = (await db.Berichte.Where(x => x.ObjektId == objektId).MaxAsync(x => (int?)x.Nummer) ?? 0) + 1,
                PruefPunkte = punkte.OrderBy(p => gruppen.IndexOf(p.Gruppe))
                    .Select((p, i) => new PruefPunkt { Gruppe = p.Gruppe, Bezeichnung = p.Name, Geprueft = false, Reihenfolge = i }).ToList(),
                Aufgaben = Zeilen(besuch?.Aufgaben).Select((t, i) => new BerichtAufgabe { Text = Kuerzen(t, 300)!, Reihenfolge = i }).ToList(),
            };
            db.Berichte.Add(b);
            try
            {
                await db.SaveChangesAsync();
                return b.Id;
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } && versuch < 3)
            {
                // Gleichzeitig angelegt: vorhandenen Bericht zum Besuch nehmen oder nächste Nummer versuchen
                db.ChangeTracker.Clear();
                if (besuch is not null && await db.Berichte.Where(x => x.BesuchId == besuch.Id).Select(x => (int?)x.Id).FirstOrDefaultAsync() is int id)
                    return id;
            }
        }
    }

    public static string[] Zeilen(string? s) =>
        (s ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // ------------------------------------------------------------------ Lesen

    private async Task<Bericht?> VollAsync(int id) => await db.Berichte.AsNoTracking().AsSplitQuery()
        .Include(b => b.Objekt).Include(b => b.Besuch).Include(b => b.Aufgaben).Include(b => b.Fotos)
        .Include(b => b.PruefPunkte).Include(b => b.Zaehlerstaende).FirstOrDefaultAsync(b => b.Id == id);

    public async Task<CareEditorVm?> EditorAsync(int id)
    {
        var b = await VollAsync(id);
        if (b is null) return null;
        var hinweise = await db.Hinweise.AsNoTracking().Where(h => h.BerichtId == id).OrderBy(h => h.Id).ToListAsync();
        var pdfIds = hinweise.Where(h => h.AngebotDokumentId != null).Select(h => h.AngebotDokumentId!.Value).ToList();
        var pdfs = await db.Dokumente.AsNoTracking().Where(d => pdfIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
        var raeume = await db.Fotos.AsNoTracking().Where(f => f.Bericht.ObjektId == b.ObjektId && f.PruefPunktId == null && f.Raum != "")
            .Select(f => f.Raum).Distinct().Take(20).ToListAsync();
        var zugaenge = await db.Zugaenge.AsNoTracking().Where(z => z.ObjektId == b.ObjektId).OrderBy(z => z.Rolle).ThenBy(z => z.Id).ToListAsync();

        return new CareEditorVm
        {
            Bericht = b, ObjektName = Name(b.Objekt), Beginn = Ortszeit.Lokal(b.Beginn), Ende = EndeLokal(b),
            Wunsch = b.Besuch?.KundenWunsch, WunschVon = zugaenge.FirstOrDefault()?.Name,
            Raeume = Standardraeume.Concat(raeume.Order()).Distinct().ToList(),
            Zaehler = await ZaehlerAsync(b),
            Hinweise = hinweise.Where(h => h.ClientId != null).Select(h => new CareHinweisDaten(h.ClientId!.Value, h.Titel, h.Text, h.Art == HinweisArt.Empfehlung,
                h.AngebotBetrag?.ToString("0.00", Fmt.De), h.AngebotVon,
                h.AngebotDokumentId is int d && pdfs.TryGetValue(d, out var dok) ? $"{dok.Titel}.pdf · {CareFmt.Groesse(dok.Groesse)}" : null, h.PruefPunktId)).ToList(),
            Empfaenger = zugaenge.Select(z => new CareEmpfaenger(z.Id, z.Name ?? z.Email, z.Email)).ToList(),
            Vorschau = Vorschau(b, hinweise),
        };
    }

    private static DateTime? EndeLokal(Bericht b) => b.Ende > b.Beginn ? Ortszeit.Lokal(b.Ende) : null;
    public static string Name(Objekt o) => $"{o.Bezeichnung}, {o.Ort}";

    private async Task<List<CareZaehler>> ZaehlerAsync(Bericht b)
    {
        var frueher = await db.Zaehlerstaende.AsNoTracking().Where(z => z.Bericht.ObjektId == b.ObjektId && z.Bericht.Nummer < b.Nummer)
            .OrderByDescending(z => z.Bericht.Nummer).Take(40).Select(z => new { z.Art, z.Einheit, z.Wert, z.Veraenderung }).ToListAsync();
        // Zähler, die es am Objekt gibt; beim ersten Bericht die drei üblichen
        var arten = frueher.Count > 0 ? frueher.Select(z => (z.Art, z.Einheit)).DistinctBy(z => z.Art) : Standardzaehler;
        return arten.Concat(b.Zaehlerstaende.Select(z => (z.Art, z.Einheit))).DistinctBy(z => z.Art)
            .OrderBy(z => Array.FindIndex(Standardzaehler, s => s.Art == z.Art) is var i and >= 0 ? i : 99)
            .Select(z =>
            {
                var alte = frueher.Where(f => f.Art == z.Art).ToList();
                var verbrauch = alte.Where(f => f.Veraenderung is >= 0).Select(f => f.Veraenderung!.Value).Take(5).ToList();
                return new CareZaehler(z.Art, z.Einheit, b.Zaehlerstaende.FirstOrDefault(x => x.Art == z.Art)?.Wert,
                    alte.FirstOrDefault()?.Wert, verbrauch.Count > 0 ? verbrauch.Average() : null);
            }).ToList();
    }

    public async Task<CareVorschauVm?> VorschauAsync(int id)
    {
        var b = await VollAsync(id);
        return b is null ? null : Vorschau(b, await db.Hinweise.AsNoTracking().Where(h => h.BerichtId == id).OrderBy(h => h.Id).ToListAsync());
    }

    private static CareVorschauVm Vorschau(Bericht b, List<Hinweis> hinweise)
    {
        List<string> fehlt = [], offen = [];
        if (string.IsNullOrWhiteSpace(b.Zusammenfassung)) fehlt.Add(T("Zusammenfassung fehlt"));
        if (b.PruefPunkte.All(p => !p.Geprueft)) fehlt.Add(T("Noch kein Prüfpunkt geprüft"));
        if (b.Ende <= b.Beginn && Ortszeit.Lokal(b.Beginn).Date != Zeit.Jetzt.Date) fehlt.Add(T("Ende des Besuchs fehlt"));
        var ungeprueft = b.PruefPunkte.Count(p => !p.Geprueft);
        if (ungeprueft > 0 && ungeprueft < b.PruefPunkte.Count)
            offen.Add(ungeprueft == 1 ? T("1 Prüfpunkt ist offen und erscheint nicht im Bericht") : TF("{0} Prüfpunkte sind offen und erscheinen nicht im Bericht", ungeprueft));
        if (b.Fotos.Count == 0) offen.Add(T("Keine Fotos"));
        if (b.Zaehlerstaende.Count == 0) offen.Add(T("Keine Zählerstände"));
        var aufgaben = b.Aufgaben.Count(a => !a.Erledigt);
        if (aufgaben > 0) offen.Add(aufgaben == 1 ? T("1 Aufgabe ist nicht abgehakt") : TF("{0} Aufgaben sind nicht abgehakt", aufgaben));
        return new CareVorschauVm
        {
            Bericht = b, ObjektName = Name(b.Objekt), Beginn = Ortszeit.Lokal(b.Beginn), Ende = EndeLokal(b),
            MitHinweis = hinweise.Count > 0 || b.PruefPunkte.Any(p => p.Geprueft && !p.Ok), Hinweise = hinweise, Fehlt = fehlt, Offen = offen,
        };
    }

    // ------------------------------------------------------------------ Speichern (nur Entwürfe)

    private async Task<Bericht> EntwurfAsync(int id)
    {
        var b = await db.Berichte.FirstOrDefaultAsync(x => x.Id == id) ?? throw new CareEingabeException("Diesen Bericht gibt es nicht mehr.");
        return b.Veroeffentlicht ? throw new CareEingabeException("Der Bericht ist bereits veröffentlicht.") : b;
    }

    private static string? Kuerzen(string? s, int max)
    {
        s = s?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max].TrimEnd() : s;
    }

    public async Task FeldAsync(int id, string name, string? wert)
    {
        var b = await EntwurfAsync(id);
        switch (name)
        {
            case "Zusammenfassung": b.Zusammenfassung = Kuerzen(wert, 2000); break;
            case "Witterung": b.Witterung = Kuerzen(wert, 120); break;
            case "DurchgefuehrtVon": b.DurchgefuehrtVon = Kuerzen(wert, 120) ?? throw new CareEingabeException("Bitte angeben, wer den Besuch durchgeführt hat."); break;
            case "InnenTemperatur":
                var t = CareFmt.Zahl(wert);
                if (!string.IsNullOrWhiteSpace(wert) && t is not (>= -40 and <= 60)) throw new CareEingabeException("Die Innentemperatur ist keine gültige Zahl.");
                b.InnenTemperatur = t is decimal x ? Math.Round(x, 1) : null; break;
            case "Luftfeuchte":
                var f = CareFmt.Zahl(wert);
                if (!string.IsNullOrWhiteSpace(wert) && f is not (>= 0 and <= 100)) throw new CareEingabeException("Die Luftfeuchte muss zwischen 0 und 100 liegen.");
                b.Luftfeuchte = f is decimal y ? (int)Math.Round(y) : null; break;
            case "Datum" or "Beginn" or "Ende": ZeitSetzen(b, name, wert); break;
            default: throw new CareEingabeException("Unbekanntes Feld.");
        }
        await db.SaveChangesAsync();
    }

    private static void ZeitSetzen(Bericht b, string name, string? wert)
    {
        var beginn = Ortszeit.Lokal(b.Beginn);
        var ende = EndeLokal(b);
        if (name == "Datum")
        {
            if (!DateOnly.TryParseExact(wert, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) || d > Zeit.Heute || d.Year < 2020)
                throw new CareEingabeException("Bitte ein gültiges Datum wählen, das nicht in der Zukunft liegt.");
            beginn = d.ToDateTime(TimeOnly.FromDateTime(beginn));
            ende = ende is DateTime e ? d.ToDateTime(TimeOnly.FromDateTime(e)) : null;
        }
        else if (name == "Ende" && string.IsNullOrWhiteSpace(wert)) ende = null;
        else
        {
            if (!TimeOnly.TryParseExact(wert, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var z)) throw new CareEingabeException("Bitte eine gültige Uhrzeit angeben.");
            if (name == "Beginn") beginn = beginn.Date + z.ToTimeSpan();
            else
            {
                ende = beginn.Date + z.ToTimeSpan();
                if (ende <= beginn) throw new CareEingabeException("Das Ende liegt vor dem Beginn.");
            }
        }
        if (ende <= beginn) ende = null;
        b.Beginn = Ortszeit.Utc(beginn);
        b.Ende = ende is DateTime x ? Ortszeit.Utc(x) : b.Beginn;
    }

    public async Task PunktAsync(int id, int punktId, string zustand, string? ergebnis)
    {
        await EntwurfAsync(id);
        var p = await db.PruefPunkte.FirstOrDefaultAsync(x => x.Id == punktId && x.BerichtId == id) ?? throw new CareEingabeException("Prüfpunkt nicht gefunden.");
        p.Geprueft = zustand is "ok" or "mangel";
        p.Ok = zustand != "mangel";
        p.Ergebnis = !p.Geprueft ? "" : Kuerzen(ergebnis, 120) ?? (p.Ok ? InOrdnung(p.Bezeichnung) : "auffällig");
        await db.SaveChangesAsync();
    }

    public async Task AufgabeAsync(int id, int aufgabeId, bool erledigt)
    {
        await EntwurfAsync(id);
        await db.BerichtAufgaben.Where(a => a.Id == aufgabeId && a.BerichtId == id).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s.SetProperty(a => a.Erledigt, erledigt)));
    }

    public async Task ZaehlerAsync(int id, string art, string? wert)
    {
        var b = await db.Berichte.AsNoTracking().Include(x => x.Zaehlerstaende).FirstOrDefaultAsync(x => x.Id == id);
        await EntwurfAsync(id);
        var z = (await ZaehlerAsync(b!)).FirstOrDefault(x => x.Art == art) ?? throw new CareEingabeException("Unbekannter Zähler.");
        var stand = await db.Zaehlerstaende.FirstOrDefaultAsync(x => x.BerichtId == id && x.Art == art);
        if (string.IsNullOrWhiteSpace(wert))
        {
            if (stand is not null) db.Zaehlerstaende.Remove(stand);
        }
        else
        {
            var v = CareFmt.Zahl(wert) ?? -1;
            if (v is < 0 or >= 1_000_000_000) throw new CareEingabeException(TF("{0}: Das ist kein gültiger Zählerstand.", T(art)));
            if (stand is null) db.Zaehlerstaende.Add(stand = new Zaehlerstand { BerichtId = id, Art = art, Einheit = z.Einheit });
            stand.Wert = Math.Round(v, 2);
            stand.Veraenderung = z.Zuletzt is decimal alt ? stand.Wert - alt : null;
        }
        await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ Dateien

    /// <summary>Typ am Inhalt erkennen, nicht an Endung oder Angabe des Browsers.</summary>
    internal static async Task<(string Typ, string Endung)?> TypAsync(IFormFile f)
    {
        var k = new byte[12];
        await using var s = f.OpenReadStream();
        if (await s.ReadAtLeastAsync(k, 12, throwOnEndOfStream: false) < 12) return null;
        if (k[0] == 0xFF && k[1] == 0xD8 && k[2] == 0xFF) return ("image/jpeg", ".jpg");
        if (k[0] == 0x89 && k[1] == 0x50 && k[2] == 0x4E && k[3] == 0x47) return ("image/png", ".png");
        if (k[0] == 'R' && k[1] == 'I' && k[2] == 'F' && k[3] == 'F' && k[8] == 'W' && k[9] == 'E' && k[10] == 'B' && k[11] == 'P') return ("image/webp", ".webp");
        if (k[0] == '%' && k[1] == 'P' && k[2] == 'D' && k[3] == 'F') return ("application/pdf", ".pdf");
        return null;
    }

    /// <summary>MP4 beginnt mit einem Block "ftyp". HEIC-Bilder auch, die haben aber eine andere Kennung.</summary>
    private static async Task<bool> IstMp4Async(IFormFile f)
    {
        var k = new byte[12];
        await using var s = f.OpenReadStream();
        return await s.ReadAtLeastAsync(k, 12, throwOnEndOfStream: false) == 12 && k.AsSpan(4, 4).SequenceEqual("ftyp"u8)
            && (k.AsSpan(8, 3).SequenceEqual("mp4"u8) || k.AsSpan(8, 3).SequenceEqual("iso"u8) || k.AsSpan(8, 4).SequenceEqual("avc1"u8));
    }

    private async Task<string> BildAblegenAsync(IFormFile? datei, string ordner, CancellationToken ct)
    {
        if (datei is null || datei.Length == 0 || datei.Length > 10 * 1024 * 1024 || await TypAsync(datei) is not { } typ || !typ.Typ.StartsWith("image/"))
            throw new CareEingabeException("Das Foto konnte nicht gelesen werden (JPG, PNG oder WebP bis 10 MB).");
        await using var s = datei.OpenReadStream();
        return await speicher.SpeichernAsync(s, $"{ordner}/{Guid.NewGuid():N}{typ.Endung}", typ.Typ, ct);
    }

    /// <summary>Video ohne Ton mit seinem Standbild. Beides kommt aus der App.</summary>
    public const long MaxVideo = 90 * 1024 * 1024;

    /// <param name="video">nur aus der App, <paramref name="datei"/> ist dann das Standbild</param>
    /// <param name="nachreichen">Aufnahme, die beim Veröffentlichen noch auf dem Telefon lag (kein Empfang oder kein WLAN)</param>
    public async Task<int> FotoAsync(int id, Guid clientId, string? raum, long zeitMs, int? punktId, IFormFile? datei, CancellationToken ct,
        IFormFile? video = null, int dauer = 0, bool nachreichen = false)
    {
        var b = nachreichen ? await FuerNachtragAsync(id) : await EntwurfAsync(id);
        if (await db.Fotos.Where(f => f.BerichtId == id && f.ClientId == clientId).Select(f => (int?)f.Id).FirstOrDefaultAsync(ct) is int da) return da;
        if (await db.Fotos.CountAsync(f => f.BerichtId == id, ct) >= 100) throw new CareEingabeException("Mehr als 100 Fotos pro Bericht sind nicht möglich.");
        if (punktId is int p && !await db.PruefPunkte.AnyAsync(x => x.Id == p && x.BerichtId == id, ct)) punktId = null;
        // Zeit vom Gerät nur übernehmen, wenn sie plausibel ist
        var jetzt = DateTime.UtcNow;
        var am = zeitMs > 0 && zeitMs < 32_503_680_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(zeitMs).UtcDateTime : jetzt;
        if (am > jetzt || am < b.Beginn.AddDays(-30)) am = jetzt;

        if (video is not null && (video.Length > MaxVideo || !await IstMp4Async(video)))
            throw new CareEingabeException("Das Video konnte nicht gelesen werden (MP4 bis 90 MB).");
        var ordner = $"objekte/{b.ObjektId}/berichte/{id}";
        string bild = await BildAblegenAsync(datei, ordner, ct), pfad = bild;
        if (video is not null)
        {
            try
            {
                await using var s = video.OpenReadStream();
                pfad = await speicher.SpeichernAsync(s, $"{ordner}/{Guid.NewGuid():N}.mp4", "video/mp4", ct);
            }
            catch
            {
                await DateiLoeschenAsync(bild);
                throw;
            }
        }
        var foto = new BerichtFoto
        {
            Video = video is not null, Dauer = video is null ? null : Math.Clamp(dauer, 1, BerichtFoto.MaxDauer), VorschauPfad = video is null ? null : bild,
            BerichtId = id, ClientId = clientId, Pfad = pfad, Raum = Kuerzen(raum, 120) ?? "Foto", AufgenommenAm = am, PruefPunktId = punktId,
            Reihenfolge = (await db.Fotos.Where(f => f.BerichtId == id).MaxAsync(f => (int?)f.Reihenfolge, ct) ?? -1) + 1,
        };
        db.Fotos.Add(foto);
        try { await db.SaveChangesAsync(ct); }
        catch
        {
            foreach (var weg in Dateien(foto)) await DateiLoeschenAsync(weg);
            // Dieselbe Aufnahme kam gleichzeitig ein zweites Mal an.
            db.ChangeTracker.Clear();
            if (await db.Fotos.Where(f => f.BerichtId == id && f.ClientId == clientId).Select(f => (int?)f.Id).FirstOrDefaultAsync(CancellationToken.None) is int doppelt) return doppelt;
            throw;
        }
        return foto.Id;
    }

    private static IEnumerable<string> Dateien(BerichtFoto f) => f.VorschauPfad is null ? [f.Pfad] : [f.Pfad, f.VorschauPfad];

    private async Task<Bericht> FuerNachtragAsync(int id)
    {
        var b = await db.Berichte.FirstOrDefaultAsync(x => x.Id == id) ?? throw new CareEingabeException("Diesen Bericht gibt es nicht mehr.");
        return b.Veroeffentlicht && b.VeroeffentlichtAm < DateTime.UtcNow.AddDays(-30) ? throw new CareEingabeException("Der Bericht ist schon zu lange veröffentlicht.") : b;
    }

    public async Task FotoRaumAsync(int id, Guid clientId, string? raum)
    {
        await EntwurfAsync(id);
        var neu = Kuerzen(raum, 120) ?? "Foto";
        await db.Fotos.Where(f => f.BerichtId == id && f.ClientId == clientId).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s.SetProperty(f => f.Raum, neu)));
    }

    public async Task FotoLoeschenAsync(int id, Guid clientId)
    {
        await EntwurfAsync(id);
        var f = await db.Fotos.FirstOrDefaultAsync(x => x.BerichtId == id && x.ClientId == clientId);
        if (f is null) return;
        db.Fotos.Remove(f);
        await db.SaveChangesAsync();
        foreach (var p in Dateien(f)) await DateiLoeschenAsync(p);
    }

    private async Task DateiLoeschenAsync(string pfad)
    {
        try { await speicher.LoeschenAsync(pfad); }
        catch (Exception e) { logger.LogWarning(e, "Datei {Pfad} konnte nicht gelöscht werden.", pfad); }
    }

    public async Task TitelbildAsync(int objektId, IFormFile? datei, CancellationToken ct)
    {
        var o = await db.Objekte.FirstOrDefaultAsync(x => x.Id == objektId, ct) ?? throw new CareEingabeException("Objekt nicht gefunden.");
        var alt = o.TitelbildPfad;
        o.TitelbildPfad = await BildAblegenAsync(datei, $"objekte/{objektId}/titelbild", ct);
        await db.SaveChangesAsync(ct);
        if (alt is not null && alt.StartsWith($"objekte/{objektId}/titelbild/")) await DateiLoeschenAsync(alt);
    }

    // ------------------------------------------------------------------ Hinweise

    public async Task HinweisAsync(int id, CareHinweisDaten d, IFormFile? pdf, string wer, CancellationToken ct)
    {
        var b = await EntwurfAsync(id);
        var titel = Kuerzen(d.Titel, 160) ?? throw new CareEingabeException("Der Hinweis braucht einen Titel.");
        var text = Kuerzen(d.Text, 2000) ?? throw new CareEingabeException("Der Hinweis braucht einen Text für den Kunden.");
        decimal? betrag = null;
        if (d.Empfehlung && !string.IsNullOrWhiteSpace(d.Betrag))
        {
            betrag = Math.Round(CareFmt.Zahl(d.Betrag) ?? 0, 2);
            if (betrag is <= 0 or >= 10_000_000) throw new CareEingabeException("Der Betrag des Angebots ist keine gültige Zahl.");
        }
        if (pdf is not null && (pdf.Length > 15 * 1024 * 1024 || await TypAsync(pdf) is not { Typ: "application/pdf" }))
            throw new CareEingabeException("Das Angebot muss eine PDF-Datei bis 15 MB sein.");

        var h = await db.Hinweise.FirstOrDefaultAsync(x => x.ObjektId == b.ObjektId && x.ClientId == d.ClientId, ct);
        if (h is null)
        {
            h = new Hinweis { ObjektId = b.ObjektId, BerichtId = id, ClientId = d.ClientId, Veroeffentlicht = false, ErstelltVon = Kuerzen(wer, 120) };
            db.Hinweise.Add(h);
        }
        else if (h.BerichtId != id || h.Status != HinweisStatus.Offen) throw new CareEingabeException("Dieser Hinweis kann nicht mehr geändert werden.");
        h.Titel = titel;
        h.Text = text;
        h.Art = d.Empfehlung ? HinweisArt.Empfehlung : HinweisArt.Beobachtung;
        h.PruefPunktId = d.PunktId is int p && await db.PruefPunkte.AnyAsync(x => x.Id == p && x.BerichtId == id, ct) ? p : null;
        h.AngebotVon = d.Empfehlung ? Kuerzen(d.Von, 160) : null;
        if (h.AngebotBetrag != betrag) h.AngebotAm = betrag is null ? null : DateTime.UtcNow;
        h.AngebotBetrag = betrag;

        var altesPdf = h.AngebotDokumentId;
        Dokument? neu = null;
        if (pdf is not null && d.Empfehlung)
        {
            await using var s = pdf.OpenReadStream();
            var pfad = await speicher.SpeichernAsync(s, $"objekte/{b.ObjektId}/angebote/{Guid.NewGuid():N}.pdf", "application/pdf", ct);
            neu = new Dokument
            {
                ObjektId = b.ObjektId, Kategorie = "Angebote", Pfad = pfad, Groesse = pdf.Length, Veroeffentlicht = false,
                Titel = Kuerzen(new string(Path.GetFileNameWithoutExtension(pdf.FileName).Where(c => !char.IsControl(c)).ToArray()), 160) ?? "Angebot",
            };
            db.Dokumente.Add(neu);
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);
        if (neu is not null || !d.Empfehlung)
        {
            h.AngebotDokumentId = neu?.Id;
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        if (altesPdf is int alt && h.AngebotDokumentId != alt) await DokumentLoeschenAsync(alt);
    }

    private async Task DokumentLoeschenAsync(int dokumentId)
    {
        var d = await db.Dokumente.FirstOrDefaultAsync(x => x.Id == dokumentId && !x.Veroeffentlicht);
        if (d is null) return;
        db.Dokumente.Remove(d);
        await db.SaveChangesAsync();
        await DateiLoeschenAsync(d.Pfad);
    }

    public async Task HinweisLoeschenAsync(int id, Guid clientId)
    {
        await EntwurfAsync(id);
        var h = await db.Hinweise.FirstOrDefaultAsync(x => x.BerichtId == id && x.ClientId == clientId && x.Status == HinweisStatus.Offen);
        if (h is null) return;
        db.Hinweise.Remove(h);
        await db.SaveChangesAsync();
        if (h.AngebotDokumentId is int d) await DokumentLoeschenAsync(d);
    }

    /// <summary>Entwurf mit Fotos, Hinweisen und Angeboten löschen. Der geplante Besuch bleibt bestehen.</summary>
    public async Task LoeschenAsync(int id)
    {
        var b = await EntwurfAsync(id);
        // Nach einem Zurückziehen kann der Kunde schon entschieden haben, das darf nicht verloren gehen.
        if (await db.Hinweise.AnyAsync(h => h.BerichtId == id && h.Status != HinweisStatus.Offen))
            throw new CareEingabeException("Zu diesem Bericht gibt es schon eine Antwort des Kunden, er kann nicht gelöscht werden.");
        var pfade = (await db.Fotos.AsNoTracking().Where(f => f.BerichtId == id).ToListAsync()).SelectMany(Dateien).ToList();
        foreach (var h in await db.Hinweise.Where(h => h.BerichtId == id && h.ClientId != null).Select(h => h.ClientId!.Value).ToListAsync())
            await HinweisLoeschenAsync(id, h);
        db.Berichte.Remove(b);
        await db.SaveChangesAsync();
        foreach (var p in pfade) await DateiLoeschenAsync(p);
    }

    // ------------------------------------------------------------------ Veröffentlichen

    /// <summary>Macht den Bericht im Kundenbereich sichtbar und benachrichtigt die gewählten Personen. Gibt Namen (ok) und Fehler zurück.</summary>
    public async Task<(List<string> Benachrichtigt, List<string> Fehlgeschlagen)> VeroeffentlichenAsync(int id, int[] empfaenger, CancellationToken ct)
    {
        var v = await VorschauAsync(id) ?? throw new CareEingabeException("Diesen Bericht gibt es nicht mehr.");
        if (v.Fehlt.Count > 0) throw new CareEingabeException(string.Join(". ", v.Fehlt) + ".");
        var b = await EntwurfAsync(id);
        var jetzt = DateTime.UtcNow;
        if (b.Ende <= b.Beginn) b.Ende = jetzt > b.Beginn ? jetzt : b.Beginn.AddMinutes(1);
        b.Status = v.MitHinweis ? BerichtStatus.MitHinweis : BerichtStatus.InOrdnung;
        b.Veroeffentlicht = true;
        b.VeroeffentlichtAm = jetzt;
        foreach (var h in await db.Hinweise.Where(h => h.BerichtId == id).ToListAsync(ct))
        {
            if (!h.Veroeffentlicht) h.ErstelltAm = jetzt;
            h.Veroeffentlicht = true;
            if (h.AngebotDokumentId is int d && await db.Dokumente.FindAsync([d], ct) is { } dok) dok.Veroeffentlicht = true;
        }
        await db.SaveChangesAsync(ct);

        List<string> ok = [], fehler = [];
        var objekt = await db.Objekte.AsNoTracking().FirstAsync(o => o.Id == b.ObjektId, ct);
        foreach (var z in await db.Zugaenge.AsNoTracking().Where(z => z.ObjektId == b.ObjektId && empfaenger.Contains(z.Id)).ToListAsync(ct))
        {
            var name = z.Name ?? z.Email;
            if (!emailOptions.Value.IsConfigured && !env.IsDevelopment()) { fehler.Add(name); continue; }
            var sprache = await db.Einladungen.AsNoTracking().Where(e => e.Email == z.Email && e.AngenommenAm != null)
                .OrderByDescending(e => e.AngenommenAm).Select(e => e.Sprache).FirstOrDefaultAsync(ct);
            try
            {
                // Der Bericht ist schon veröffentlicht: Versand nicht mit der Anfrage abbrechen
                await mail.SendAsync(z.Email, Betreff(b, objekt, sprache == "en"), Nachricht(b, objekt, z.Name, v.Hinweise, sprache == "en"), CancellationToken.None);
                ok.Add(name);
            }
            catch (Exception e)
            {
                logger.LogError(e, "Benachrichtigung zu Bericht {Id} fehlgeschlagen.", id);
                fehler.Add(name);
            }
        }
        return (ok, fehler);
    }

    /// <summary>Tippfehler entdeckt: Bericht wieder zum Entwurf machen. Hinweise mit Antwort des Kunden bleiben sichtbar.</summary>
    public async Task ZurueckziehenAsync(int id)
    {
        var b = await db.Berichte.FirstOrDefaultAsync(x => x.Id == id && x.Veroeffentlicht) ?? throw new CareEingabeException("Der Bericht ist nicht veröffentlicht.");
        b.Veroeffentlicht = false;
        b.VeroeffentlichtAm = null;
        foreach (var h in await db.Hinweise.Where(h => h.BerichtId == id && h.Status == HinweisStatus.Offen).ToListAsync())
        {
            h.Veroeffentlicht = false;
            h.ClientId ??= Guid.NewGuid();
            if (h.AngebotDokumentId is int d && await db.Dokumente.FindAsync(d) is { } dok) dok.Veroeffentlicht = false;
        }
        foreach (var f in await db.Fotos.Where(f => f.BerichtId == id && f.ClientId == null).ToListAsync()) f.ClientId = Guid.NewGuid();
        await db.SaveChangesAsync();
    }

    public string KundenUrl(int id) => $"{care.Value.BaseUrl.TrimEnd('/')}/kundenbereich/bericht/{id}";

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    private static string Betreff(Bericht b, Objekt o, bool en) => en
        ? $"New report no. {b.Nummer} for {o.Bezeichnung}, {o.Ort}"
        : $"Neuer Bericht Nr. {b.Nummer} für {o.Bezeichnung}, {o.Ort}";

    private string Nachricht(Bericht b, Objekt o, string? name, List<Hinweis> hinweise, bool en)
    {
        const string knopf = "display:inline-block;padding:12px 22px;border-radius:999px;background:#111D1A;color:#FBFAF6;text-decoration:none";
        var am = Ortszeit.Lokal(b.Beginn).ToString(en ? "d MMMM yyyy" : "d. MMMM yyyy", en ? CultureInfo.GetCultureInfo("en-GB") : Fmt.De);
        var entscheidung = hinweise.Any(h => h.Art == HinweisArt.Empfehlung && h.Status == HinweisStatus.Offen);
        return en
            ? $"""
              <p>{(name is null ? "Hello," : $"Hello {E(name)},")}</p>
              <p>the report on the visit on {am} is ready: <strong>{E(o.Bezeichnung)}, {E(o.Ort)}</strong>.</p>
              {(entscheidung ? "<p>It contains a recommendation that needs your decision.</p>" : "")}
              <p><a href="{KundenUrl(b.Id)}" style="{knopf}">View report</a></p>
              <p style="color:#5E6E68">For your protection, the content is only shown after you sign in with Baudorf ID.</p>
              <p>Kind regards<br>Andrea Krüger<br>BAUDORF PROPERTY CARE · {E(care.Value.Telefon)}</p>
              """
            : $"""
              <p>{(name is null ? "Guten Tag," : $"Guten Tag {E(name)},")}</p>
              <p>der Bericht zum Besuch am {am} liegt für Sie bereit: <strong>{E(o.Bezeichnung)}, {E(o.Ort)}</strong>.</p>
              {(entscheidung ? "<p>Er enthält eine Empfehlung, zu der wir Ihre Entscheidung brauchen.</p>" : "")}
              <p><a href="{KundenUrl(b.Id)}" style="{knopf}">Bericht ansehen</a></p>
              <p style="color:#5E6E68">Zu Ihrem Schutz sehen Sie den Inhalt erst nach der Anmeldung mit Baudorf ID.</p>
              <p>Mit freundlichen Grüßen<br>Andrea Krüger<br>BAUDORF PROPERTY CARE · {E(care.Value.Telefon)}</p>
              """;
    }
}
