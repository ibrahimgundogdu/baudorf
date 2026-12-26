using Baudorf.Crm.Data;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services;

public enum KriteriumStatus { Passt, Teilweise, PasstNicht }

public sealed record Kriterium(string Name, string Wert, KriteriumStatus Status);

public sealed record MatchErgebnis(Suchprofil Profil, Objekt Objekt, int Score, IReadOnlyList<Kriterium> Kriterien)
{
    public int Passend => Kriterien.Count(k => k.Status == KriteriumStatus.Passt);
}

/// <summary>
/// Vergleicht Suchprofile mit Objekten. Bewertet werden nur Kriterien, zu denen BEIDE Seiten
/// Angaben haben (Lage, Kaufpreis, Fläche, Faktor, Objektart, Assetklasse); der Score ist der
/// erreichte Anteil der gewichteten Kriterien.
/// </summary>
public class MatchingService(CrmDbContext db, OrtsIndex orte)
{
    public const int MindestScore = 60;

    // Ortsauflösung je Profil/Objekt nur einmal pro Anfrage (viele Paarungen).
    private readonly Dictionary<int, List<OrtsBegriff>> _begriffe = [];
    private readonly Dictionary<int, OrtInfo?> _lagen = [];

    public IQueryable<Suchprofil> AktiveProfile() =>
        db.Suchprofile.AsNoTracking()
            .Where(s => s.Aktiv && !s.Kontakt.Archiviert && !s.Kontakt.Gesperrt)
            .Include(s => s.Kontakt).ThenInclude(k => k.Merkmale).ThenInclude(m => m.Merkmal)
            .Include(s => s.Merkmale).ThenInclude(m => m.Merkmal)
            .Include(s => s.Objektarten).ThenInclude(o => o.Objektart)
            .AsSplitQuery();

    public IQueryable<Objekt> VermarkteteObjekte() =>
        db.Objekte.AsNoTracking()
            .Where(o => o.Objektstatus == null || (o.Objektstatus.Name != "Verkauft" && o.Objektstatus.Name != "Inaktiv"))
            .Include(o => o.Objektart).Include(o => o.Objektstatus)
            .Include(o => o.Merkmale).ThenInclude(m => m.Merkmal)
            .AsSplitQuery();

    /// <summary>Passende Interessenten für ein Objekt (beste zuerst).</summary>
    public async Task<List<MatchErgebnis>> FuerObjektAsync(Objekt objekt, int mindestScore = MindestScore)
    {
        var profile = await AktiveProfile().ToListAsync();
        var liste = new List<MatchErgebnis>();
        foreach (var p in profile)
            if (await BewertenAsync(p, objekt) is { } m && m.Score >= mindestScore) liste.Add(m);
        // je Kontakt nur das beste Profil
        return liste.GroupBy(m => m.Profil.KontaktId).Select(g => g.OrderByDescending(m => m.Score).First())
            .OrderByDescending(m => m.Score).ThenByDescending(m => m.Passend).ToList();
    }

    /// <summary>Passende Objekte für ein Suchprofil.</summary>
    public async Task<List<MatchErgebnis>> FuerProfilAsync(Suchprofil profil, int mindestScore = 0)
    {
        var objekte = await VermarkteteObjekte().ToListAsync();
        var liste = new List<MatchErgebnis>();
        foreach (var o in objekte)
            if (await BewertenAsync(profil, o) is { } m && m.Score >= mindestScore) liste.Add(m);
        return liste.OrderByDescending(m => m.Score).ThenByDescending(m => m.Passend).ToList();
    }

    /// <summary>Alle Treffer über alle vermarkteten Objekte (für Übersicht/Matching-Zähler).</summary>
    public async Task<List<MatchErgebnis>> AlleAsync(int mindestScore = MindestScore)
    {
        var objekte = await VermarkteteObjekte().ToListAsync();
        var profile = await AktiveProfile().ToListAsync();
        var liste = new List<MatchErgebnis>();
        foreach (var o in objekte)
            foreach (var p in profile)
                if (await BewertenAsync(p, o) is { } m && m.Score >= mindestScore) liste.Add(m);
        return liste;
    }

    /// <summary>null = nicht vergleichbar (zu wenig gemeinsame Angaben oder Vermarktungsart passt nicht).</summary>
    public async Task<MatchErgebnis?> BewertenAsync(Suchprofil p, Objekt o)
    {
        if (p.Vermarktungsart is not null && o.Vermarktungsart is not null && p.Vermarktungsart != o.Vermarktungsart)
            return null;

        var kriterien = new List<(Kriterium K, int Gewicht)>();

        // --- Lage
        if (!_begriffe.TryGetValue(p.Id, out var begriffe))
            _begriffe[p.Id] = begriffe = await orte.BegriffeAsync(p);
        if (begriffe.Count > 0)
        {
            if (!_lagen.TryGetValue(o.Id, out var lage))
                _lagen[o.Id] = lage = await orte.LageAsync(o);
            if (lage is not null) kriterien.Add((LageKriterium(begriffe, lage, o), 3));
        }

        // --- Kaufpreis
        if (!o.PreisAufAnfrage && o.Kaufpreis is { } preis && (p.KaufpreisVon is not null || p.KaufpreisBis is not null))
            kriterien.Add((Spanne("Kaufpreis", preis, p.KaufpreisVon, p.KaufpreisBis, Fmt.EuroKurz), 3));

        // --- Fläche
        if (o.Flaeche is { } fl && (p.FlaecheVon is not null || p.FlaecheBis is not null))
            kriterien.Add((Spanne("Fläche", fl, p.FlaecheVon, p.FlaecheBis, Fmt.Qm), 2));

        // --- Faktor
        if (o.FaktorIst is { } f && (p.FaktorVon is not null || p.FaktorBis is not null))
            kriterien.Add((Spanne("Faktor", f, p.FaktorVon, p.FaktorBis, v => Fmt.Zahl(v, "0.0")), 2));

        // --- Objektart
        if (o.Objektart is not null && p.Objektarten.Count > 0)
        {
            var ok = p.Objektarten.Any(x => x.ObjektartId == o.ObjektartId);
            kriterien.Add((new Kriterium("Objektart", Sprache.T(o.Objektart.Name), ok ? KriteriumStatus.Passt : KriteriumStatus.PasstNicht), 2));
        }

        // --- Assetklasse / Strategie (Profil, ersatzweise Merkmale des Kontakts)
        var objektKlassen = o.Merkmale.Where(m => m.Merkmal.Gruppe != "Ausstattung").Select(m => m.MerkmalId).ToHashSet();
        if (objektKlassen.Count > 0)
        {
            var gesucht = p.Merkmale.Where(m => m.Merkmal.Gruppe != "Ausstattung").Select(m => m.Merkmal).ToList();
            if (gesucht.Count == 0)
                gesucht = p.Kontakt.Merkmale.Where(m => m.Merkmal.Gruppe != "Ausstattung").Select(m => m.Merkmal).ToList();
            if (gesucht.Count > 0)
            {
                var treffer = gesucht.Where(m => objektKlassen.Contains(m.Id)).Select(m => Sprache.T(m.Name)).ToList();
                kriterien.Add((new Kriterium("Assetklasse",
                    treffer.Count > 0 ? string.Join(", ", treffer) : string.Join(", ", gesucht.Take(2).Select(m => Sprache.T(m.Name))),
                    treffer.Count > 0 ? KriteriumStatus.Passt : KriteriumStatus.PasstNicht), 2));
            }
        }

        // Ohne Lage reicht ein einzelnes Kriterium nicht für einen sinnvollen Treffer.
        var hatLage = kriterien.Any(k => k.K.Name == "Lage");
        if (kriterien.Count == 0 || (!hatLage && kriterien.Count < 2)) return null;

        var max = kriterien.Sum(k => k.Gewicht);
        var erreicht = kriterien.Sum(k => k.K.Status switch
        {
            KriteriumStatus.Passt => k.Gewicht,
            KriteriumStatus.Teilweise => k.Gewicht / 2.0,
            _ => 0
        });
        var score = (int)Math.Round(100 * erreicht / max);
        // Wenige bewertbare Kriterien = geringe Aussagekraft: 1 Kriterium max. 55 % (unter MindestScore), 2 max. 85 %.
        score = Math.Min(score, kriterien.Count switch { 1 => 55, 2 => 85, _ => 100 });
        // Lage passt gar nicht → höchstens "schwacher" Treffer
        if (kriterien.Any(k => k.K.Name == "Lage" && k.K.Status == KriteriumStatus.PasstNicht)) score = Math.Min(score, 45);
        return new MatchErgebnis(p, o, score, kriterien.Select(k => k.K).ToList());
    }

    private static Kriterium LageKriterium(List<OrtsBegriff> begriffe, OrtInfo lage, Objekt o)
    {
        var objektOrt = OrtsIndex.Norm(lage.Ort);
        var anzeige = o.Ort ?? lage.Ort;
        var teilweise = false;
        foreach (var b in begriffe)
        {
            switch (b.Art)
            {
                case OrtsArt.Bundesweit:
                    return new Kriterium("Lage", $"{anzeige} · {Sprache.T("bundesweit")}", KriteriumStatus.Passt);
                case OrtsArt.Bundesland when lage.Bundesland is not null && OrtsIndex.Norm(lage.Bundesland) == b.Schluessel:
                    return new Kriterium("Lage", $"{anzeige} · {lage.Bundesland}", KriteriumStatus.Passt);
                case OrtsArt.Kreis when lage.Kreis is not null && OrtsIndex.Norm(lage.Kreis) == b.Schluessel:
                    return new Kriterium("Lage", $"{anzeige} · {lage.Kreis}", KriteriumStatus.Passt);
                case OrtsArt.Region when b.RegionOrte!.Contains(objektOrt):
                    return new Kriterium("Lage", $"{anzeige} · {b.Text.Trim()}", KriteriumStatus.Passt);
                case OrtsArt.Ort:
                    if (b.Schluessel == objektOrt) return new Kriterium("Lage", anzeige, KriteriumStatus.Passt);
                    var km = OrtsIndex.DistanzKm(b.Ort, lage);
                    if (km is not null && b.RadiusKm is { } r && km <= r)
                        return new Kriterium("Lage", $"{anzeige} · {km:0} {Sprache.T("km von")} {b.Ort!.Ort}", KriteriumStatus.Passt);
                    if (km is not null && km <= 25) teilweise = true;
                    break;
            }
        }
        var gesucht = string.Join(", ", begriffe.Take(2).Select(b => b.Text.Trim()));
        return new Kriterium("Lage", teilweise ? $"{anzeige} · {Sprache.TF("nahe {0}", gesucht)}" : $"{anzeige} · {Sprache.TF("gesucht: {0}", gesucht)}",
            teilweise ? KriteriumStatus.Teilweise : KriteriumStatus.PasstNicht);
    }

    private static Kriterium Spanne(string name, decimal wert, decimal? von, decimal? bis, Func<decimal?, string> fmt)
    {
        var text = fmt(wert);
        if ((von is null || wert >= von) && (bis is null || wert <= bis))
            return new Kriterium(name, text, KriteriumStatus.Passt);
        // bis 10 % außerhalb → teilweise
        var nah = (von is null || wert >= von * 0.9m) && (bis is null || wert <= bis * 1.1m);
        var spanne = von is not null && bis is not null ? $"{fmt(von)} – {fmt(bis)}" : von is not null ? Sprache.TF("ab {0}", fmt(von)) : Sprache.TF("bis {0}", fmt(bis));
        return new Kriterium(name, $"{text} · {Sprache.TF("gesucht: {0}", spanne)}", nah ? KriteriumStatus.Teilweise : KriteriumStatus.PasstNicht);
    }
}
