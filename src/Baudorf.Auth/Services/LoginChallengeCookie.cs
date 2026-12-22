using Microsoft.AspNetCore.DataProtection;

namespace Baudorf.Auth.Services;

/// <summary>Zustand zwischen "E-Mail eingeben" und "Code eingeben" (kurzlebig, verschlüsselt).</summary>
public record LoginChallengeState(Guid ChallengeId, string Email, bool IsRegistration);

/// <summary>
/// Hält die laufende Code-Anforderung in einem verschlüsselten, kurzlebigen Cookie —
/// nicht in der URL, damit Links nicht geteilt oder protokolliert werden können.
/// </summary>
public class LoginChallengeCookie(IDataProtectionProvider dp)
{
    private const string CookieName = ".BaudorfID.Code";
    private readonly IDataProtector _protector = dp.CreateProtector("Baudorf.Auth.LoginChallenge.v1");

    public void Set(HttpContext http, LoginChallengeState state)
    {
        var payload = $"{state.ChallengeId:N}|{(state.IsRegistration ? 1 : 0)}|{state.Email}";
        http.Response.Cookies.Append(CookieName, _protector.Protect(payload), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Expires = DateTimeOffset.UtcNow + EmailLoginService.CodeLifetime + TimeSpan.FromMinutes(5)
        });
    }

    public LoginChallengeState? Get(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(CookieName, out var raw) || string.IsNullOrEmpty(raw)) return null;
        try
        {
            var parts = _protector.Unprotect(raw).Split('|', 3);
            return parts.Length == 3 && Guid.TryParseExact(parts[0], "N", out var id)
                ? new LoginChallengeState(id, parts[2], parts[1] == "1")
                : null;
        }
        catch
        {
            return null; // manipuliert oder Schlüssel rotiert → neu anfordern
        }
    }

    public void Clear(HttpContext http) =>
        http.Response.Cookies.Delete(CookieName, new CookieOptions { Secure = true, SameSite = SameSiteMode.Lax });
}
