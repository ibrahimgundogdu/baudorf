using Baudorf.Auth.Services;

namespace Baudorf.Auth.Pages.Admin;

/// <summary>
/// Anzeige gespeicherter Protokollwerte (deutsch in der Datenbank) in der aktuellen Sprache.
/// Die gespeicherten Werte selbst bleiben unverändert.
/// </summary>
public static class AdminTexte
{
    private static readonly Dictionary<string, string> Aktionen = new()
    {
        ["Profil geändert"] = "Profile changed",
        ["Rollen geändert"] = "Roles changed",
        ["Gesperrt"] = "Locked",
        ["Entsperrt"] = "Unlocked",
        ["2FA zurückgesetzt"] = "2FA reset",
        ["Sitzungen beendet"] = "Sessions ended",
        ["Gelöscht"] = "Deleted",
        ["Eingeladen"] = "Invited",
    };

    private static readonly Dictionary<string, string> Methoden = new()
    {
        [SignInFlow.MethodEmail] = "Email code",
        [SignInFlow.MethodAuthenticator] = "Email code + authenticator",
        [SignInFlow.MethodRecovery] = "Email code + recovery code",
    };

    public static string Aktion(string? de) =>
        de is null ? "" : Sprache.IstEn && Aktionen.TryGetValue(de, out var en) ? en : de;

    public static string Methode(string? de) =>
        de is null ? "" : Sprache.IstEn && Methoden.TryGetValue(de, out var en) ? en : de;

    /// <summary>Details wie "Vorname, Nachname" oder "3 Sitzung(en)" grob übersetzen.</summary>
    public static string? Details(string? de)
    {
        if (de is null || !Sprache.IstEn) return de;
        return de.Replace("Sitzung(en)", "session(s)")
                 .Replace("Vorname", "First name")
                 .Replace("Nachname", "Last name")
                 .Replace("E-Mail ", "Email ")
                 .Replace("ID-Administrator", "ID administrator");
    }
}
