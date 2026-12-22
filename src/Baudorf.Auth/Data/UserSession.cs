using System.ComponentModel.DataAnnotations;

namespace Baudorf.Auth.Data;

/// <summary>
/// Serverseitige Anmeldesitzung (Cookie-Ticket-Store). Ermöglicht die Liste
/// "Aktive Sitzungen" im Konto und das gezielte Abmelden einzelner Geräte.
/// </summary>
public class UserSession
{
    /// <summary>Zufälliger Schlüssel — steht (verschlüsselt) im Anmelde-Cookie.</summary>
    [MaxLength(64)] public string Id { get; set; } = string.Empty;

    [MaxLength(450)] public string? UserId { get; set; }

    /// <summary>Per Data Protection geschütztes, serialisiertes Authentication-Ticket.</summary>
    public byte[] Ticket { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAt { get; set; }

    [MaxLength(64)] public string? IpAdresse { get; set; }
    [MaxLength(512)] public string? UserAgent { get; set; }
}
