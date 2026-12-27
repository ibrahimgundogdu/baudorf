using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;

namespace Baudorf.Crm.Models;

public sealed record WebeintragZeile(int Id, string Titel, string? Unterzeile, string? Bild, bool Aktiv, string? Marke = null);

public sealed record WebeintragListe(Webbereich Bereich, List<WebeintragZeile> Zeilen);

/// <summary>Formular eines Eintrags. Werte und Fehler stehen unter dem Feldnamen ("TitelDe", "TitelEn").</summary>
public sealed class WebeintragForm
{
    public required Webbereich Bereich { get; init; }
    public int Id { get; init; }
    public string Titel { get; init; } = "";
    public string? Stand { get; init; }
    public Dictionary<string, string?> Werte { get; init; } = [];
    public Dictionary<string, string> Fehler { get; init; } = [];
    public string? Meldung { get; init; }
    public bool Aktiv { get; init; }
    /// <summary>null = der Bereich kennt keine Hervorhebung.</summary>
    public bool? Hervorgehoben { get; init; }
    public Guid? FotoId { get; init; }
    public string Standardbild { get; init; } = "interior";
    public string? Seite { get; init; }

    public string? Wert(string name) => Werte.GetValueOrDefault(name);
}

public sealed record WebtextWert(string De, string En, bool Geaendert);

public sealed class WebtexteForm
{
    public required Textseite Seite { get; init; }
    public string Stand { get; init; } = "";
    public required Dictionary<string, WebtextWert> Werte { get; init; }
    public Dictionary<string, string> Fehler { get; init; } = [];
    public string? Meldung { get; init; }
    public string? Link { get; init; }
}

public sealed record WebfotoZeile(string Schluessel, string Name, string Hinweis, string Standardbild, Guid? FotoId);

public sealed class WebrechtForm
{
    public string Slug { get; set; } = "";
    public string Titel { get; set; } = "";
    public string? Stand { get; set; }
    public string? Text { get; set; }
    public DateTime? GeaendertAm { get; set; }
    public string? GeaendertVon { get; set; }
    public string? Seite { get; set; }
}

public sealed class CareKontaktForm
{
    public string? Telefon { get; set; }
    public string? WhatsApp { get; set; }
    public string? Email { get; set; }
    public string? Strasse { get; set; }
    public string? Plz { get; set; }
    public string? Ort { get; set; }
    public string? ZeitVon { get; set; }
    public string? ZeitBis { get; set; }
}
