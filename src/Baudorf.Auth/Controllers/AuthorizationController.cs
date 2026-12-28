using System.Collections.Immutable;
using System.Security.Claims;
using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Baudorf.Auth.Controllers;

/// <summary>
/// OpenID-Connect-Endpunkte (Passthrough-Modus von OpenIddict): Anmeldung, Token-Ausgabe,
/// Benutzerinfo und zentrale Abmeldung für alle Baudorf-Anwendungen.
/// </summary>
public class AuthorizationController(
    UserManager<BaudorfUser> userManager,
    SignInManager<BaudorfUser> signInManager,
    IOpenIddictAuthorizationManager authorizationManager,
    IClientCatalog clients,
    AppRoleService appRoles,
    ILogger<AuthorizationController> logger) : Controller
{
    [HttpGet("~/connect/authorize"), HttpPost("~/connect/authorize")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Authorize()
    {
        var request = HttpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("OpenID-Connect-Anfrage fehlt.");

        // Aktuelle Anfrage-URL (mit allen OIDC-Parametern) → Rücksprung nach Login/2FA-Einrichtung.
        var selfUrl = Request.PathBase + Request.Path + QueryString.Create(
            Request.HasFormContentType ? Request.Form.ToList() : Request.Query.ToList());

        var result = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var forceLogin = request.HasPromptValue(PromptValues.Login);

        if (!result.Succeeded || forceLogin)
        {
            if (request.HasPromptValue(PromptValues.None))
                return Forbid(ErrorResult(Errors.LoginRequired, "Der Benutzer ist nicht angemeldet."),
                    OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

            // prompt=login: einmalig erzwingen, ohne Endlosschleife (Parameter für den Rücksprung entfernen).
            var redirect = forceLogin
                ? Request.PathBase + Request.Path + QueryString.Create(
                    (Request.HasFormContentType ? Request.Form.ToList() : Request.Query.ToList())
                    .Where(p => p.Key != Parameters.Prompt))
                : selfUrl;
            if (forceLogin) await signInManager.SignOutAsync();

            // prompt=create ("Registrieren" auf baudorf.de): direkt zur Kontoanlage, danach weiter wie gewohnt.
            if (!result.Succeeded && request.HasPromptValue(PromptValues.Create))
                return RedirectToPage("/Account/Register", new
                {
                    returnUrl = Request.PathBase + Request.Path + QueryString.Create(
                        (Request.HasFormContentType ? Request.Form.ToList() : Request.Query.ToList())
                        .Where(p => p.Key != Parameters.Prompt))
                });

            return Challenge(new AuthenticationProperties { RedirectUri = redirect },
                IdentityConstants.ApplicationScheme);
        }

        var user = await userManager.GetUserAsync(result.Principal!);
        if (user is null || !await signInManager.CanSignInAsync(user) || await userManager.IsLockedOutAsync(user))
        {
            await signInManager.SignOutAsync();
            return Challenge(new AuthenticationProperties { RedirectUri = selfUrl }, IdentityConstants.ApplicationScheme);
        }

        var client = clients.Find(request.ClientId)
            ?? throw new InvalidOperationException($"Client '{request.ClientId}' ist nicht konfiguriert.");

        // Privilegierte Rolle (Admin) ohne aktive 2FA → zuerst Authenticator einrichten.
        if (!user.TwoFactorEnabled && await appRoles.IsTwoFactorRequiredAsync(user))
            return RedirectToPage("/Account/Manage/EnableAuthenticator", new { returnUrl = selfUrl, pflicht = true });

        await appRoles.EnsureDefaultRoleAsync(user.Id, client);
        if (!await appRoles.HasAccessAsync(user.Id, client))
        {
            logger.LogWarning("Zugriff verweigert: {Email} hat keine Rolle in {Client}.", user.Email, client.ClientId);
            return RedirectToPage("/Account/AccessDenied", new { app = client.DisplayName });
        }

        var identity = await BuildIdentityAsync(user, client, request.GetScopes());

        // Dauerhafte Autorisierung (implizite Zustimmung) wiederverwenden oder anlegen —
        // ermöglicht das gezielte Widerrufen von Refresh-Tokens pro Konto/Anwendung.
        object? authorization = null;
        await foreach (var a in authorizationManager.FindAsync(
            subject: user.Id, client: await GetApplicationIdAsync(request.ClientId!),
            status: Statuses.Valid, type: AuthorizationTypes.Permanent, scopes: identity.GetScopes()))
        {
            authorization = a;
            break;
        }
        authorization ??= await authorizationManager.CreateAsync(
            identity: identity,
            subject: user.Id,
            client: (await GetApplicationIdAsync(request.ClientId!))!,
            type: AuthorizationTypes.Permanent,
            scopes: identity.GetScopes());
        identity.SetAuthorizationId(await authorizationManager.GetIdAsync(authorization));

        return SignIn(new ClaimsPrincipal(identity), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [HttpPost("~/connect/token"), IgnoreAntiforgeryToken, Produces("application/json")]
    public async Task<IActionResult> Exchange()
    {
        var request = HttpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("OpenID-Connect-Anfrage fehlt.");

        if (request.IsClientCredentialsGrantType()) return MaschinenToken(request);

        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
            throw new InvalidOperationException("Grant-Typ wird nicht unterstützt.");

        var result = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var userId = result.Principal?.GetClaim(Claims.Subject);
        var user = userId is null ? null : await userManager.FindByIdAsync(userId);

        // Konto gelöscht/gesperrt seit Ausstellung? → Token nicht mehr erneuern.
        if (user is null || !await signInManager.CanSignInAsync(user) || await userManager.IsLockedOutAsync(user))
            return Forbid(ErrorResult(Errors.InvalidGrant, "Das Konto ist nicht mehr zur Anmeldung berechtigt."),
                OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        var client = clients.Find(request.ClientId);
        if (client is null || !await appRoles.HasAccessAsync(user.Id, client))
            return Forbid(ErrorResult(Errors.InvalidGrant, "Kein Zugriff auf diese Anwendung."),
                OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        // Claims frisch aufbauen → geänderte Rollen/Namen greifen beim nächsten Refresh.
        var identity = await BuildIdentityAsync(user, client, result.Principal!.GetScopes());
        identity.SetAuthorizationId(result.Principal!.GetAuthorizationId());

        return SignIn(new ClaimsPrincipal(identity), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// Token für eine Anwendung ohne Benutzer (z. B. Website → CRM-Eingang). Geheimnis und erlaubte Scopes
    /// hat OpenIddict bereits geprüft. Enthält keine Personendaten und keine Rollen.
    /// </summary>
    private IActionResult MaschinenToken(OpenIddictRequest request)
    {
        var scopes = request.GetScopes();
        if (scopes.Length == 0 || scopes.Any(s => !Maschinenzugang.Empfaenger.ContainsKey(s)))
            return Forbid(ErrorResult(Errors.InvalidScope, "Dieser Scope ist ohne Benutzer nicht erlaubt."),
                OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, request.ClientId);
        identity.SetScopes(scopes);
        identity.SetResources(scopes.Select(s => Maschinenzugang.Empfaenger[s]).Distinct());
        identity.SetDestinations(_ => [Destinations.AccessToken]);
        return SignIn(new ClaimsPrincipal(identity), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [Authorize(AuthenticationSchemes = OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)]
    [HttpGet("~/connect/userinfo"), HttpPost("~/connect/userinfo"), IgnoreAntiforgeryToken, Produces("application/json")]
    public async Task<IActionResult> UserInfo()
    {
        var user = await userManager.FindByIdAsync(User.GetClaim(Claims.Subject) ?? string.Empty);
        if (user is null)
            return Challenge(new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidToken,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "Konto existiert nicht mehr."
            }), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [Claims.Subject] = user.Id };
        if (User.HasScope(Scopes.Profile))
        {
            claims[Claims.Name] = user.AnzeigeName;
            if (user.Vorname is not null) claims[Claims.GivenName] = user.Vorname;
            if (user.Nachname is not null) claims[Claims.FamilyName] = user.Nachname;
        }
        if (User.HasScope(Scopes.Email))
        {
            claims[Claims.Email] = user.Email ?? string.Empty;
            claims[Claims.EmailVerified] = user.EmailConfirmed;
        }
        if (User.HasScope(Scopes.Roles))
            claims[Claims.Role] = User.GetClaims(Claims.Role).ToArray();

        return Ok(claims);
    }

    /// <summary>
    /// Zentrale Abmeldung. Erster Aufruf: Baudorf-ID-Sitzung beenden und die Abmelde-Seite zeigen,
    /// die alle Anwendungen per Front-Channel abmeldet. Zweiter Aufruf (fc=1): zurück zur Anwendung.
    /// </summary>
    [HttpGet("~/connect/logout"), HttpPost("~/connect/logout"), IgnoreAntiforgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();

        var parameters = (Request.HasFormContentType ? Request.Form.ToList() : Request.Query.ToList());
        if (Request.Query["fc"] != "1" && clients.All.Any(c => !string.IsNullOrWhiteSpace(c.FrontChannelLogoutUri)))
        {
            var next = QueryHelpers.AddQueryString(Request.PathBase + Request.Path + QueryString.Create(
                parameters.Where(p => p.Key != "fc")), "fc", "1");
            return RedirectToPage("/Account/LoggedOut", new { next });
        }

        return SignOut(new AuthenticationProperties { RedirectUri = "/" },
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    // ---------------------------------------------------------------------------------------

    private async Task<ClaimsIdentity> BuildIdentityAsync(BaudorfUser user, ClientApp client, ImmutableArray<string> scopes)
    {
        var identity = new ClaimsIdentity(
            authenticationType: TokenValidationParameters.DefaultAuthenticationType,
            nameType: Claims.Name,
            roleType: Claims.Role);

        identity.SetClaim(Claims.Subject, user.Id)
                .SetClaim(Claims.Email, user.Email)
                .SetClaim(Claims.EmailVerified, user.EmailConfirmed)
                .SetClaim(Claims.Name, user.AnzeigeName)
                .SetClaim(Claims.GivenName, user.Vorname)
                .SetClaim(Claims.FamilyName, user.Nachname)
                .SetClaims(Claims.Role, [.. await appRoles.GetRolesAsync(user.Id, client.RollenClientId)]);

        // "amr": Anwendungen sehen, ob die Anmeldung mit zweitem Faktor geschützt ist.
        identity.SetClaims(Claims.AuthenticationMethodReference,
            user.TwoFactorEnabled ? ["otp", "mfa"] : ["otp"]);

        identity.SetScopes(scopes);
        // Apps rufen mit dem Zugriffstoken eine API auf: Empfänger setzen und den zweiten Faktor mitgeben,
        // weil die API (anders als die Portale) kein Identitätstoken sieht.
        var api = !string.IsNullOrWhiteSpace(client.ApiEmpfaenger);
        if (api) identity.SetResources(client.ApiEmpfaenger!);
        identity.SetDestinations(c => api && c.Type == Claims.AuthenticationMethodReference
            ? [Destinations.AccessToken, Destinations.IdentityToken]
            : GetDestinations(c));
        return identity;
    }

    private static IEnumerable<string> GetDestinations(Claim claim)
    {
        switch (claim.Type)
        {
            case Claims.Name or Claims.GivenName or Claims.FamilyName:
                yield return Destinations.AccessToken;
                if (claim.Subject!.HasScope(Scopes.Profile)) yield return Destinations.IdentityToken;
                yield break;

            case Claims.Email or Claims.EmailVerified:
                yield return Destinations.AccessToken;
                if (claim.Subject!.HasScope(Scopes.Email)) yield return Destinations.IdentityToken;
                yield break;

            case Claims.Role:
                yield return Destinations.AccessToken;
                if (claim.Subject!.HasScope(Scopes.Roles)) yield return Destinations.IdentityToken;
                yield break;

            case Claims.AuthenticationMethodReference:
                yield return Destinations.IdentityToken;
                yield break;

            // Interne Identity-Claims nie herausgeben.
            case "AspNet.Identity.SecurityStamp":
                yield break;

            default:
                yield return Destinations.AccessToken;
                yield break;
        }
    }

    private async Task<string?> GetApplicationIdAsync(string clientId)
    {
        var apps = HttpContext.RequestServices.GetRequiredService<IOpenIddictApplicationManager>();
        var app = await apps.FindByClientIdAsync(clientId);
        return app is null ? null : await apps.GetIdAsync(app);
    }

    private static AuthenticationProperties ErrorResult(string error, string description) =>
        new(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description
        });
}
