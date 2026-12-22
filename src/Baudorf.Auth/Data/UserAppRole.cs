using System.ComponentModel.DataAnnotations;

namespace Baudorf.Auth.Data;

/// <summary>
/// Rolle eines Benutzers in GENAU EINER Anwendung (z. B. baudorf-web/Admin, crm/Vertrieb).
/// Wird beim Ausstellen der Tokens als "role"-Claim nur für die anfragende Anwendung mitgegeben.
/// </summary>
public class UserAppRole
{
    public int Id { get; set; }

    [MaxLength(450)] public string UserId { get; set; } = string.Empty;
    public BaudorfUser? User { get; set; }

    /// <summary>OIDC-Client-Id der Anwendung (siehe Konfiguration "Clients").</summary>
    [MaxLength(100)] public string ClientId { get; set; } = string.Empty;

    [MaxLength(60)] public string Rolle { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
