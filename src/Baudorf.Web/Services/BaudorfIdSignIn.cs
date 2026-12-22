using System.Security.Claims;
using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;

namespace Baudorf.Web.Services;

/// <summary>Einstellungen für die Anmeldung über Baudorf ID (auth.baudorf.de).</summary>
public class BaudorfIdOptions
{
    public const string SectionName = "BaudorfId";
    public const string Scheme = "BaudorfID";

    public string Authority { get; set; } = "https://auth.baudorf.de";
    public string ClientId { get; set; } = "baudorf-web";

    /// <summary>NUR in appsettings.Production.json / Development.json, nie im Repo.</summary>
    public string? ClientSecret { get; set; }

    public string ManageUrl => Authority.TrimEnd('/') + "/Account/Manage";
}

/// <summary>
/// Verbindet die Baudorf-ID-Identität (sub) mit dem lokalen <see cref="ApplicationUser"/>.
/// Lokal bleiben nur Daten, die baudorf.de selbst gehören: Investorenprofil, Off-Market-Freigabe,
/// Merkliste. Rollen (Admin/Redakteur/Investor) kommen bei jeder Anmeldung aus Baudorf ID.
/// </summary>
public class BaudorfIdSignIn(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ILogger<BaudorfIdSignIn> logger)
{
    public const string ProfilPfad = "/Identity/Account/Register";

    public async Task OnTokenValidatedAsync(TokenValidatedContext ctx)
    {
        var token = ctx.Principal ?? throw new InvalidOperationException("Kein Principal.");
        var sub = token.FindFirstValue("sub");
        var email = token.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(sub) || string.IsNullOrWhiteSpace(email))
        {
            ctx.Fail("Baudorf ID hat keine Kennung oder E-Mail geliefert.");
            return;
        }

        var user = await FindOrCreateAsync(sub, email, token);
        if (user is null)
        {
            ctx.Fail("Lokales Konto konnte nicht angelegt werden.");
            return;
        }

        await SyncRolesAsync(user, token.FindAll("role").Select(c => c.Value));

        // Lokales Identity-Cookie statt des OIDC-Principals: der restliche Code (UserManager,
        // Rollen, Off-Market-Gating) arbeitet unverändert mit der lokalen Benutzer-Id.
        var principal = await signInManager.CreateUserPrincipalAsync(user);
        var identity = (ClaimsIdentity)principal.Identity!;
        foreach (var amr in token.FindAll("amr")) identity.AddClaim(new Claim("amr", amr.Value));
        ctx.Principal = principal;

        var props = ctx.Properties!;
        props.IsPersistent = true;
        var idToken = ctx.TokenEndpointResponse?.IdToken ?? ctx.ProtocolMessage?.IdToken;
        if (!string.IsNullOrEmpty(idToken))
            props.StoreTokens([new AuthenticationToken { Name = "id_token", Value = idToken }]); // für die Abmeldung

        // Neue Investoren: Profil (Telefon, Investorentyp …) einmalig auf baudorf.de vervollständigen.
        var ziel = props.RedirectUri;
        if (!IstPersonal(principal) && user.AgbAkzeptiertAm is null
            && (ziel is null || !ziel.StartsWith(ProfilPfad, StringComparison.OrdinalIgnoreCase)))
        {
            props.RedirectUri = ProfilPfad + (string.IsNullOrEmpty(ziel) ? "" : "?returnUrl=" + Uri.EscapeDataString(ziel));
        }
    }

    public static bool IstPersonal(ClaimsPrincipal p) => p.IsInRole(Roles.Admin) || p.IsInRole(Roles.Redakteur);

    private async Task<ApplicationUser?> FindOrCreateAsync(string sub, string email, ClaimsPrincipal token)
    {
        var name = token.FindFirstValue("name");
        if (string.IsNullOrWhiteSpace(name))
            name = $"{token.FindFirstValue("given_name")} {token.FindFirstValue("family_name")}".Trim();

        var user = await userManager.FindByLoginAsync(BaudorfIdOptions.Scheme, sub);
        if (user is null)
        {
            // Bestehendes Konto (z. B. aus der Zeit vor Baudorf ID) über die E-Mail verknüpfen.
            // Sicher, weil Baudorf ID die Adresse per Code bestätigt hat.
            user = await userManager.FindByEmailAsync(email);
            if (user is null)
            {
                user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    AnzeigeName = string.IsNullOrWhiteSpace(name) ? null : name,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                var created = await userManager.CreateAsync(user);
                if (!created.Succeeded)
                {
                    logger.LogError("Konto für {Sub} nicht angelegt: {Fehler}", sub,
                        string.Join("; ", created.Errors.Select(e => e.Description)));
                    return null;
                }
                logger.LogInformation("Neues Konto über Baudorf ID: {UserId}", user.Id);
            }

            var linked = await userManager.AddLoginAsync(user, new UserLoginInfo(BaudorfIdOptions.Scheme, sub, "Baudorf ID"));
            if (!linked.Succeeded)
            {
                logger.LogError("Baudorf-ID-Verknüpfung für {UserId} fehlgeschlagen.", user.Id);
                return null;
            }
        }

        // Stammdaten aus Baudorf ID übernehmen (dort gepflegt).
        var changed = false;
        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            user.Email = email; user.NormalizedEmail = userManager.NormalizeEmail(email);
            user.UserName = email; user.NormalizedUserName = userManager.NormalizeName(email);
            changed = true;
        }
        if (!user.EmailConfirmed) { user.EmailConfirmed = true; changed = true; }
        if (!string.IsNullOrWhiteSpace(name) && user.AnzeigeName != name) { user.AnzeigeName = name; changed = true; }
        if (changed) await userManager.UpdateAsync(user);

        return user;
    }

    private async Task SyncRolesAsync(ApplicationUser user, IEnumerable<string> tokenRoles)
    {
        var soll = tokenRoles.Where(r => Roles.All.Contains(r)).ToHashSet(StringComparer.Ordinal);
        var ist = (await userManager.GetRolesAsync(user)).ToHashSet(StringComparer.Ordinal);

        var neu = soll.Except(ist).ToList();
        var weg = ist.Except(soll).ToList();
        if (neu.Count > 0) await userManager.AddToRolesAsync(user, neu);
        if (weg.Count > 0) await userManager.RemoveFromRolesAsync(user, weg);
        if (neu.Count + weg.Count > 0)
            logger.LogInformation("Rollen von {UserId} aus Baudorf ID: {Rollen}", user.Id, string.Join(",", soll));
    }
}
