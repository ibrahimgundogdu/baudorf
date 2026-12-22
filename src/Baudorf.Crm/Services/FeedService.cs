using Baudorf.Crm.Data;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services;

public sealed record FeedEintrag(
    DateTime Zeit,
    string? Benutzer,
    string Art,            // notiz | aufgabe | termin | aenderung
    string Titel,
    string? Text,
    List<(string Feld, string Alt, string Neu)>? Diff,
    string? BezugName,
    string? BezugLink,
    string? Kategorie,
    int? AktivitaetId = null,
    bool Erledigt = false,
    DateTime? FaelligAm = null);

/// <summary>Aktivitätsfeed: Notizen/Aufgaben/Termine + Änderungsverlauf, neueste zuerst.</summary>
public class FeedService(CrmDbContext db)
{
    public async Task<List<FeedEintrag>> LadenAsync(int? kontaktId = null, int? objektId = null, int? dealId = null, int anzahl = 40)
    {
        var akt = db.Aktivitaeten.AsNoTracking().Include(a => a.Kategorie).Include(a => a.Kontakt).Include(a => a.Objekt).AsQueryable();
        if (kontaktId is not null) akt = akt.Where(a => a.KontaktId == kontaktId);
        if (objektId is not null) akt = akt.Where(a => a.ObjektId == objektId);
        if (dealId is not null) akt = akt.Where(a => a.DealId == dealId);
        var aktivitaeten = await akt.OrderByDescending(a => a.ErstelltAm ?? a.Beginn ?? a.FaelligAm).Take(anzahl).ToListAsync();

        var verlaufQ = db.Verlauf.AsNoTracking();
        if (kontaktId is not null) verlaufQ = verlaufQ.Where(v => v.Entitaet == "Kontakt" && v.EntitaetId == kontaktId);
        else if (objektId is not null) verlaufQ = verlaufQ.Where(v => v.Entitaet == "Objekt" && v.EntitaetId == objektId);
        else if (dealId is not null) verlaufQ = verlaufQ.Where(v => v.Entitaet == "Deal" && v.EntitaetId == dealId);
        var verlauf = await verlaufQ.OrderByDescending(v => v.Zeitpunkt).Take(anzahl).ToListAsync();

        var liste = new List<FeedEintrag>();
        var global = kontaktId is null && objektId is null && dealId is null;
        foreach (var a in aktivitaeten)
        {
            string? bezug = null, link = null;
            if (global || kontaktId is null)
            {
                if (a.Kontakt is not null) { bezug = a.Kontakt.Anzeigename; link = $"/kontakte/{a.KontaktId}"; }
                else if (a.Objekt is not null) { bezug = a.Objekt.Anzeigename; link = $"/objekte/{a.ObjektId}"; }
            }
            liste.Add(new FeedEintrag(
                a.ErstelltAm ?? a.Beginn ?? a.FaelligAm ?? DateTime.MinValue,
                a.ErstelltVon,
                a.Typ switch { AktivitaetTypen.Aufgabe => "aufgabe", AktivitaetTypen.Termin => "termin", _ => "notiz" },
                a.Titel, a.Beschreibung, null, bezug, link, a.Kategorie?.Name,
                a.Id, a.Erledigt, a.FaelligAm ?? a.Beginn));
        }

        if (global)
        {
            // Namen der betroffenen Datensätze für den Teamfeed nachladen
            var kIds = verlauf.Where(v => v.Entitaet == "Kontakt").Select(v => v.EntitaetId).Distinct().ToList();
            var oIds = verlauf.Where(v => v.Entitaet == "Objekt").Select(v => v.EntitaetId).Distinct().ToList();
            var kNamen = await db.Kontakte.Where(k => kIds.Contains(k.Id)).ToDictionaryAsync(k => k.Id, k => k.Anzeigename);
            var oNamen = (await db.Objekte.Where(o => oIds.Contains(o.Id)).ToListAsync()).ToDictionary(o => o.Id, o => o.Anzeigename);
            foreach (var v in verlauf)
            {
                var (name, link) = v.Entitaet switch
                {
                    "Kontakt" => (kNamen.GetValueOrDefault(v.EntitaetId), $"/kontakte/{v.EntitaetId}"),
                    "Objekt" => (oNamen.GetValueOrDefault(v.EntitaetId), $"/objekte/{v.EntitaetId}"),
                    "Deal" => ((string?)$"Deal #{v.EntitaetId}", "/deals"),
                    _ => (null, null)
                };
                liste.Add(Aenderung(v, name, link));
            }
        }
        else
        {
            liste.AddRange(verlauf.Select(v => Aenderung(v, null, null)));
        }

        // Gleichartige Änderungen ohne Details (Altdaten: "bearbeitet" mehrfach am Tag) zusammenfassen.
        var ergebnis = new List<FeedEintrag>();
        foreach (var e in liste.OrderByDescending(e => e.Zeit))
        {
            var vorher = ergebnis.LastOrDefault();
            if (vorher is not null && e.Art == "aenderung" && vorher.Art == "aenderung"
                && e.Text is null && e.Diff is null && vorher.Benutzer == e.Benutzer
                && vorher.BezugLink == e.BezugLink && vorher.Titel == e.Titel && vorher.Zeit.Date == e.Zeit.Date)
                continue;
            ergebnis.Add(e);
            if (ergebnis.Count == anzahl) break;
        }
        return ergebnis;
    }

    private static FeedEintrag Aenderung(Verlauf v, string? name, string? link)
    {
        var diff = VerlaufService.ParseDiff(v.Details);
        return new FeedEintrag(v.Zeitpunkt, v.Benutzer, "aenderung", AktionText(v.Aktion),
            diff is null ? v.Details : null, diff, name, link, null);
    }

    // Altdaten: "Andrea Krüger hat das Objekt mit der ID 92 bearbeitet." → "hat bearbeitet"
    private static readonly System.Text.RegularExpressions.Regex AltText = new(
        @"^.*?\bhat (?:das|den|die) \w+ mit der ID \d+ (?<verb>[\wäöüß]+)\.?$",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string AktionText(string? aktion)
    {
        if (string.IsNullOrWhiteSpace(aktion)) return "hat geändert";
        var m = AltText.Match(aktion.Trim());
        return m.Success ? "hat " + m.Groups["verb"].Value : aktion;
    }
}
