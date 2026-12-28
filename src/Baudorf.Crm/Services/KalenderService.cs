using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Baudorf.Crm.Services;

public static class KalenderArten
{
    public const string Termin = "termin", Aufgabe = "aufgabe", Besuch = "besuch", Wartung = "wartung", Schluessel = "schluessel";

    /// <summary>Farbe der CSS-Klassen tag-… und kal-….</summary>
    public static string Ton(string art) => art switch { Termin => "blue", Aufgabe => "amber", Besuch => "green", Wartung => "violet", _ => "gray" };

    public static string Name(string art) => Sprache.T(art switch { Termin => "Termin", Aufgabe => "Aufgabe", Besuch => "Property Care", Wartung => "Wartung", _ => "Schlüssel" });
}

/// <summary>Ein Eintrag im Kalender, gleich aus welcher Quelle. Zeiten in deutscher Ortszeit.</summary>
public sealed record KalenderEintrag(string Art, int Id, string Titel, string? Info, DateTime Von, DateTime? Bis, bool Ganztags, bool Erledigt, bool Erinnert, string Link, bool Beweglich)
{
    public DateOnly Tag => DateOnly.FromDateTime(Von);
    public int VonMinute => Von.Hour * 60 + Von.Minute;
    /// <summary>Höhe im Raster: ohne Ende eine Stunde, Aufgaben eine halbe, nie über Mitternacht.</summary>
    public int Dauer
    {
        get
        {
            var minuten = Bis is { } b && b > Von ? (int)Math.Min((b - Von).TotalMinutes, 1440) : Art == KalenderArten.Aufgabe ? 30 : 60;
            return Math.Max(20, Math.Min(minuten, 1440 - VonMinute));
        }
    }
    public string Zeitraum => Ganztags ? Sprache.T("Ganztägig") : Bis is { } b ? Sprache.TF("{0} bis {1}", CareFmt.Uhr(Von), CareFmt.Uhr(b)) : CareFmt.Uhr(Von);
}

/// <summary>Eintrag mit Spalte, damit sich gleichzeitige Termine nebeneinander statt übereinander legen.</summary>
public sealed record KalenderPlatz(KalenderEintrag Eintrag, int Spalte, int Spalten);

public class KalenderService(CrmDbContext db, CareStatus care, IServiceProvider dienste)
{
    /// <summary>Ganztägige Einträge haben keine Uhrzeit. Erinnerungen dazu rechnen ab 8 Uhr.</summary>
    public static readonly TimeSpan GanztagsAb = TimeSpan.FromHours(8);

    /// <summary>Angebotene Erinnerungen in Minuten vor Beginn.</summary>
    public static readonly int[] Vorschlaege = [0, 15, 60, 120, 1440, 10080];
    public const int MaxMinuten = 90 * 1440;

    public static string VorherText(int minuten) => minuten switch
    {
        0 => Sprache.T("Zum Beginn"),
        60 => Sprache.T("1 Stunde vorher"),
        1440 => Sprache.T("1 Tag vorher"),
        10080 => Sprache.T("1 Woche vorher"),
        _ when minuten % 1440 == 0 => Sprache.TF("{0} Tage vorher", minuten / 1440),
        _ when minuten % 60 == 0 => Sprache.TF("{0} Stunden vorher", minuten / 60),
        _ => Sprache.TF("{0} Minuten vorher", minuten),
    };

    public static DateTime? Zeitpunkt(Aktivitaet a) => a.Typ == AktivitaetTypen.Termin ? a.Beginn : a.FaelligAm;

    /// <param name="person">null = alle, sonst dieser Name und alles ohne Zuständige.</param>
    public Task<List<KalenderEintrag>> LadenAsync(DateOnly von, DateOnly bis, string? person, ClaimsPrincipal user) => LadenAsync(von, bis, person, user.DarfCare());

    /// <param name="mitCare">Auch Kontrollgänge, Wartungen und Schlüssel. Nur setzen, wenn die Person Property Care sehen darf.</param>
    public async Task<List<KalenderEintrag>> LadenAsync(DateOnly von, DateOnly bis, string? person, bool mitCare)
    {
        DateTime a = von.ToDateTime(default), b = bis.ToDateTime(default);
        var eigene = (await Fuer(db.Aktivitaeten.AsNoTracking(), person)
                .Where(x => (x.Typ == AktivitaetTypen.Termin && x.Beginn >= a && x.Beginn < b) || (x.Typ == AktivitaetTypen.Aufgabe && x.FaelligAm >= a && x.FaelligAm < b))
                .Include(x => x.Kontakt).Include(x => x.Objekt).Include(x => x.Kategorie)
                .Select(x => new { A = x, Erinnert = x.Erinnerungen.Any(e => e.GesendetAm == null) }).ToListAsync())
            .Select(x => Eintrag(x.A, x.Erinnert));

        var liste = eigene.ToList();
        if (care.Aktiv && mitCare)
        {
            var pc = dienste.GetRequiredService<PcDbContext>();
            DateTime ua = Ortszeit.Utc(a), ub = Ortszeit.Utc(b);
            liste.AddRange((await pc.Besuche.AsNoTracking().Where(x => x.Objekt.Aktiv && x.GeplantAm >= ua && x.GeplantAm < ub)
                    .Select(x => new { B = x, x.Objekt, Fertig = pc.Berichte.Any(r => r.BesuchId == x.Id && r.Veroeffentlicht) }).ToListAsync())
                .Select(x => new KalenderEintrag(KalenderArten.Besuch, x.B.Id, Sprache.T("Kontrollgang"), BerichtService.Name(x.Objekt),
                    Ortszeit.Lokal(x.B.GeplantAm), null, false, x.Fertig, false, $"/care/objekte/{x.B.ObjektId}", false)));
            // "In Planung" kennt nur den Monat und gehört deshalb auf keinen Tag.
            liste.AddRange((await pc.Wartungen.AsNoTracking().Include(x => x.Objekt)
                    .Where(x => x.Objekt.Aktiv && x.Status != WartungsStatus.InPlanung && x.Datum >= ua && x.Datum < ub).ToListAsync())
                .Select(x => (W: x, Lokal: Ortszeit.Lokal(x.Datum)))
                .Select(x => new KalenderEintrag(KalenderArten.Wartung, x.W.Id, x.W.Titel, BerichtService.Name(x.W.Objekt),
                    x.Lokal, null, x.Lokal.TimeOfDay == TimeSpan.Zero, x.W.Status == WartungsStatus.Erledigt, false, $"/care/wartung/termin/{x.W.Id}", false)));
            liste.AddRange((await pc.SchluesselSaetze.AsNoTracking().Include(x => x.Objekt)
                    .Where(x => x.Objekt.Aktiv && x.Status == SchluesselStatus.Ausgegeben && x.RueckgabeBis >= von && x.RueckgabeBis < bis).ToListAsync())
                .Select(x => new KalenderEintrag(KalenderArten.Schluessel, x.Id, Sprache.TF("Schlüsselrückgabe: {0}", x.Bezeichnung), BerichtService.Name(x.Objekt),
                    x.RueckgabeBis!.Value.ToDateTime(default), null, true, false, false, $"/care/schluessel/{x.Id}", false)));
        }
        return [.. liste.OrderBy(e => e.Tag).ThenByDescending(e => e.Ganztags).ThenBy(e => e.Von).ThenBy(e => e.Titel)];
    }

    /// <summary>Offene Aufgaben zum Einplanen: überfällige und solche ohne Datum.</summary>
    public async Task<(List<Aktivitaet> Ueberfaellig, int UeberfaelligGesamt, List<Aktivitaet> OhneDatum, int OhneDatumGesamt)> ZuPlanenAsync(string? person, int anzahl)
    {
        var heute = Zeit.Jetzt.Date;
        var offen = Fuer(db.Aktivitaeten.AsNoTracking(), person).Where(a => a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt);
        var spaet = offen.Where(a => a.FaelligAm < heute);
        var ohne = offen.Where(a => a.FaelligAm == null);
        return (await spaet.Include(a => a.Kontakt).Include(a => a.Objekt).Include(a => a.Kategorie).OrderByDescending(a => a.FaelligAm).ThenBy(a => a.Id).Take(anzahl).ToListAsync(), await spaet.CountAsync(),
            await ohne.Include(a => a.Kontakt).Include(a => a.Objekt).Include(a => a.Kategorie).OrderByDescending(a => a.ErstelltAm).ThenBy(a => a.Id).Take(anzahl).ToListAsync(), await ohne.CountAsync());
    }

    private static IQueryable<Aktivitaet> Fuer(IQueryable<Aktivitaet> q, string? person) =>
        person is null ? q : q.Where(a => a.Zustaendig == person || a.Zustaendig == null || a.Zustaendig == "");

    private static KalenderEintrag Eintrag(Aktivitaet a, bool erinnert)
    {
        var von = Zeitpunkt(a)!.Value;
        var termin = a.Typ == AktivitaetTypen.Termin;
        return new KalenderEintrag(termin ? KalenderArten.Termin : KalenderArten.Aufgabe, a.Id, Titel(a), Bezug(a), von, termin ? a.Ende : null,
            von.TimeOfDay == TimeSpan.Zero && a.Ende is null, a.Erledigt, erinnert, $"/kalender/{a.Id}", true);
    }

    /// <summary>Aus der Kategorie gebildete Titel ("Besichtigung" oder "Besichtigung: Musterstraße 1") folgen der Sprache, freie Titel bleiben.</summary>
    public static string Titel(Aktivitaet a) =>
        a.Kategorie?.Name is { } k && (a.Titel == k || a.Titel.StartsWith(k + ": ")) ? Sprache.T(k) + a.Titel[k.Length..] : a.Titel;

    /// <summary>Notiz ohne Titel: die erste Zeile wird der Titel, ist sie der ganze Text, entfällt die Beschreibung.</summary>
    public static (string Titel, string? Beschreibung) NotizTitel(string text)
    {
        var ersteZeile = text.Trim().Split('\n')[0].Trim();
        return ersteZeile.Length > 120 ? (ersteZeile[..117] + "…", text) : (ersteZeile, ersteZeile == text.Trim() ? null : text);
    }

    public static string? Adresse(Data.Objekt o) => string.IsNullOrWhiteSpace(o.Strasse) && string.IsNullOrWhiteSpace(o.Ort) ? null : Fmt.Adresse(o);

    public static string? Bezug(Aktivitaet a) => a.Objekt?.Anzeigename ?? a.Kontakt?.Anzeigename;

    public static List<KalenderPlatz> Anordnen(IEnumerable<KalenderEintrag> eintraege)
    {
        var ergebnis = new List<KalenderPlatz>();
        var gruppe = new List<(KalenderEintrag E, int Spalte)>();
        var enden = new List<int>();   // je Spalte: Ende des letzten Eintrags in Minuten
        void Abschliessen()
        {
            ergebnis.AddRange(gruppe.Select(g => new KalenderPlatz(g.E, g.Spalte, enden.Count)));
            gruppe.Clear();
            enden.Clear();
        }
        foreach (var e in eintraege.OrderBy(e => e.VonMinute).ThenByDescending(e => e.Dauer))
        {
            if (enden.Count > 0 && enden.Max() <= e.VonMinute) Abschliessen();
            var spalte = enden.FindIndex(x => x <= e.VonMinute);
            if (spalte < 0) { spalte = enden.Count; enden.Add(0); }
            enden[spalte] = e.VonMinute + e.Dauer;
            gruppe.Add((e, spalte));
        }
        Abschliessen();
        return ergebnis;
    }

    /// <summary>
    /// Erinnerungen auf die gewünschten Zeiten bringen und neu berechnen. Was schon vorbei ist, gilt als erledigt:
    /// wer um 10 Uhr einen Termin für 11 Uhr anlegt, bekommt keine E-Mail "1 Tag vorher".
    /// </summary>
    public static void Erinnern(Aktivitaet a, IEnumerable<int>? minuten = null)
    {
        if (minuten is not null)
        {
            var gewuenscht = minuten.Where(m => m is >= 0 and <= MaxMinuten).ToHashSet();
            a.Erinnerungen.RemoveAll(e => !gewuenscht.Contains(e.MinutenVorher));
            a.Erinnerungen.AddRange(gewuenscht.Except(a.Erinnerungen.Select(e => e.MinutenVorher)).Select(m => new Erinnerung { MinutenVorher = m }));
        }
        if (Zeitpunkt(a) is not { } beginn) { a.Erinnerungen.Clear(); return; }
        if (beginn.TimeOfDay == TimeSpan.Zero) beginn += GanztagsAb;
        var jetzt = Zeit.Jetzt;
        foreach (var e in a.Erinnerungen)
        {
            var senden = beginn.AddMinutes(-e.MinutenVorher);
            if (senden == e.SendeAm) continue;
            e.SendeAm = senden;
            e.GesendetAm = senden <= jetzt ? jetzt : null;
        }
    }

    /// <summary>Name, E-Mail und Sprache aus der Anmeldung merken, dorthin gehen die Erinnerungen.</summary>
    public async Task MerkenAsync(ClaimsPrincipal user)
    {
        if (user.FindFirstValue("email") is not { Length: > 0 and <= 256 } email) return;
        email = email.ToLowerInvariant();
        var name = user.Anzeigename();
        if (name.Length > 100) name = name[..100];
        // Ausdrücklich ohne Zeitzone, sonst nimmt Npgsql timestamptz an und verlangt UTC.
        var jetzt = new NpgsqlParameter { Value = Zeit.Jetzt, NpgsqlDbType = NpgsqlDbType.Timestamp };
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO crm."Benutzer" ("Email", "Name", "Sprache", "GesehenAm") VALUES ({email}, {name}, {Sprache.Code}, {jetzt})
            ON CONFLICT ("Email") DO UPDATE SET "Name" = excluded."Name", "Sprache" = excluded."Sprache", "GesehenAm" = excluded."GesehenAm"
            WHERE "Benutzer"."Name" <> excluded."Name" OR "Benutzer"."Sprache" <> excluded."Sprache" OR "Benutzer"."GesehenAm" < excluded."GesehenAm" - interval '1 day'
            """);
    }

    /// <summary>Auswahl für "Zuständig": alle, die das CRM nutzen, dazu Namen aus früheren Einträgen.</summary>
    public async Task<List<string>> PersonenAsync(string ich, string? aktuell = null)
    {
        var namen = await db.Benutzer.Select(b => b.Name).ToListAsync();
        namen.AddRange(await db.Aktivitaeten.Where(a => a.Typ != AktivitaetTypen.Notiz && a.Zustaendig != null && a.Zustaendig != "").Select(a => a.Zustaendig!).Distinct().ToListAsync());
        if (aktuell is { Length: > 0 }) namen.Add(aktuell);
        return [ich, .. namen.Distinct().Where(n => n != ich).Order(StringComparer.CurrentCulture)];
    }
}
