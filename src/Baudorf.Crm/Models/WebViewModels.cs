using System.ComponentModel.DataAnnotations;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Models;
using Baudorf.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Baudorf.Crm.Models;

public sealed class InserateVm
{
    public List<Property> Zeilen { get; init; } = [];
    public Dictionary<string, string> Arten { get; init; } = [];
    public string Filter { get; init; } = "alle";
    public string? Q { get; init; }
    public int Alle { get; init; }
    public int Sichtbar { get; init; }
    public int Entwuerfe { get; init; }
    public int Geschuetzt { get; init; }
    public int Papierkorb { get; init; }
}

public sealed record InseratFotosVm(int Id, List<PropertyMedia> Medien);

/// <summary>Zahlen kommen als Text, damit "20,7", "20.7" und "1.250.000" richtig gelesen werden.</summary>
public sealed class InseratForm
{
    public int Id { get; set; }
    /// <summary>Stand beim Öffnen. Erkennt, wenn jemand das Objekt inzwischen im alten Panel geändert hat.</summary>
    public long Stand { get; set; }

    [Required(ErrorMessage = "Bitte einen Titel eingeben."), StringLength(200)] public string? Titel { get; set; }
    [StringLength(200)] public string? Slug { get; set; }
    [StringLength(60)] public string? ArtKey { get; set; }
    public PropertyStatus Status { get; set; } = PropertyStatus.Verfuegbar;

    [StringLength(160)] public string? Region { get; set; }
    [StringLength(80)] public string? Land { get; set; } = "Deutschland";
    [StringLength(260)] public string? AdresseIntern { get; set; }
    public bool AdresseOeffentlich { get; set; }
    public string? Lat { get; set; }
    public string? Lng { get; set; }

    public string? Kaufpreis { get; set; }
    public string? Wohnflaeche { get; set; }
    public string? Gewerbeflaeche { get; set; }
    public string? Grundstuecksflaeche { get; set; }
    public string? Einheiten { get; set; }
    public string? Baujahr { get; set; }
    public string? Faktor { get; set; }
    public string? RenditeProzent { get; set; }
    [StringLength(80)] public string? Zustand { get; set; }
    [StringLength(40)] public string? Energieklasse { get; set; }

    public string? Beschreibung { get; set; }
    [StringLength(500)] public string? VideoUrl { get; set; }
    [StringLength(200)] public string? MetaTitle { get; set; }
    [StringLength(320)] public string? MetaDescription { get; set; }

    public bool IstVeroeffentlicht { get; set; }
    public bool IstOffMarket { get; set; }
    public bool IstFeatured { get; set; }

    // nur Anzeige
    public List<LookupOption> Arten { get; set; } = [];
    public List<PropertyMedia> Medien { get; set; } = [];
    public string? Seite { get; set; }
}

/// <summary>Bildauswahl in einem Formular (_WebBild).</summary>
public sealed record WebBild(string Feld, string? Url, string Titel, string Hinweis, bool Quadrat = false, bool Video = false);

public sealed class AbschnittForm
{
    public string? Stand { get; set; }
    public bool IstSichtbar { get; set; }
    [StringLength(120)] public string? Overline { get; set; }
    public string? Titel { get; set; }
    [StringLength(4000)] public string? Text { get; set; }
    [StringLength(500)] public string? BildUrl { get; set; }
    [StringLength(120)] public string? CtaText { get; set; }
    [StringLength(300)] public string? CtaUrl { get; set; }
    [StringLength(120)] public string? Cta2Text { get; set; }
    [StringLength(300)] public string? Cta2Url { get; set; }
    public List<EintragForm> Eintraege { get; set; } = [];

    // nur Anzeige
    [BindNever, ValidateNever] public Abschnitt Abschnitt { get; set; } = null!;
    [BindNever] public string? Seite { get; set; }
    [BindNever] public int Leistungen { get; set; }
}

public sealed class EintragForm
{
    /// <summary>Platzhalter im Feldnamen, damit Einträge im Browser dazukommen und wandern können.</summary>
    public string Nr { get; set; } = "";
    public int Id { get; set; }
    [StringLength(200)] public string? Overline { get; set; }
    public string? Titel { get; set; }
    [StringLength(40)] public string? Einheit { get; set; }
    [StringLength(2000)] public string? Text { get; set; }
    [StringLength(500)] public string? BildUrl { get; set; }
}

public sealed class TeamForm
{
    public int Id { get; set; }
    public string? Stand { get; set; }

    [Required(ErrorMessage = "Bitte einen Namen eingeben."), StringLength(120)] public string? Name { get; set; }
    [StringLength(160)] public string? Rolle { get; set; }
    public string? Bio { get; set; }
    [StringLength(500)] public string? FotoUrl { get; set; }
    public bool IstSichtbar { get; set; } = true;
}

public sealed class LeistungForm
{
    public int Id { get; set; }
    public string? Stand { get; set; }

    [Required(ErrorMessage = "Bitte einen Titel eingeben."), StringLength(200)] public string? Titel { get; set; }
    [StringLength(200)] public string? Slug { get; set; }
    [StringLength(120)] public string? Overline { get; set; }
    [StringLength(400)] public string? Teaser { get; set; }
    public string? Body { get; set; }
    [StringLength(500)] public string? CoverUrl { get; set; }
    [StringLength(200)] public string? MetaTitle { get; set; }
    [StringLength(320)] public string? MetaDescription { get; set; }
    public bool IstVeroeffentlicht { get; set; }

    // nur Anzeige
    public string? Seite { get; set; }
}

public sealed class BeitragForm
{
    public int Id { get; set; }
    public string? Stand { get; set; }

    [Required(ErrorMessage = "Bitte einen Titel eingeben."), StringLength(200)] public string? Titel { get; set; }
    [StringLength(200)] public string? Slug { get; set; }
    [StringLength(400)] public string? Excerpt { get; set; }
    public string? Body { get; set; }
    [StringLength(500)] public string? CoverUrl { get; set; }
    [StringLength(80)] public string? Kategorie { get; set; }
    [StringLength(300)] public string? Tags { get; set; }
    [StringLength(200)] public string? MetaTitle { get; set; }
    [StringLength(320)] public string? MetaDescription { get; set; }
    public bool IstVeroeffentlicht { get; set; }
    public string? Datum { get; set; }

    // nur Anzeige
    public List<string> Kategorien { get; set; } = [];
    public string? Seite { get; set; }
}

public sealed record MedienVm(List<Medium> Zeilen, string Filter, string? Q, int Seite, int Seiten, int Alle, int Fotos, int Videos, int Unbenutzt, int Fehlend, int Ohne);

public sealed record KundenzugaengeVm(List<Kundenzugang> Zeilen, string Filter, string? Q, int Alle, int Wartend, int Freigegeben);
public sealed record KundenAufruf(int PropertyId, string Titel, int Anzahl, DateTimeOffset Zuletzt);
public sealed record KundenzugangVm(Kundenzugang Kunde, List<KundenAufruf> Aufrufe, int Anmeldungen, DateTimeOffset? LetzteAnmeldung);

public sealed class RechtstextForm
{
    public string? Stand { get; set; }

    [Required(ErrorMessage = "Bitte einen Titel eingeben."), StringLength(120)] public string? Titel { get; set; }
    [StringLength(80)] public string? Overline { get; set; }
    public string? Text { get; set; }

    // nur Anzeige
    [BindNever, ValidateNever] public int Id { get; set; }
    [BindNever, ValidateNever] public DateTimeOffset GeaendertAm { get; set; }
    [BindNever, ValidateNever] public string? Seite { get; set; }
}

// ---------- Einstellungen von baudorf.de

public sealed class WebAngabenForm
{
    public string? Stand { get; set; }

    [Required(ErrorMessage = "Bitte den Firmennamen eingeben."), StringLength(120)] public string? Firma { get; set; }
    [Required(ErrorMessage = "Bitte die Straße eingeben."), StringLength(120)] public string? Strasse { get; set; }
    [Required(ErrorMessage = "Bitte PLZ und Ort eingeben."), StringLength(120)] public string? Ort { get; set; }
    [StringLength(80)] public string? OrtKurz { get; set; }
    [Required(ErrorMessage = "Bitte eine Telefonnummer eingeben."), StringLength(60)] public string? Telefon { get; set; }
    [Required(ErrorMessage = "Bitte eine gültige E-Mail-Adresse eingeben."), EmailAddress(ErrorMessage = "Bitte eine gültige E-Mail-Adresse eingeben."), StringLength(200)] public string? Email { get; set; }
    [StringLength(120)] public string? Zeiten { get; set; }

    [StringLength(200)] public string? Slogan { get; set; }
    [StringLength(600)] public string? Footer { get; set; }

    public bool WhatsAppAn { get; set; }
    [StringLength(40)] public string? WhatsAppNummer { get; set; }
    [StringLength(400)] public string? WhatsAppText { get; set; }

    [Required(ErrorMessage = "Bitte einen Titel eingeben."), StringLength(120)] public string? CookieTitel { get; set; }
    [Required(ErrorMessage = "Bitte einen Text eingeben."), StringLength(1500)] public string? CookieText { get; set; }
    public bool CookieNeuFragen { get; set; }
}

public sealed record Einwilligung(Guid Referenz, string Aktion, string Kategorien, string Version, DateTimeOffset Am);
public sealed record EinwilligungenVm(List<Einwilligung> Zeilen, string Filter, int Seite, int Seiten, Dictionary<string, int> Zahlen);

public sealed class SocialForm
{
    public int Id { get; set; }
    public string? Stand { get; set; }
    [StringLength(40)] public string? Plattform { get; set; } = "instagram";
    [Required(ErrorMessage = "Bitte die Adresse des Profils eingeben."), StringLength(500)] public string? Url { get; set; }
    [StringLength(80)] public string? Bezeichnung { get; set; }
    public bool IstAktiv { get; set; } = true;
}

public sealed record ObjektartenVm(List<LookupOption> Zeilen, Dictionary<string, int> Zahlen);

public sealed class ObjektartForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Bitte einen Namen eingeben."), StringLength(120)] public string? Label { get; set; }
    public bool IstAktiv { get; set; } = true;

    // nur Anzeige
    [BindNever] public int Benutzt { get; set; }
}

public sealed record WeiterleitungenVm(List<Redirect> Zeilen, int Fehlend);
public sealed record FehlendVm(List<NotFoundHit> Zeilen, string Filter, int Seite, int Seitenzahl, int Seiten, int Alle, int Erledigt);

public sealed class WeiterleitungForm
{
    public int Id { get; set; }
    public string? Stand { get; set; }
    [Required(ErrorMessage = "Bitte die alte Adresse eingeben."), StringLength(1000)] public string? Von { get; set; }
    [Required(ErrorMessage = "Bitte die neue Adresse eingeben."), StringLength(1000)] public string? Nach { get; set; }
    public bool Voruebergehend { get; set; }
    public bool IstAktiv { get; set; } = true;
    [StringLength(300)] public string? Notiz { get; set; }

    // nur Anzeige
    [BindNever] public int Treffer { get; set; }
    [BindNever] public DateTimeOffset? LetzterTreffer { get; set; }
}

public sealed record ObjektZahl(int Id, string Titel, int Aufrufe, int Angemeldet, int WhatsApp);
public sealed record PersonEreignis(string? UserId, string? Name, int? PropertyId, string? Titel, DateTimeOffset Am);

public sealed record ProtokollZeile(string? UserId, string? Name, int? PropertyId, string? Titel, string? Quelle, DateTimeOffset Am);

public sealed record ProtokollVm(string Art, int Seite, int Seiten, Dictionary<string, int> Zahlen, List<ProtokollZeile> Zeilen, HashSet<string> Kundenkonten);

public sealed class WebStatistikVm
{
    public int Tage { get; init; }
    public int Online { get; init; }
    public int Immobilien { get; init; }
    public int Aufrufe { get; init; }
    public int Angemeldet { get; init; }
    public int WhatsApp { get; init; }
    public int WhatsAppGesamt { get; init; }
    public int Anmeldungen { get; init; }
    public int Kunden { get; init; }
    public int Wartend { get; init; }
    public List<ObjektZahl> Objekte { get; init; } = [];
    public List<PersonEreignis> LetzteAufrufe { get; init; } = [];
    public List<PersonEreignis> LetzteAnmeldungen { get; init; } = [];
    public HashSet<string> Kundenkonten { get; init; } = [];
}
