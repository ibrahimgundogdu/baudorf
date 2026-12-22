using System.ComponentModel.DataAnnotations;

namespace Baudorf.Auth.Data;

/// <summary>
/// Einmal-Code für die passwortlose Anmeldung per E-Mail ("Challenge").
/// Der Code selbst wird nie gespeichert — nur sein Hash. Gültig 10 Minuten, höchstens
/// 5 Versuche, nur einmal verwendbar.
/// Bei einer Registrierung stehen die Formulardaten hier, bis der Code bestätigt ist —
/// das Konto entsteht erst NACH dem Nachweis, dass die E-Mail-Adresse dem Nutzer gehört.
/// </summary>
public class EmailLoginCode
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Normalisierte (kleingeschriebene) Zieladresse.</summary>
    [MaxLength(256)] public string Email { get; set; } = string.Empty;

    /// <summary>Bestehendes Konto — null bei unbekannter Adresse oder Registrierung.</summary>
    [MaxLength(450)] public string? UserId { get; set; }

    [MaxLength(128)] public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public int Attempts { get; set; }

    [MaxLength(64)] public string? IpAdresse { get; set; }

    // --- Registrierung (nur gesetzt, wenn die Challenge aus dem Registrierungsformular stammt)
    public bool IsRegistration { get; set; }
    [MaxLength(80)] public string? Vorname { get; set; }
    [MaxLength(80)] public string? Nachname { get; set; }
    public DateTimeOffset? DatenschutzAkzeptiertAm { get; set; }
}
