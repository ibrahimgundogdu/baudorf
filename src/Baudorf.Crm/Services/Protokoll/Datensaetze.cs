using Baudorf.Crm.Data;

namespace Baudorf.Crm.Services.Protokollierung;

/// <summary>Name und Adresse eines protokollierten Datensatzes in der Oberfläche.</summary>
public static class Datensaetze
{
    // Adresse mit {0} = Nummer. Ohne {0} stehen alle Datensätze dieser Art auf einer Seite.
    private static readonly Dictionary<(string Bereich, string Entitaet), (string Name, string? Link)> Alle = new()
    {
        [(Bereiche.Crm, "Kontakt")] = ("Kontakt", "/kontakte/{0}"),
        [(Bereiche.Crm, "Objekt")] = ("Objekt", "/objekte/{0}"),
        [(Bereiche.Crm, "Deal")] = ("Deal", "/deals/{0}"),
        [(Bereiche.Crm, "Suchprofil")] = ("Suchprofil", "/suchprofile/{0}"),
        [(Bereiche.Crm, "Eingang")] = ("Anfrage", "/eingang/{0}"),
        [(Bereiche.Crm, "Aktivitaet")] = ("Aktivität", "/aktivitaeten/eintrag/a{0}"),
        [(Bereiche.Crm, "Datei")] = ("Datei", null),
        [(Bereiche.Web, "Property")] = ("Immobilie", "/web/immobilien/{0}"),
        [(Bereiche.Web, "BlogPost")] = ("Beitrag", "/web/blog/{0}"),
        [(Bereiche.Web, "Leistung")] = ("Leistung", "/web/leistungen/{0}"),
        [(Bereiche.Web, "TeamMember")] = ("Teammitglied", "/web/team/{0}"),
        [(Bereiche.Web, "SocialLink")] = ("Social Media", "/web/social/{0}"),
        [(Bereiche.Web, "LegalPage")] = ("Rechtstext", "/web/rechtstexte/{0}"),
        [(Bereiche.Web, "HomeSection")] = ("Startseite", "/web/startseite"),
        [(Bereiche.Web, "LookupOption")] = ("Objektart", "/web/objektarten/{0}"),
        [(Bereiche.Web, "Redirect")] = ("Weiterleitung", "/web/weiterleitungen/{0}"),
        [(Bereiche.Web, "NotFoundHit")] = ("Weiterleitung", "/web/weiterleitungen/fehlend"),
        [(Bereiche.Web, "MediaAsset")] = ("Datei", "/web/medien/{0}"),
        [(Bereiche.Web, "ApplicationUser")] = ("Kundenzugang", "/web/kunden/{0}"),
        [(Bereiche.Web, "SiteSetting")] = ("Einstellungen", "/web/einstellungen"),
        [(Bereiche.Care, "Objekt")] = ("Objekt", "/care/objekte/{0}"),
        [(Bereiche.Care, "Bericht")] = ("Bericht", "/care/berichte/{0}"),
        [(Bereiche.Care, "Dokument")] = ("Dokument", "/care/dokumente/{0}"),
        [(Bereiche.Care, "SchluesselSatz")] = ("Schlüssel", "/care/schluessel/{0}"),
        [(Bereiche.Care, "Anlage")] = ("Anlage", "/care/wartung/anlage/{0}"),
        [(Bereiche.Care, "WartungsTermin")] = ("Wartung", "/care/wartung/termin/{0}"),
        [(Bereiche.Care, "Zugangsanfrage")] = ("Zugangsanfrage", "/care/zugaenge"),
        [(Bereiche.Care, "Banner")] = ("Banner", "/care/banner/{0}"),
        [(Bereiche.Care, "WebLeistung")] = ("Leistung", "/care/leistungen/{0}"),
        [(Bereiche.Care, "WebMandat")] = ("Modell", "/care/modelle/{0}"),
        [(Bereiche.Care, "WebFrage")] = ("Frage", "/care/fragen/{0}"),
        [(Bereiche.Care, "WebArtikel")] = ("Beitrag", "/care/ratgeber/{0}"),
        [(Bereiche.Care, "WebRecht")] = ("Rechtstext", "/care/rechtstexte/{0}"),
        [(Bereiche.Care, "WebText")] = ("Texte", "/care/texte"),
        [(Bereiche.Care, "WebAngabe")] = ("Kontaktdaten", "/care/kontaktdaten"),
        [(Bereiche.Care, "WebFotoPlatz")] = ("Fotos", "/care/fotos"),
    };

    public static bool Kennt(string bereich, string entitaet) => Alle.ContainsKey((bereich, entitaet));
    public static string Name(string bereich, string entitaet) => Alle.TryGetValue((bereich, entitaet), out var x) ? x.Name : "Datensatz";
    public static string? Link(string bereich, string entitaet, string id) =>
        Alle.TryGetValue((bereich, entitaet), out var x) && x.Link is not null ? string.Format(x.Link, Uri.EscapeDataString(id)) : null;

    public static string Icon(string bereich, string entitaet) => (bereich, entitaet) switch
    {
        (_, "Kontakt" or "ApplicationUser" or "TeamMember" or "Zugangsanfrage") => "i-user",
        (_, "Objekt" or "Property") => "i-building",
        (_, "Deal") => "i-kanban",
        (_, "Suchprofil") => "i-search",
        (_, "Eingang") => "i-inbox",
        (_, "Aktivitaet") => "i-calendar",
        (_, "SchluesselSatz") => "i-key",
        (Bereiche.Web, _) => "i-globe",
        _ => "i-note",
    };
}
