using System.Globalization;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services;

/// <summary>Suchprofile anzeigen, lesen, prüfen und beim Ausfüllen mit den Objekten vergleichen.</summary>
public class SuchprofilService(CrmDbContext db, MatchingService matching, OrtsIndex orte)
{
    public static readonly int[] Umkreise = [10, 20, 40, 60, 120];
    public const int MaxUmkreis = 1500;
    public static readonly (decimal? Von, decimal? Bis)[] Preisstufen = [(null, 500_000m), (500_000m, 1_000_000m), (1_000_000m, 5_000_000m), (5_000_000m, null)];
    private const int DanebenAb = 25, DanebenMax = 4;
    private static readonly char[] Trenner = [',', ';', '/', '+', '\n'];

    // ------------------------------------------------ Anzeige

    public static List<string> Teile(string? orte) =>
        (orte ?? "").Split(Trenner, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Alle Ortsangaben. Im Altbestand stehen sie auch in Regionen und RadiusOrt, für das Matching ist das dasselbe.</summary>
    public static string OrteText(Suchprofil s) => string.Join(", ", Teile(string.Join(',', s.Orte, s.Regionen, s.RadiusOrt)));

    public static string? Lage(Suchprofil s) => OrteText(s) is { Length: > 0 } o ? o + (s.RadiusKm is { } r ? $", {r} km" : "") : null;

    public static string? Spanne(decimal? von, decimal? bis, Func<decimal?, string> fmt) => (von, bis) switch
    {
        (null, null) => null,
        ({ } v, null) => TF("ab {0}", fmt(v)),
        (null, { } b) => TF("bis {0}", fmt(b)),
        _ => TF("{0} bis {1}", fmt(von), fmt(bis)),
    };

    public static string Objekte(int n) => n == 1 ? T("1 Objekt") : TF("{0} Objekte", n);

    // ------------------------------------------------ Liste

    public async Task<SuchprofileVm> ListeAsync(string tab, string? q, int? preis, int? merkmal, int seite, int proSeite)
    {
        var treffer = (await matching.AlleAsync()).GroupBy(m => m.Profil.Id).ToDictionary(g => g.Key, g => g.Select(m => m.Objekt.Id).Distinct().Count());
        var profile = await db.Suchprofile.AsNoTracking().Where(s => !s.Kontakt.Archiviert)
            .Include(s => s.Kontakt).Include(s => s.Merkmale).ThenInclude(m => m.Merkmal).AsSplitQuery().ToListAsync();

        IEnumerable<Suchprofil> auswahl = profile;
        if (q is not null)
            auswahl = auswahl.Where(s => Enthaelt(s.Kontakt.Anzeigename, q) || Enthaelt(OrteText(s), q));
        if (preis is >= 1 && preis <= Preisstufen.Length && Preisstufen[preis.Value - 1] is var (von, bis))
            auswahl = auswahl.Where(s => (s.KaufpreisVon ?? s.KaufpreisBis) is not null
                && (bis is null || s.KaufpreisVon is null || s.KaufpreisVon < bis) && (von is null || s.KaufpreisBis is null || s.KaufpreisBis > von));
        if (merkmal is not null) auswahl = auswahl.Where(s => s.Merkmale.Any(m => m.MerkmalId == merkmal));

        var zeilen = auswahl.Select(s => new SuchprofilZeile(s, treffer.GetValueOrDefault(s.Id))).ToList();
        var gruppen = new Dictionary<string, List<SuchprofilZeile>>
        {
            ["alle"] = zeilen,
            ["treffer"] = zeilen.Where(z => z.Profil.Aktiv && z.Treffer > 0).ToList(),
            ["ohne"] = zeilen.Where(z => z.Profil.Aktiv && z.Treffer == 0).ToList(),
            ["pausiert"] = zeilen.Where(z => !z.Profil.Aktiv).ToList(),
        };
        if (!gruppen.TryGetValue(tab, out var liste)) (tab, liste) = ("alle", zeilen);
        seite = Math.Clamp(seite, 1, Math.Max(1, (int)Math.Ceiling(liste.Count / (double)proSeite)));
        return new()
        {
            Tab = tab, Q = q, Preis = preis, Merkmal = merkmal, Seite = seite, ProSeite = proSeite, Gesamt = liste.Count,
            Zahlen = gruppen.ToDictionary(g => g.Key, g => g.Value.Count),
            Zeilen = liste.OrderByDescending(z => z.Profil.ErstelltAm).ThenByDescending(z => z.Profil.Id).Skip((seite - 1) * proSeite).Take(proSeite).ToList(),
            Merkmale = await db.Merkmale.AsNoTracking().Where(m => m.Gruppe == "Assetklasse" && (m.Aktiv || m.Id == merkmal)).OrderBy(m => m.Sortierung).ThenBy(m => m.Name).ToListAsync(),
        };
    }

    // "Düsseldorf" findet auch "Duesseldorf"
    private static bool Enthaelt(string? text, string q) => text is not null && OrtsIndex.Norm(text).Contains(OrtsIndex.Norm(q), StringComparison.Ordinal);

    // ------------------------------------------------ Formular

    public Task<Suchprofil?> LadenAsync(int id) =>
        db.Suchprofile.Include(s => s.Kontakt).Include(s => s.Merkmale).ThenInclude(m => m.Merkmal).Include(s => s.Objektarten).AsSplitQuery().FirstOrDefaultAsync(s => s.Id == id);

    public static SuchprofilForm Form(Suchprofil s) => new()
    {
        Id = s.Id, KontaktId = s.KontaktId, KontaktName = s.Kontakt.Anzeigename, Bezeichnung = s.Bezeichnung, Aktiv = s.Aktiv, Vermarktungsart = s.Vermarktungsart,
        Orte = OrteText(s), Umkreis = s.RadiusKm is not { } r ? "" : Umkreise.Contains(r) ? r.ToString(CultureInfo.InvariantCulture) : "x", UmkreisKm = s.RadiusKm?.ToString(CultureInfo.InvariantCulture),
        KaufpreisVon = Wert(s.KaufpreisVon), KaufpreisBis = Wert(s.KaufpreisBis), FlaecheVon = Wert(s.FlaecheVon), FlaecheBis = Wert(s.FlaecheBis),
        FaktorVon = Wert(s.FaktorVon), FaktorBis = Wert(s.FaktorBis), Notiz = s.Notiz,
        MerkmalIds = s.Merkmale.Select(m => m.MerkmalId).ToList(), ObjektartIds = s.Objektarten.Select(o => o.ObjektartId).ToList(),
    };

    private static string? Wert(decimal? d) => d?.ToString("#,##0.##", Fmt.De);

    public async Task<SuchprofilForm> ListenAsync(SuchprofilForm f, bool vorschau = true)
    {
        f.Merkmale = await db.Merkmale.AsNoTracking().Where(m => m.Gruppe != "Ausstattung" && (m.Aktiv || f.MerkmalIds.Contains(m.Id))).OrderBy(m => m.Sortierung).ThenBy(m => m.Name).ToListAsync();
        f.Objektarten = await db.Objektarten.AsNoTracking().Where(o => o.Aktiv || f.ObjektartIds.Contains(o.Id)).OrderBy(o => o.Sortierung).ThenBy(o => o.Name).ToListAsync();
        if (f.KontaktId is not null && string.IsNullOrWhiteSpace(f.KontaktName))
            f.KontaktName = await db.Kontakte.Where(k => k.Id == f.KontaktId).Select(k => k.Anzeigename).FirstOrDefaultAsync();
        if (vorschau) f.Vorschau = await VorschauAsync(f);
        return f;
    }

    /// <summary>"2.000.000 €" und "18,5". Beim Faktor ist auch der Punkt ein Komma ("18.5"), dort gibt es keine Tausender.</summary>
    private static bool Zahl(string? text, bool faktor, out decimal? wert)
    {
        wert = null;
        var t = (text ?? "").Replace("€", "").Replace("m²", "").Replace(" ", "").Replace("\u00a0", "");
        if (t.Length == 0) return true;
        t = faktor ? t.Replace(',', '.') : t.Replace(".", "").Replace(',', '.');
        if (!decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) || d > (faktor ? 1000 : 9_999_999_999)) return false;
        wert = Math.Round(d, 2);
        return true;
    }

    private static int? Radius(SuchprofilForm f) =>
        int.TryParse((f.Umkreis == "x" ? f.UmkreisKm : f.Umkreis)?.Replace("km", "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var r) && r is > 0 and <= MaxUmkreis ? r : null;

    public async Task PruefenAsync(SuchprofilForm f, ModelStateDictionary fehler)
    {
        if (f.KontaktId is not null && !await db.Kontakte.AnyAsync(k => k.Id == f.KontaktId))
            fehler.AddModelError(nameof(f.KontaktId), T("Kontakt nicht gefunden."));
        if (f.Umkreis == "x" && Radius(f) is null) fehler.AddModelError(nameof(f.UmkreisKm), TF("Bitte 1 bis {0} km eintragen.", MaxUmkreis));
        void Paar(string? von, string nameVon, string? bis, string nameBis, bool faktor = false)
        {
            var ok = true;
            if (!Zahl(von, faktor, out var v)) { fehler.AddModelError(nameVon, T("Bitte eine Zahl eintragen.")); ok = false; }
            if (!Zahl(bis, faktor, out var b)) { fehler.AddModelError(nameBis, T("Bitte eine Zahl eintragen.")); ok = false; }
            if (ok && v > b) fehler.AddModelError(nameBis, T("Der Wert „bis“ ist kleiner als „von“."));
        }
        Paar(f.KaufpreisVon, nameof(f.KaufpreisVon), f.KaufpreisBis, nameof(f.KaufpreisBis));
        Paar(f.FlaecheVon, nameof(f.FlaecheVon), f.FlaecheBis, nameof(f.FlaecheBis));
        Paar(f.FaktorVon, nameof(f.FaktorVon), f.FaktorBis, nameof(f.FaktorBis), true);
        if (f.Id == 0 && Angaben(Uebernehmen(f, new())) == 0 && f.MerkmalIds.Count == 0 && f.ObjektartIds.Count == 0)
            fehler.AddModelError("", T("Bitte mindestens eine Angabe eintragen, zum Beispiel einen Ort oder einen Kaufpreis."));
    }

    /// <summary>Felder des Formulars ins Profil. Merkmale und Objektarten folgen in <see cref="ZuordnenAsync"/>.</summary>
    public static Suchprofil Uebernehmen(SuchprofilForm f, Suchprofil s)
    {
        static string? leer(string? x) => string.IsNullOrWhiteSpace(x) ? null : x.Trim();
        static decimal? zahl(string? x, bool faktor = false) => Zahl(x, faktor, out var d) ? d : null;
        s.KontaktId = f.KontaktId ?? 0;
        s.Bezeichnung = leer(f.Bezeichnung);
        s.Aktiv = f.Aktiv;
        s.Vermarktungsart = f.Vermarktungsart is "Kauf" or "Miete" ? f.Vermarktungsart : null;
        // Unveränderte Orte bleiben, wie sie im Altbestand auf die Felder verteilt sind.
        if (string.Join(", ", Teile(f.Orte)) is var neu && neu != OrteText(s)) (s.Orte, s.Regionen, s.RadiusOrt) = (leer(neu), null, null);
        s.RadiusKm = Radius(f);
        (s.KaufpreisVon, s.KaufpreisBis) = (zahl(f.KaufpreisVon), zahl(f.KaufpreisBis));
        (s.FlaecheVon, s.FlaecheBis) = (zahl(f.FlaecheVon), zahl(f.FlaecheBis));
        (s.FaktorVon, s.FaktorBis) = (zahl(f.FaktorVon, true), zahl(f.FaktorBis, true));
        s.Notiz = leer(f.Notiz);
        return s;
    }

    public async Task ZuordnenAsync(SuchprofilForm f, Suchprofil s)
    {
        // Ausstattung steht nicht im Formular und bleibt deshalb erhalten.
        s.Merkmale.RemoveAll(m => m.Merkmal.Gruppe != "Ausstattung" && !f.MerkmalIds.Contains(m.MerkmalId));
        s.Objektarten.RemoveAll(o => !f.ObjektartIds.Contains(o.ObjektartId));
        foreach (var m in await db.Merkmale.Where(m => f.MerkmalIds.Contains(m.Id) && m.Gruppe != "Ausstattung").ToListAsync())
            if (s.Merkmale.All(x => x.MerkmalId != m.Id)) s.Merkmale.Add(new() { MerkmalId = m.Id, Merkmal = m });
        foreach (var o in await db.Objektarten.Where(o => f.ObjektartIds.Contains(o.Id)).ToListAsync())
            if (s.Objektarten.All(x => x.ObjektartId != o.Id)) s.Objektarten.Add(new() { ObjektartId = o.Id, Objektart = o });
    }

    // ------------------------------------------------ Passende Objekte, ohne zu speichern

    private static int Angaben(Suchprofil s) =>
        (OrteText(s).Length > 0 ? 1 : 0) + ((s.KaufpreisVon ?? s.KaufpreisBis) is null ? 0 : 1) + ((s.FlaecheVon ?? s.FlaecheBis) is null ? 0 : 1)
        + ((s.FaktorVon ?? s.FaktorBis) is null ? 0 : 1) + (s.Merkmale.Count > 0 ? 1 : 0) + (s.Objektarten.Count > 0 ? 1 : 0);

    public async Task<SuchprofilVorschau> VorschauAsync(SuchprofilForm f)
    {
        var s = Uebernehmen(f, new());
        // Ohne Assetklasse im Profil zählen im Matching die Merkmale des Kontakts, hier also auch.
        s.Kontakt = (f.KontaktId is null ? null : await db.Kontakte.AsNoTracking().Include(k => k.Merkmale).ThenInclude(m => m.Merkmal).FirstOrDefaultAsync(k => k.Id == f.KontaktId)) ?? new();
        s.Merkmale = await db.Merkmale.AsNoTracking().Where(m => f.MerkmalIds.Contains(m.Id)).Select(m => new SuchprofilMerkmal { MerkmalId = m.Id, Merkmal = m }).ToListAsync();
        s.Objektarten = f.ObjektartIds.Select(id => new SuchprofilObjektart { ObjektartId = id }).ToList();

        var unbekannt = new List<string>();
        foreach (var t in Teile(f.Orte)) if (!await orte.KenntAsync(t)) unbekannt.Add(t);
        if (Angaben(s) < 2) return new() { Aktiv = s.Aktiv, Unbekannt = unbekannt };

        var alle = (await matching.FuerProfilAsync(s)).Select(m => new VorschauZeile(m.Objekt, m.Score, m.Passend == m.Kriterien.Count && m.Score >= MatchingService.MindestScore, Grund(s, m))).ToList();
        return new()
        {
            Vergleichbar = true, Aktiv = s.Aktiv, Unbekannt = unbekannt,
            Passend = alle.Where(z => z.Score >= MatchingService.MindestScore).ToList(),
            Daneben = alle.Where(z => z.Score is >= DanebenAb and < MatchingService.MindestScore).Take(DanebenMax).ToList(),
        };
    }

    /// <summary>Ein Satz, warum das Objekt passt oder was dagegen spricht.</summary>
    private static string Grund(Suchprofil s, MatchErgebnis m)
    {
        var n = m.Kriterien.Count;
        if (m.Passend == n) return n switch { 1 => T("Nur ein Kriterium vergleichbar"), 2 => T("Beide Kriterien passen"), _ => TF("Alle {0} Kriterien passen", n) };
        string grenze(string name, decimal? wert, decimal? von, decimal? bis, bool knapp, Func<decimal?, string> fmt)
        {
            var (ueber, wo) = wert > bis ? (true, bis) : (false, von);
            return TF(ueber ? knapp ? "{0} knapp über {1}" : "{0} über {1}" : knapp ? "{0} knapp unter {1}" : "{0} unter {1}", T(name), fmt(wo));
        }
        var o = m.Objekt;
        var gruende = m.Kriterien.Where(k => k.Status != KriteriumStatus.Passt).OrderByDescending(k => k.Status).Select(k =>
        {
            var knapp = k.Status == KriteriumStatus.Teilweise;
            return k.Name switch
            {
                "Lage" when s.RadiusKm is null => T(knapp ? "Liegt in der Nähe, nicht im Ort" : "Liegt nicht in den gesuchten Orten"),
                "Lage" => T(knapp ? "Liegt knapp außerhalb des Umkreises" : "Liegt außerhalb des Umkreises"),
                "Kaufpreis" => grenze(k.Name, o.Kaufpreis, s.KaufpreisVon, s.KaufpreisBis, knapp, Fmt.Euro),
                "Fläche" => grenze(k.Name, o.Flaeche, s.FlaecheVon, s.FlaecheBis, knapp, Fmt.Qm),
                "Faktor" => grenze(k.Name, o.FaktorIst, s.FaktorVon, s.FaktorBis, knapp, v => Fmt.Zahl(v)),
                "Objektart" => T("Andere Objektart"),
                _ => T("Andere Assetklasse"),
            };
        });
        return string.Join(", ", gruende.Take(2));
    }
}
