using System.Security.Claims;
using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Baudorf.Auth.Services;

/// <summary>
/// Abschluss der Anmeldung nach bestätigtem E-Mail-Code:
/// <list type="bullet">
///   <item>Authenticator aktiv → Zwischenschritt (Identity-"TwoFactorUserId"-Cookie) → Authenticator-Code.</item>
///   <item>sonst → direkt anmelden. Konten mit 2FA-Pflicht (Admin) werden anschließend zur
///         Einrichtung des Authenticators geleitet.</item>
/// </list>
/// </summary>
public class SignInFlow(
    SignInManager<BaudorfUser> signInManager,
    UserManager<BaudorfUser> userManager,
    AppRoleService appRoles,
    AuthDbContext db,
    IHttpContextAccessor accessor)
{
    public const string MethodEmail = "E-Mail-Code";
    public const string MethodAuthenticator = "E-Mail-Code+Authenticator";
    public const string MethodRecovery = "E-Mail-Code+Wiederherstellungscode";

    private HttpContext Http => accessor.HttpContext ?? throw new InvalidOperationException("Kein HttpContext.");

    /// <summary>
    /// Merkt sich das Konto für den Authenticator-Schritt. Gleiches Format wie der interne
    /// Zwischenschritt von <see cref="SignInManager{TUser}"/> — dadurch funktionieren
    /// <c>TwoFactorAuthenticatorSignInAsync</c>/<c>TwoFactorRecoveryCodeSignInAsync</c> unverändert
    /// (inkl. Fehlversuchszählung und Sperre).
    /// </summary>
    public Task BeginAuthenticatorStepAsync(BaudorfUser user)
    {
        var identity = new ClaimsIdentity(IdentityConstants.TwoFactorUserIdScheme);
        identity.AddClaim(new Claim(ClaimTypes.Name, user.Id));
        return Http.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, new ClaimsPrincipal(identity));
    }

    /// <summary>Anmeldung nur mit E-Mail-Code (kein Authenticator eingerichtet).</summary>
    public async Task SignInWithEmailCodeAsync(BaudorfUser user, bool persistent)
    {
        await signInManager.SignInWithClaimsAsync(user, persistent, [new Claim("amr", "otp")]);
        await RecordAsync(user, MethodEmail);
    }

    /// <summary>Muss das Konto (Admin/IdAdmin) den Authenticator noch einrichten?</summary>
    public async Task<bool> MustEnrollAuthenticatorAsync(BaudorfUser user) =>
        !user.TwoFactorEnabled && await appRoles.IsTwoFactorRequiredAsync(user);

    public async Task RecordAsync(BaudorfUser user, string method)
    {
        user.LastLoginAt = DateTimeOffset.UtcNow;
        await userManager.UpdateAsync(user);

        db.LoginEvents.Add(new LoginEvent
        {
            UserId = user.Id,
            Email = user.Email,
            IpAdresse = Http.Connection.RemoteIpAddress?.ToString(),
            UserAgent = Truncate(Http.Request.Headers.UserAgent.ToString(), 512),
            Methode = method
        });
        await db.SaveChangesAsync();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
