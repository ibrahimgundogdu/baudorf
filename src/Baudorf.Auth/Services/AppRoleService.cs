using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.Auth.Services;

/// <summary>Anwendungsrollen eines Kontos + daraus abgeleitete Sicherheitsregeln (2FA-Pflicht).</summary>
public class AppRoleService(
    AuthDbContext db,
    UserManager<BaudorfUser> userManager,
    IClientCatalog clients,
    IOptions<SecurityOptions> security)
{
    public Task<List<string>> GetRolesAsync(string userId, string clientId, CancellationToken ct = default) =>
        db.UserAppRoles.Where(r => r.UserId == userId && r.ClientId == clientId)
            .Select(r => r.Rolle).OrderBy(r => r).ToListAsync(ct);

    /// <summary>
    /// Vergibt die Standardrolle der Anwendung (falls konfiguriert), wenn das Konto dort noch
    /// keine Rolle hat — z. B. bekommt ein über Property Care registriertes Konto beim ersten
    /// Besuch von baudorf.de automatisch "Investor".
    /// </summary>
    public async Task EnsureDefaultRoleAsync(string userId, ClientApp client, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(client.DefaultRole) || client.RollenVon is not null) return;
        if (await db.UserAppRoles.AnyAsync(r => r.UserId == userId && r.ClientId == client.ClientId, ct)) return;
        db.UserAppRoles.Add(new UserAppRole { UserId = userId, ClientId = client.ClientId, Rolle = client.DefaultRole });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>True, wenn das Konto wegen einer privilegierten Rolle 2FA nutzen MUSS.</summary>
    public async Task<bool> IsTwoFactorRequiredAsync(BaudorfUser user, CancellationToken ct = default)
    {
        if (await userManager.IsInRoleAsync(user, AuthRoles.IdAdmin)) return true;
        var required = security.Value.TwoFactorRequiredRoles;
        if (required.Count == 0) return false;
        return await db.UserAppRoles.AnyAsync(r => r.UserId == user.Id && required.Contains(r.Rolle), ct);
    }

    /// <summary>Darf das Konto die Anwendung überhaupt nutzen?</summary>
    public async Task<bool> HasAccessAsync(string userId, ClientApp client, CancellationToken ct = default) =>
        !client.RequireRole || (await GetRolesAsync(userId, client.RollenClientId, ct)).Count > 0;

    public IReadOnlyList<ClientApp> Clients => clients.All;
}
