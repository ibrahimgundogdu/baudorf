using System.Net;
using System.Text.RegularExpressions;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Models.Entities;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.App;

/// <summary>Alle Angaben zu einem Objekt oder Kontakt, in Gruppen und ohne leere Zeilen.</summary>
public static partial class AppApi
{
    private sealed class Angaben
    {
        public List<AppGruppe<AppFeld>> Gruppen { get; } = [];
        public Angaben Gruppe(string titel, params (string Name, string? Wert)[] zeilen) => Gruppe(titel, zeilen.Select(z => (z.Name, z.Wert, (string?)null)));
        public Angaben Gruppe(string titel, IEnumerable<(string Name, string? Wert, string? Art)> zeilen)
        {
            var felder = zeilen.Where(z => Leer(z.Wert) is not null).Select(z => new AppFeld(T(z.Name), z.Wert!.Trim(), z.Art)).ToList();
            if (felder.Count > 0) Gruppen.Add(new(T(titel), felder));
            return this;
        }
    }

    private static string? Eur(decimal? v) => v > 0 ? Fmt.Euro(v) : null;
    private static string? Flaeche(decimal? v) => v > 0 ? Fmt.Qm(v) : null;
    private static string? Flaeche(double? v) => v > 0 ? Fmt.Qm((decimal)v.Value) : null;
    private static string? Tag(DateOnly? d) => d is null ? null : Fmt.Datum(d);
    private static string? Tag(DateTime? d) => d is { Year: > 1900 } ? Fmt.Datum(d) : null;
    private static string? Jahr(int? j) => j > 0 ? j.ToString() : null;

    private static List<AppGruppe<AppFeld>> ObjektAngaben(Objekt o, Property? p)
    {
        var e = o.Energieausweis;
        return new Angaben()
            .Gruppe("Objektdaten", ("Objektnummer", o.Objektnummer), ("Objektart", T(o.Objektart?.Name)), ("Nutzung", T(o.Nutzungsart?.Name)),
                ("Wohnfläche", Flaeche(o.Wohnflaeche)), ("Nutzfläche", Flaeche(o.Nutzflaeche)), ("Grundstück", Flaeche(o.Grundstuecksflaeche)),
                ("Zimmer", o.Zimmer > 0 ? Fmt.Zahl(o.Zimmer) : null), ("Etage", o.Etage), ("Stellplatz", o.Stellplatz),
                ("Baujahr", Jahr(o.Baujahr)), ("Modernisiert", Jahr(o.ModernisiertJahr)), ("Saniert", Jahr(o.SaniertJahr)),
                ("Zustand", T(o.Objektzustand)), ("Ausstattungsqualität", T(o.Ausstattungsqualitaet)), ("Verfügbar ab", o.VerfuegbarAb),
                ("Grundstückstyp", T(o.Grundstueckstyp)), ("Erschließung", T(o.Erschliessung)), ("Bebaubarkeit", T(o.Bebaubarkeit)))
            .Gruppe("Preis und Miete", ("Kaufpreis", Fmt.Preis(o)), ("Preis/m²", Eur(o.PreisProQm)), ("Jahresnettokaltmiete", Eur(o.JnkmIst)), ("Miete Soll", Eur(o.JnkmSoll)),
                ("Rendite", o.RenditeIstProzent > 0 ? Fmt.Prozent(o.RenditeIstProzent) : null), ("Faktor", o.FaktorIst > 0 ? Fmt.Zahl(o.FaktorIst, "0.0#") : null),
                ("Wertspanne", Spanne(o.WertVon, o.WertBis, Fmt.Euro)), ("Verkauft am", Tag(o.VerkauftAm)), ("Verkaufspreis", Eur(o.RealisierterPreis)))
            .Gruppe("Vermarktung", ("Vermarktungsart", T(o.Vermarktungsart)), ("Zuständig", o.Zustaendig), ("Auftrag", T(o.Auftragsart)),
                ("Auftrag von", Tag(o.AuftragVon)), ("Auftrag bis", Tag(o.AuftragBis)), ("Laufzeit", o.AuftragLaufzeit),
                ("Provision", o.Provision), ("Provisionshinweis", o.Provisionshinweis), ("Zielgruppe", string.Join(", ", o.Zielgruppen.Select(z => T(z.Rolle.Name)))))
            .Gruppe("Energieausweis", ("Status", T(e?.Status)), ("Ausweisart", T(e?.Ausweisart)), ("Effizienzklasse", e?.Effizienzklasse),
                ("Kennwert", Leer(e?.Energiekennwert) is { } w ? w + " kWh/(m²·a)" : null), ("Energieträger", T(e?.Energietraeger)), ("Heizung", T(e?.Heizungsart)),
                ("Baujahr der Anlage", e?.BaujahrAnlage), ("Ausgestellt am", Tag(e?.AusgestelltAm)), ("Gültig bis", Tag(e?.GueltigBis)), ("Warmwasser enthalten", e is { InklWarmwasser: true } ? T("Ja") : null))
            .Gruppe("Inserat auf baudorf.de", p is null ? [] : [("Titel", p.Titel), ("Status", WebFmt.Name(p.Status)), ("Sichtbar", T(p.IstVeroeffentlicht ? "Veröffentlicht" : "Entwurf")),
                ("Region", p.Region), ("Land", T(p.Land)), ("Kaufpreis", WebFmt.Preis(p.Kaufpreis)), ("Wohnfläche", Flaeche(p.Wohnflaeche)), ("Gewerbefläche", Flaeche(p.Gewerbeflaeche)),
                ("Grundstück", Flaeche(p.Grundstuecksflaeche)), ("Einheiten", Jahr(p.Einheiten)), ("Baujahr", Jahr(p.Baujahr)), ("Zustand", T(p.Zustand)), ("Energieklasse", p.Energieklasse),
                ("Faktor", p.Faktor > 0 ? Fmt.Zahl(p.Faktor, "0.0#") : null), ("Rendite", p.RenditeProzent > 0 ? Fmt.Prozent(p.RenditeProzent) : null)])
            .Gruppen;
    }

    /// <summary>Texte des Objekts. Fehlt im CRM die Beschreibung, steht hier die aus dem Inserat.</summary>
    private static List<AppFeld> ObjektTexte(Objekt o, Property? p) =>
        [.. new (string Name, string? Text)[]
        {
            ("Beschreibung", Leer(o.Objektbeschreibung) ?? OhneHtml(p?.Beschreibung)), ("Lage", o.Lagebeschreibung),
            ("Ausstattung", o.Ausstattungsbeschreibung), ("Interne Notiz", o.InterneNotiz)
        }.Where(t => Leer(t.Text) is not null).Select(t => new AppFeld(T(t.Name), t.Text!.Trim()))];

    private static List<AppGruppe<AppFeld>> KontaktAngaben(Kontakt k) => new Angaben()
        .Gruppe("Kontaktdaten", k.Kommunikation.OrderBy(c => Array.IndexOf(Kanaele.Alle, c.Kanal)).ThenByDescending(c => c.IstPrimaer)
            .Select(c => (Leer(c.Bezeichnung) ?? c.Kanal, (string?)c.Wert, c.Kanal switch
            {
                Kanaele.Telefon or Kanaele.Mobil => Tel(c.Wert) is null ? null : "telefon", Kanaele.EMail => "email", Kanaele.Webseite => "web", _ => null
            }))
            .Concat(k.Adressen.OrderByDescending(a => a.IstPrimaer).Select(a => (Leer(a.Adressart) is { } art ? $"{T("Anschrift")} ({T(art)})" : "Anschrift",
                (string?)string.Join(", ", new[] { a.Strasse, $"{a.Plz} {a.Ort}".Trim(), a.Land == "Deutschland" ? null : T(a.Land) }.Where(x => !string.IsNullOrWhiteSpace(x))), (string?)"karte"))))
        .Gruppe("Person", k.IstFirma ? [] : [("Anrede", T(k.Anrede)), ("Titel", k.Titel), ("Vorname", k.Vorname), ("Nachname", k.Nachname), ("Firma", k.Firma?.Firmenname),
            ("Position", k.Position), ("Geburtstag", Tag(k.Geburtsdatum))])
        .Gruppe("Weitere Angaben", ("Zuständig", k.Zustaendig), ("Quelle", T(k.Quelle?.Name)), ("Letzter Kontakt", Tag(k.LetzterKontaktAm)),
            ("Werbeeinwilligung", T(k.Werbeeinwilligung ? "Ja" : "Nein")), ("Speichern bis", Tag(k.SpeichernBis)), ("Angelegt", Tag(k.ErstelltAm)))
        .Gruppen;

    /// <summary>Firma, Mitarbeiter und Beziehungen, jede Person einmal.</summary>
    private static IEnumerable<AppVerweis> Personen(Kontakt k, List<KontaktBeziehung> beziehungen)
    {
        var alle = new List<AppVerweis>();
        if (k.Firma is { Archiviert: false } f) alle.Add(new(f.Id, Glatt(f.Anzeigename), T("Firma"), null));
        alle.AddRange(k.Mitarbeiter.OrderBy(m => m.Nachname).Select(m => new AppVerweis(m.Id, Glatt(m.Anzeigename), Leer(m.Position) ?? T("Mitarbeiter"), null, Tel(Nummer(m)))));
        alle.AddRange(beziehungen.Select(b => (b.Beziehungsart, Ander: b.KontaktId == k.Id ? b.ZielKontakt : b.Kontakt)).Where(b => !b.Ander.Archiviert)
            .Select(b => new AppVerweis(b.Ander.Id, Glatt(b.Ander.Anzeigename), T(b.Beziehungsart), null, Tel(Nummer(b.Ander)))));
        return alle.DistinctBy(v => v.Id);
    }

    private static string? Video(string? url, WebStatus web) => Leer(url) is { } u && web.Bild(u) is var v && v.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? v : null;

    private static string? OhneHtml(string? html)
    {
        if (Leer(html) is not { } t) return null;
        if (t.Contains('<')) t = Tags().Replace(Umbruch().Replace(Punkt().Replace(t, "\n• "), "\n"), "");
        return Leer(Zeilen().Replace(WebUtility.HtmlDecode(t).Replace("\r", ""), "\n\n"));
    }

    [GeneratedRegex(@"<li[^>]*>\s*(<p[^>]*>)?", RegexOptions.IgnoreCase)] private static partial Regex Punkt();
    [GeneratedRegex(@"<br\s*/?>|</(p|h[1-6]|ul|ol|div)>", RegexOptions.IgnoreCase)] private static partial Regex Umbruch();
    [GeneratedRegex("<[^>]*>")] private static partial Regex Tags();
    [GeneratedRegex(@"\n[ \t]*(\n[ \t]*)+")] private static partial Regex Zeilen();
}
