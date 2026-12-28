using System.Text.Json;
using System.Text.Json.Serialization;

namespace Baudorf.Crm.Data;

public static class Bereiche
{
    public const string Crm = "crm";
    public const string Web = "web";
    public const string Care = "care";
}

public static class Vorgaenge
{
    public const string Angelegt = "angelegt";
    public const string Geaendert = "geändert";
    public const string Geloescht = "gelöscht";
}

/// <summary>Ein Feld vorher und nachher. Leer = kein Wert.</summary>
public sealed record Feldwechsel(
    [property: JsonPropertyName("f")] string Feld,
    [property: JsonPropertyName("a")] string? Alt,
    [property: JsonPropertyName("n")] string? Neu);

/// <summary>
/// Eine Speicherung an einem Datensatz (tools/crm-migration/11_protokoll.sql). Geschrieben nur vom
/// Protokollant, gelesen in jeder Detailansicht. Teile eines Datensatzes (Telefonnummern, Fotos …) stehen beim Datensatz.
/// </summary>
public class Protokoll
{
    public long Id { get; set; }
    public DateTime Zeitpunkt { get; set; }
    public string Bereich { get; set; } = "";
    public string Entitaet { get; set; } = "";
    public string EntitaetId { get; set; } = "";
    public string Vorgang { get; set; } = "";
    public string? Bezeichnung { get; set; }
    public string Benutzer { get; set; } = "";
    public string? BenutzerId { get; set; }
    public string Quelle { get; set; } = "";
    public string? Geraet { get; set; }
    public string? Ip { get; set; }
    public string Aenderungen { get; set; } = "[]";

    /// <summary>Löschung ohne Spuren: auch die früheren Einträge zu diesem Datensatz werden geleert.</summary>
    public bool Spurlos { get; set; }

    public List<Feldwechsel> Felder => JsonSerializer.Deserialize<List<Feldwechsel>>(Aenderungen) ?? [];
}
