using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace Baudorf.Auth.Data;

/// <summary>
/// Baudorf-ID-Konto. Enthält NUR die Kernidentität (Name, E-Mail, 2FA). Anmeldung passwortlos
/// per E-Mail-Code (+ Authenticator-Code, wenn 2FA aktiv oder Pflicht).
/// Anwendungsspezifische Daten (z. B. Investorenprofil, Off-Market-Freigabe auf baudorf.de)
/// bleiben in der jeweiligen Anwendung — verknüpft über die User-Id (= OIDC "sub").
/// </summary>
public class BaudorfUser : IdentityUser
{
    [MaxLength(80)] public string? Vorname { get; set; }
    [MaxLength(80)] public string? Nachname { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>Zeitpunkt der Zustimmung zu Datenschutz/Nutzungsbedingungen bei der Registrierung.</summary>
    public DateTimeOffset? DatenschutzAkzeptiertAm { get; set; }

    public ICollection<UserAppRole> AppRollen { get; set; } = new List<UserAppRole>();

    public string AnzeigeName =>
        string.Join(' ', new[] { Vorname, Nachname }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } n
            ? n : Email ?? UserName ?? Id;
}
