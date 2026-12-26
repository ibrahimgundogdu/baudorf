namespace Baudorf.Shared.Eingang;

/// <summary>Arten der Formulare. Der Wert wird im CRM gespeichert, deshalb nicht umbenennen.</summary>
public static class EingangArten
{
    public const string Anfrage = "Anfrage";
    public const string Objektanfrage = "Objektanfrage";
    public const string Registrierung = "Registrierung";
    public const string Widerruf = "Widerruf";
    public const string Zugangsanfrage = "Zugangsanfrage";
    public const string Anliegen = "Anliegen";
    public const string Wartungswunsch = "Wartungswunsch";
    public const string Besuchswunsch = "Besuchswunsch";
    public const string Dokument = "Dokument";

    public static readonly string[] Alle =
        [Anfrage, Objektanfrage, Registrierung, Widerruf, Zugangsanfrage, Anliegen, Wartungswunsch, Besuchswunsch, Dokument];
}

public sealed record EingangFeld(string Name, string Wert);

/// <summary>
/// Ein ausgefülltes Formular auf dem Weg von einer Website ins CRM (POST /api/eingang).
/// Die Herkunft steht absichtlich nicht hier: das CRM liest sie aus dem Zugriffstoken.
/// Datenminimierung: keine IP-Adresse.
/// </summary>
public sealed class EingangDaten
{
    /// <summary>Von der Website vergeben: verhindert Doppelte beim erneuten Senden und steht im Link der E-Mail.</summary>
    public Guid Schluessel { get; set; } = Guid.NewGuid();
    public string Art { get; set; } = EingangArten.Anfrage;

    /// <summary>Vor- und Nachname getrennt, sofern das Formular sie trennt; sonst nur <see cref="Name"/>.</summary>
    public string? Vorname { get; set; }
    public string? Nachname { get; set; }
    public string? Name { get; set; }
    public string? Firma { get; set; }
    public string? Email { get; set; }
    public string? Telefon { get; set; }
    public string? Strasse { get; set; }
    public string? Plz { get; set; }
    public string? Ort { get; set; }

    public string? Betreff { get; set; }
    public string? Nachricht { get; set; }
    public List<EingangFeld> Felder { get; set; } = [];

    /// <summary>Seite, auf der es weitergeht (z. B. das Objekt oder die Freigabe).</summary>
    public string? Link { get; set; }
    public string Sprache { get; set; } = "de";
    public DateTime? DatenschutzAm { get; set; }
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;

    public EingangDaten Feld(string name, string? wert)
    {
        if (!string.IsNullOrWhiteSpace(wert)) Felder.Add(new(name, wert.Trim()));
        return this;
    }
}
