using System.Security.Claims;
using System.Security.Cryptography;
using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Auth.Services;

/// <summary>
/// Serverseitiger Speicher für Anmelde-Sitzungen. Das Cookie enthält nur noch einen zufälligen
/// Schlüssel; das Ticket liegt (verschlüsselt) in der Datenbank. Dadurch kann der Nutzer im Konto
/// alle Geräte sehen und einzelne Sitzungen sofort beenden.
/// </summary>
public class DbTicketStore(
    IServiceScopeFactory scopes,
    IDataProtectionProvider dataProtection,
    IHttpContextAccessor accessor) : ITicketStore
{
    private const string CurrentKeyItem = "Baudorf.SessionId";
    private static readonly TimeSpan LastSeenResolution = TimeSpan.FromMinutes(5);

    private readonly IDataProtector _protector = dataProtection.CreateProtector("Baudorf.Auth.Sessions.v1");

    /// <summary>Schlüssel der Sitzung des aktuellen Requests ("Dieses Gerät").</summary>
    public static string? CurrentSessionId(HttpContext http) => http.Items[CurrentKeyItem] as string;

    public Task<string> StoreAsync(AuthenticationTicket ticket) =>
        StoreAsync(ticket, accessor.HttpContext!, CancellationToken.None);

    public Task<string> StoreAsync(AuthenticationTicket ticket, CancellationToken cancellationToken) =>
        StoreAsync(ticket, accessor.HttpContext!, cancellationToken);

    public async Task<string> StoreAsync(AuthenticationTicket ticket, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var userId = ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var now = DateTimeOffset.UtcNow;

        db.UserSessions.Add(new UserSession
        {
            Id = key,
            UserId = userId,
            Ticket = Protect(ticket),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = ticket.Properties.ExpiresUtc,
            IpAdresse = httpContext?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = Truncate(httpContext?.Request.Headers.UserAgent.ToString(), 512)
        });
        await db.SaveChangesAsync(cancellationToken);

        // Abgelaufene Sitzungen dieses Kontos nebenbei entfernen.
        if (userId is not null)
            await db.UserSessions.Where(s => s.UserId == userId && s.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);

        if (httpContext is not null) httpContext.Items[CurrentKeyItem] = key;
        return key;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) =>
        RenewAsync(key, ticket, accessor.HttpContext!, CancellationToken.None);

    public Task RenewAsync(string key, AuthenticationTicket ticket, CancellationToken cancellationToken) =>
        RenewAsync(key, ticket, accessor.HttpContext!, cancellationToken);

    public async Task RenewAsync(string key, AuthenticationTicket ticket, HttpContext httpContext, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var bytes = Protect(ticket);
        var expires = ticket.Properties.ExpiresUtc;
        var now = DateTimeOffset.UtcNow;
        await db.UserSessions.Where(s => s.Id == key).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.Ticket, bytes)
            .SetProperty(s => s.ExpiresAt, expires)
            .SetProperty(s => s.LastSeenAt, now), cancellationToken);
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key) =>
        RetrieveAsync(key, accessor.HttpContext!, CancellationToken.None);

    public Task<AuthenticationTicket?> RetrieveAsync(string key, CancellationToken cancellationToken) =>
        RetrieveAsync(key, accessor.HttpContext!, cancellationToken);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var session = await db.UserSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == key, cancellationToken);
        if (session is null) return null;

        var now = DateTimeOffset.UtcNow;
        if (session.ExpiresAt is { } exp && exp < now)
        {
            await db.UserSessions.Where(s => s.Id == key).ExecuteDeleteAsync(cancellationToken);
            return null;
        }

        if (now - session.LastSeenAt > LastSeenResolution)
        {
            var ip = httpContext?.Connection.RemoteIpAddress?.ToString();
            await db.UserSessions.Where(s => s.Id == key).ExecuteUpdateAsync(u => u
                .SetProperty(s => s.LastSeenAt, now)
                .SetProperty(s => s.IpAdresse, ip), cancellationToken);
        }

        if (httpContext is not null) httpContext.Items[CurrentKeyItem] = key;
        try
        {
            return TicketSerializer.Default.Deserialize(_protector.Unprotect(session.Ticket));
        }
        catch (CryptographicException)
        {
            return null; // Schlüssel rotiert/verloren → neu anmelden
        }
    }

    public Task RemoveAsync(string key) => RemoveAsync(key, accessor.HttpContext!, CancellationToken.None);

    public Task RemoveAsync(string key, CancellationToken cancellationToken) =>
        RemoveAsync(key, accessor.HttpContext!, cancellationToken);

    public async Task RemoveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        await db.UserSessions.Where(s => s.Id == key).ExecuteDeleteAsync(cancellationToken);
    }

    private byte[] Protect(AuthenticationTicket ticket) => _protector.Protect(TicketSerializer.Default.Serialize(ticket));

    private static string? Truncate(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
