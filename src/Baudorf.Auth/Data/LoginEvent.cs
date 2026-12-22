using System.ComponentModel.DataAnnotations;

namespace Baudorf.Auth.Data;

/// <summary>Anmeldeprotokoll (Sicherheit/Nachvollziehbarkeit).</summary>
public class LoginEvent
{
    public long Id { get; set; }
    [MaxLength(450)] public string? UserId { get; set; }
    [MaxLength(256)] public string? Email { get; set; }
    [MaxLength(64)] public string? IpAdresse { get; set; }
    [MaxLength(512)] public string? UserAgent { get; set; }
    /// <summary>z. B. "E-Mail-Code", "E-Mail-Code+Authenticator", "E-Mail-Code+Wiederherstellungscode".</summary>
    [MaxLength(40)] public string? Methode { get; set; }
    public DateTimeOffset Zeitpunkt { get; set; } = DateTimeOffset.UtcNow;
}
