using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Shared.Eingang;

/// <summary>
/// Postausgang einer Website: Das Formular wird in derselben Transaktion wie der eigene Datensatz
/// gespeichert und danach im Hintergrund ans CRM gesendet. Ist das CRM nicht erreichbar, geht nichts verloren.
/// </summary>
public class EingangAusgang
{
    [Key] public Guid Schluessel { get; set; }
    [MaxLength(30)] public string Art { get; set; } = "";
    /// <summary>EingangDaten als JSON. Nach erfolgreicher Übergabe geleert (Datenminimierung).</summary>
    public string Nutzlast { get; set; } = "";
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
    public DateTime NaechsterVersuchAm { get; set; } = DateTime.UtcNow;
    public DateTime? GesendetAm { get; set; }
    public int Versuche { get; set; }
    [MaxLength(300)] public string? LetzterFehler { get; set; }
}

public static class EingangAusgangExtensions
{
    /// <summary>Tabelle "EingangAusgang" im Datenmodell der Website anlegen.</summary>
    public static void AddEingangAusgang(this ModelBuilder b) =>
        b.Entity<EingangAusgang>(e =>
        {
            e.ToTable("EingangAusgang");
            e.HasIndex(x => x.NaechsterVersuchAm).HasFilter("\"GesendetAm\" IS NULL");
        });

    /// <summary>Vormerken. Gespeichert wird mit dem nächsten SaveChanges der Website.</summary>
    public static void EingangVormerken(this DbContext db, EingangDaten daten) =>
        db.Set<EingangAusgang>().Add(new EingangAusgang
        {
            Schluessel = daten.Schluessel,
            Art = daten.Art,
            Nutzlast = JsonSerializer.Serialize(daten, JsonSerializerOptions.Web),
        });
}
