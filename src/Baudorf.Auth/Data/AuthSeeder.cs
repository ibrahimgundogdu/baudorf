using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Baudorf.Auth.Data;

public static class AuthSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AuthDbContext>();
        await db.Database.MigrateAsync();

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(AuthRoles.IdAdmin))
            await roleManager.CreateAsync(new IdentityRole(AuthRoles.IdAdmin));

        await SyncClientsAsync(services);
        await SeedFirstAdminAsync(services);
    }

    /// <summary>Konfigurierte Anwendungen ("Clients") in die OpenIddict-Tabellen übernehmen.</summary>
    private static async Task SyncClientsAsync(IServiceProvider services)
    {
        var manager = services.GetRequiredService<IOpenIddictApplicationManager>();
        var catalog = services.GetRequiredService<IClientCatalog>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("AuthSeeder");

        foreach (var client in catalog.All.Concat(catalog.Mobile))
        {
            var descriptor = new OpenIddictApplicationDescriptor
            {
                ClientId = client.ClientId,
                DisplayName = client.DisplayName,
                ConsentType = ConsentTypes.Implicit, // eigene Anwendungen → keine Zustimmungsseite
                ClientType = string.IsNullOrWhiteSpace(client.ClientSecret) ? ClientTypes.Public : ClientTypes.Confidential,
                ClientSecret = string.IsNullOrWhiteSpace(client.ClientSecret) ? null : client.ClientSecret,
                Permissions =
                {
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.EndSession,
                    Permissions.Endpoints.Token,
                    Permissions.Endpoints.Revocation,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.GrantTypes.RefreshToken,
                    Permissions.ResponseTypes.Code,
                    Permissions.Scopes.Email,
                    Permissions.Scopes.Profile,
                    Permissions.Scopes.Roles,
                    Permissions.Prefixes.Scope + Scopes.OfflineAccess
                },
                Requirements = { Requirements.Features.ProofKeyForCodeExchange }
            };
            foreach (var uri in client.RedirectUris) descriptor.RedirectUris.Add(new Uri(uri));
            foreach (var uri in client.PostLogoutRedirectUris) descriptor.PostLogoutRedirectUris.Add(new Uri(uri));

            // Anwendung zu Anwendung: nur vertrauliche Clients und nur die freigegebenen Scopes
            var maschinen = string.IsNullOrWhiteSpace(client.ClientSecret) ? [] : catalog.MaschinenScopes(client.ClientId);
            if (maschinen.Count > 0) descriptor.Permissions.Add(Permissions.GrantTypes.ClientCredentials);
            foreach (var scope in maschinen) descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);

            var existing = await manager.FindByClientIdAsync(client.ClientId);
            if (existing is null)
            {
                await manager.CreateAsync(descriptor);
                logger.LogInformation("Client {ClientId} angelegt.", client.ClientId);
            }
            else
            {
                await manager.UpdateAsync(existing, descriptor);
            }
        }
    }

    /// <summary>
    /// Nur für eine LEERE Datenbank: erstes Admin-Konto aus "Seed:*" anlegen. Bestehende Konten
    /// werden per Import (--import-users) aus baudorf.de übernommen.
    /// </summary>
    private static async Task SeedFirstAdminAsync(IServiceProvider services)
    {
        var config = services.GetRequiredService<IConfiguration>();
        var userManager = services.GetRequiredService<UserManager<BaudorfUser>>();
        var db = services.GetRequiredService<AuthDbContext>();

        // Passwortlos: das Konto meldet sich per E-Mail-Code an und richtet beim ersten
        // Login verpflichtend den Authenticator ein (IdAdmin → 2FA-Pflicht).
        var email = config["Seed:AdminEmail"];
        if (string.IsNullOrWhiteSpace(email)) return;
        if (await userManager.Users.AnyAsync()) return;

        var user = new BaudorfUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            Vorname = config["Seed:AdminVorname"],
            Nachname = config["Seed:AdminNachname"]
        };
        var result = await userManager.CreateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException("Seed-Admin: " + string.Join("; ", result.Errors.Select(e => e.Description)));

        await userManager.AddToRoleAsync(user, AuthRoles.IdAdmin);
        var catalog = services.GetRequiredService<IClientCatalog>();
        foreach (var client in catalog.All.Where(c => c.Roles.Contains("Admin")))
            db.UserAppRoles.Add(new UserAppRole { UserId = user.Id, ClientId = client.ClientId, Rolle = "Admin" });
        await db.SaveChangesAsync();
    }
}
