using System.Text.Json;
using Baudorf.Shared.Eingang;

namespace Baudorf.Crm.Data;

public static class EingangStatus
{
    public const string Neu = "Neu";
    public const string InBearbeitung = "In Bearbeitung";
    public const string Erledigt = "Erledigt";
    public static readonly string[] Alle = [Neu, InBearbeitung, Erledigt];
}

public static class EingangQuellen
{
    public const string Web = "baudorf.de";
    public const string Care = "Property Care";

    /// <summary>client_id aus dem Zugriffstoken → Herkunft. Unbekannte Anwendungen werden abgewiesen.</summary>
    public static string? AusClient(string? clientId) => clientId switch
    {
        "baudorf-web" => Web,
        "propertycare" => Care,
        _ => null,
    };
}

/// <summary>Formular von einer der Websites (tools/crm-migration/07_eingang.sql).</summary>
public class Eingang
{
    public int Id { get; set; }
    public Guid Schluessel { get; set; }
    public string Quelle { get; set; } = EingangQuellen.Web;
    public string Art { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Firma { get; set; }
    public string? Email { get; set; }
    public string? Telefon { get; set; }
    public string? Anschrift { get; set; }
    public string? Betreff { get; set; }
    public string? Nachricht { get; set; }
    /// <summary>Weitere Angaben als JSON-Liste (EingangFeld).</summary>
    public string Felder { get; set; } = "[]";
    public string? Link { get; set; }
    public string Sprache { get; set; } = "de";
    public DateTime? DatenschutzAm { get; set; }
    public int? KontaktId { get; set; }
    public Kontakt? Kontakt { get; set; }
    /// <summary>Der Kontakt wurde durch dieses Formular angelegt.</summary>
    public bool KontaktNeu { get; set; }
    public int? AktivitaetId { get; set; }
    public string Status { get; set; } = EingangStatus.Neu;
    public string? Zustaendig { get; set; }
    public string? Notiz { get; set; }
    public DateTime ErstelltAm { get; set; }
    public DateTime EmpfangenAm { get; set; }
    public DateTime? ErledigtAm { get; set; }
    public string? ErledigtVon { get; set; }
    /// <summary>Eingangsbestätigung per E-Mail gesendet (nur Widerruf, 08_eingang_bestaetigung.sql).</summary>
    public DateTime? BestaetigtAm { get; set; }
    public string? BestaetigtVon { get; set; }

    public List<EingangFeld> FelderListe => JsonSerializer.Deserialize<List<EingangFeld>>(Felder, JsonSerializerOptions.Web) ?? [];
}
