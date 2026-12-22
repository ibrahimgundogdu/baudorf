using System.ComponentModel.DataAnnotations;

namespace Baudorf.Auth.Data;

/// <summary>Protokoll der Verwaltungsaktionen im ID-Adminbereich (wer hat wann was an welchem Konto geändert).</summary>
public class AuditEvent
{
    public long Id { get; set; }
    public DateTimeOffset Zeitpunkt { get; set; } = DateTimeOffset.UtcNow;

    [MaxLength(450)] public string? ActorId { get; set; }
    [MaxLength(256)] public string? ActorEmail { get; set; }

    [MaxLength(450)] public string? TargetUserId { get; set; }
    [MaxLength(256)] public string? TargetEmail { get; set; }

    /// <summary>z. B. "Rollen geändert", "Gesperrt", "2FA zurückgesetzt", "Eingeladen", "Gelöscht".</summary>
    [MaxLength(60)] public string Aktion { get; set; } = string.Empty;
    [MaxLength(1000)] public string? Details { get; set; }
    [MaxLength(64)] public string? IpAdresse { get; set; }
}
