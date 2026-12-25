using Baudorf.Auth.Data;
using Baudorf.Shared.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Baudorf.Auth.Services;

/// <summary>
/// Benutzerverwaltung für ID-Administratoren. Alle Änderungen laufen hierüber, werden geprüft
/// (kein Selbst-Aussperren, letzter ID-Admin bleibt) und im <see cref="AuditEvent"/>-Protokoll vermerkt.
/// </summary>
public class AdminUserService(
    AuthDbContext db,
    UserManager<BaudorfUser> userManager,
    IClientCatalog clients,
    IOptions<SecurityOptions> security,
    IOpenIddictTokenManager tokens,
    IEmailService email,
    AuthMailTemplates mails,
    IHttpContextAccessor http,
    ILogger<AdminUserService> logger)
{
    public const int PageSize = 25;

    public enum Filter { Alle, Admins, Gesperrt, OhneRolle }

    public record Row(BaudorfUser User, bool IsIdAdmin, IReadOnlyList<UserAppRole> Rollen, bool Gesperrt);
    public record Counts(int Alle, int Admins, int Gesperrt, int OhneRolle);
    public record ListResult(IReadOnlyList<Row> Rows, int Total, int Page, int Pages, Counts Counts);
    public record Result(bool Ok, string? Error = null)
    {
        public static Result Success => new(true);
        public static Result Fail(string error) => new(false, error);
    }

    // ---------------------------------------------------------------- Lesen

    public async Task<ListResult> ListAsync(string? q, Filter filter, int page, string? app = null, string? role = null, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var adminIds = IdAdminIdsQuery();
        var required = security.Value.TwoFactorRequiredRoles;

        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = $"%{q.Trim()}%";
            users = users.Where(u => EF.Functions.ILike(u.Email!, term)
                                     || EF.Functions.ILike((u.Vorname ?? "") + " " + (u.Nachname ?? ""), term));
        }

        if (!string.IsNullOrWhiteSpace(app))
            users = string.IsNullOrWhiteSpace(role)
                ? users.Where(u => u.AppRollen.Any(r => r.ClientId == app))
                : users.Where(u => u.AppRollen.Any(r => r.ClientId == app && r.Rolle == role));

        IQueryable<BaudorfUser> Apply(IQueryable<BaudorfUser> src, Filter f) => f switch
        {
            Filter.Admins => src.Where(u => adminIds.Contains(u.Id) || u.AppRollen.Any(r => required.Contains(r.Rolle))),
            Filter.Gesperrt => src.Where(u => u.LockoutEnd != null && u.LockoutEnd > now),
            Filter.OhneRolle => src.Where(u => !u.AppRollen.Any() && !adminIds.Contains(u.Id)),
            _ => src
        };

        var counts = new Counts(
            await users.CountAsync(ct),
            await Apply(users, Filter.Admins).CountAsync(ct),
            await Apply(users, Filter.Gesperrt).CountAsync(ct),
            await Apply(users, Filter.OhneRolle).CountAsync(ct));

        var filtered = Apply(users, filter);
        var total = filter switch
        {
            Filter.Admins => counts.Admins, Filter.Gesperrt => counts.Gesperrt,
            Filter.OhneRolle => counts.OhneRolle, _ => counts.Alle
        };
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, pages);

        var list = await filtered
            .Include(u => u.AppRollen)
            .OrderByDescending(u => u.LastLoginAt ?? u.CreatedAt)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .ToListAsync(ct);
        var ids = list.Select(u => u.Id).ToList();
        var admins = await adminIds.Where(id => ids.Contains(id)).ToListAsync(ct);

        var rows = list.Select(u => new Row(u, admins.Contains(u.Id),
            u.AppRollen.OrderBy(r => r.ClientId).ThenBy(r => r.Rolle).ToList(),
            u.LockoutEnd is { } end && end > now)).ToList();
        return new ListResult(rows, total, page, pages, counts);
    }

    /// <summary>Anzahl Konten je Anwendung und Rolle (für die Anwendungsübersicht).</summary>
    public async Task<Dictionary<(string Client, string Rolle), int>> RoleCountsAsync(CancellationToken ct = default) =>
        (await db.UserAppRoles.GroupBy(r => new { r.ClientId, r.Rolle })
            .Select(g => new { g.Key.ClientId, g.Key.Rolle, N = g.Count() }).ToListAsync(ct))
        .ToDictionary(x => (x.ClientId, x.Rolle), x => x.N);

    /// <summary>Anzahl verschiedener Konten mit mindestens einer Rolle je Anwendung.</summary>
    public async Task<Dictionary<string, int>> UsersPerClientAsync(CancellationToken ct = default) =>
        (await db.UserAppRoles.GroupBy(r => r.ClientId)
            .Select(g => new { g.Key, N = g.Select(r => r.UserId).Distinct().Count() }).ToListAsync(ct))
        .ToDictionary(x => x.Key, x => x.N);

    public Task<int> IdAdminCountAsync(CancellationToken ct = default) => IdAdminIdsQuery().CountAsync(ct);

    public async Task<BaudorfUser?> FindAsync(string id, CancellationToken ct = default) =>
        await db.Users.Include(u => u.AppRollen).FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<bool> IsIdAdminAsync(string userId, CancellationToken ct = default) =>
        IdAdminIdsQuery().ContainsAsync(userId, ct);

    public Task<int> ActiveSessionCountAsync(string userId, CancellationToken ct = default) =>
        db.UserSessions.CountAsync(s => s.UserId == userId && (s.ExpiresAt == null || s.ExpiresAt > DateTimeOffset.UtcNow), ct);

    public Task<List<LoginEvent>> RecentLoginsAsync(string userId, int take = 8, CancellationToken ct = default) =>
        db.LoginEvents.AsNoTracking().Where(e => e.UserId == userId)
            .OrderByDescending(e => e.Zeitpunkt).Take(take).ToListAsync(ct);

    public Task<List<AuditEvent>> RecentAuditAsync(string userId, int take = 8, CancellationToken ct = default) =>
        db.AuditEvents.AsNoTracking().Where(e => e.TargetUserId == userId)
            .OrderByDescending(e => e.Zeitpunkt).Take(take).ToListAsync(ct);

    // ---------------------------------------------------------------- Schreiben

    public async Task<Result> UpdateProfileAsync(BaudorfUser actor, BaudorfUser target,
        string? vorname, string? nachname, string mail, CancellationToken ct = default)
    {
        mail = mail.Trim();
        var changes = new List<string>();
        if (!string.Equals(target.Email, mail, StringComparison.OrdinalIgnoreCase))
        {
            var other = await userManager.FindByEmailAsync(mail);
            if (other is not null && other.Id != target.Id)
                return Result.Fail(Sprache.T("Diese E-Mail-Adresse gehört bereits zu einem anderen Konto.", "This email address already belongs to another account."));
            changes.Add($"E-Mail {target.Email} → {mail}");
            target.Email = mail;
            target.UserName = mail;
            target.EmailConfirmed = false; // wird bei der nächsten Code-Anmeldung bestätigt
        }
        if (target.Vorname != Clean(vorname)) { changes.Add("Vorname"); target.Vorname = Clean(vorname); }
        if (target.Nachname != Clean(nachname)) { changes.Add("Nachname"); target.Nachname = Clean(nachname); }
        if (changes.Count == 0) return Result.Success;

        var r = await userManager.UpdateAsync(target);
        if (!r.Succeeded) return Result.Fail(string.Join(" ", r.Errors.Select(e => e.Description)));
        await AuditAsync(actor, target, "Profil geändert", string.Join(", ", changes), ct);
        return Result.Success;
    }

    /// <summary>Setzt die Rollen je Anwendung (nur konfigurierte Rollen) und die ID-Admin-Rolle.</summary>
    public async Task<Result> SetRolesAsync(BaudorfUser actor, BaudorfUser target,
        IReadOnlyDictionary<string, string[]> wanted, bool idAdmin, CancellationToken ct = default)
    {
        var isAdmin = await IsIdAdminAsync(target.Id, ct);
        if (isAdmin && !idAdmin)
        {
            if (target.Id == actor.Id) return Result.Fail(Sprache.T("Sie können sich die ID-Administratorrolle nicht selbst entziehen.", "You cannot remove the ID administrator role from yourself."));
            if (await IdAdminIdsQuery().CountAsync(ct) <= 1) return Result.Fail(Sprache.T("Es muss mindestens ein ID-Administrator bestehen bleiben.", "At least one ID administrator must remain."));
        }

        var current = await db.UserAppRoles.Where(r => r.UserId == target.Id).ToListAsync(ct);
        var desired = new HashSet<(string Client, string Rolle)>();
        foreach (var client in clients.All)
        {
            if (!wanted.TryGetValue(client.ClientId, out var roles)) continue;
            foreach (var role in roles.Where(client.Roles.Contains)) desired.Add((client.ClientId, role));
        }
        // Rollen nicht mehr konfigurierter Anwendungen bleiben unangetastet.
        var managed = clients.All.Select(c => c.ClientId).ToHashSet();
        var remove = current.Where(r => managed.Contains(r.ClientId) && !desired.Contains((r.ClientId, r.Rolle))).ToList();
        var add = desired.Where(d => !current.Any(r => r.ClientId == d.Client && r.Rolle == d.Rolle))
            .Select(d => new UserAppRole { UserId = target.Id, ClientId = d.Client, Rolle = d.Rolle }).ToList();

        db.UserAppRoles.RemoveRange(remove);
        db.UserAppRoles.AddRange(add);
        await db.SaveChangesAsync(ct);

        var changes = add.Select(a => $"+{Label(a.ClientId)} {a.Rolle}")
            .Concat(remove.Select(r => $"−{Label(r.ClientId)} {r.Rolle}")).ToList();
        if (isAdmin != idAdmin)
        {
            if (idAdmin) await userManager.AddToRoleAsync(target, AuthRoles.IdAdmin);
            else await userManager.RemoveFromRoleAsync(target, AuthRoles.IdAdmin);
            changes.Add(idAdmin ? "+ID-Administrator" : "−ID-Administrator");
        }
        if (changes.Count == 0) return Result.Success;

        // Rollen stecken in Cookies/Tokens. Entzug der ID-Adminrolle wirkt sofort (Sitzungen beenden);
        // sonst Sicherheitsstempel erneuern → greift spätestens nach dem Prüfintervall (5 Min.).
        if (isAdmin && !idAdmin) await EndSessionsCoreAsync(target, ct);
        else await userManager.UpdateSecurityStampAsync(target);
        await AuditAsync(actor, target, "Rollen geändert", string.Join(", ", changes), ct);
        return Result.Success;
    }

    public async Task<Result> LockAsync(BaudorfUser actor, BaudorfUser target, CancellationToken ct = default)
    {
        if (target.Id == actor.Id) return Result.Fail(Sprache.T("Sie können Ihr eigenes Konto nicht sperren.", "You cannot lock your own account."));
        if (await IsIdAdminAsync(target.Id, ct) && await IdAdminIdsQuery().CountAsync(ct) <= 1)
            return Result.Fail(Sprache.T("Der letzte ID-Administrator kann nicht gesperrt werden.", "The last ID administrator cannot be locked."));
        await userManager.SetLockoutEnabledAsync(target, true);
        await userManager.SetLockoutEndDateAsync(target, DateTimeOffset.MaxValue);
        await EndSessionsCoreAsync(target, ct);
        await AuditAsync(actor, target, "Gesperrt", null, ct);
        return Result.Success;
    }

    public async Task<Result> UnlockAsync(BaudorfUser actor, BaudorfUser target, CancellationToken ct = default)
    {
        await userManager.SetLockoutEndDateAsync(target, null);
        await userManager.ResetAccessFailedCountAsync(target);
        await AuditAsync(actor, target, "Entsperrt", null, ct);
        return Result.Success;
    }

    /// <summary>Authenticator entfernen (z. B. Telefon verloren). Bei 2FA-Pflicht wird beim nächsten Zugriff neu eingerichtet.</summary>
    public async Task<Result> ResetTwoFactorAsync(BaudorfUser actor, BaudorfUser target, CancellationToken ct = default)
    {
        await userManager.SetTwoFactorEnabledAsync(target, false);
        await userManager.ResetAuthenticatorKeyAsync(target);
        await userManager.GenerateNewTwoFactorRecoveryCodesAsync(target, 0); // alte Codes ungültig
        await EndSessionsCoreAsync(target, ct);
        await AuditAsync(actor, target, "2FA zurückgesetzt", null, ct);
        return Result.Success;
    }

    public async Task<Result> EndSessionsAsync(BaudorfUser actor, BaudorfUser target, CancellationToken ct = default)
    {
        var n = await EndSessionsCoreAsync(target, ct);
        await AuditAsync(actor, target, "Sitzungen beendet", $"{n} Sitzung(en)", ct);
        return Result.Success;
    }

    public async Task<Result> DeleteAsync(BaudorfUser actor, BaudorfUser target, CancellationToken ct = default)
    {
        if (target.Id == actor.Id) return Result.Fail(Sprache.T("Ihr eigenes Konto löschen Sie unter „Konto“.", "You can delete your own account under “Account”."));
        if (await IsIdAdminAsync(target.Id, ct) && await IdAdminIdsQuery().CountAsync(ct) <= 1)
            return Result.Fail(Sprache.T("Der letzte ID-Administrator kann nicht gelöscht werden.", "The last ID administrator cannot be deleted."));

        await EndSessionsCoreAsync(target, ct);
        var mail = target.Email?.ToLowerInvariant();
        await db.EmailLoginCodes.Where(c => c.UserId == target.Id || c.Email == mail).ExecuteDeleteAsync(ct);
        var r = await userManager.DeleteAsync(target);
        if (!r.Succeeded) return Result.Fail(Sprache.T("Das Konto konnte nicht gelöscht werden.", "The account could not be deleted."));
        await AuditAsync(actor, target, "Gelöscht", null, ct);
        return Result.Success;
    }

    public record InviteResult(bool Ok, string? Error, string? UserId);

    /// <summary>Legt ein Konto an (ohne Passwort) und schickt eine Einladung. Anmeldung danach per E-Mail-Code.</summary>
    public async Task<InviteResult> InviteAsync(BaudorfUser actor, string? vorname, string? nachname, string mail,
        IReadOnlyDictionary<string, string[]> roles, bool idAdmin, CancellationToken ct = default)
    {
        mail = mail.Trim();
        if (await userManager.FindByEmailAsync(mail) is { } existing)
            return new(false, Sprache.T("Für diese E-Mail-Adresse besteht bereits ein Konto.", "An account already exists for this email address."), existing.Id);

        var user = new BaudorfUser
        {
            UserName = mail, Email = mail, EmailConfirmed = false,
            Vorname = Clean(vorname), Nachname = Clean(nachname), LockoutEnabled = true
        };
        var created = await userManager.CreateAsync(user);
        if (!created.Succeeded) return new(false, string.Join(" ", created.Errors.Select(e => e.Description)), null);

        await AuditAsync(actor, user, "Eingeladen", null, ct);
        var rolesResult = await SetRolesAsync(actor, user, roles, idAdmin, ct);
        if (!rolesResult.Ok) logger.LogWarning("Rollen für eingeladenes Konto {Id} nicht gesetzt: {Error}", user.Id, rolesResult.Error);

        try
        {
            await email.SendAsync(mail, Sprache.T("Ihr Zugang zu Baudorf ID", "Your access to Baudorf ID"), mails.Invite(user.Vorname, actor.AnzeigeName), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Einladung an {UserId} konnte nicht versendet werden.", user.Id);
            return new(true, Sprache.T("Das Konto wurde angelegt, die Einladung konnte aber nicht versendet werden.", "The account was created, but the invitation could not be sent."), user.Id);
        }
        return new(true, null, user.Id);
    }

    // ---------------------------------------------------------------- intern

    private IQueryable<string> IdAdminIdsQuery() =>
        from ur in db.UserRoles
        join r in db.Roles on ur.RoleId equals r.Id
        where r.Name == AuthRoles.IdAdmin
        select ur.UserId;

    private async Task<int> EndSessionsCoreAsync(BaudorfUser target, CancellationToken ct)
    {
        var n = await db.UserSessions.Where(s => s.UserId == target.Id).ExecuteDeleteAsync(ct);
        await userManager.UpdateSecurityStampAsync(target);
        // Refresh-/Access-Tokens der Anwendungen widerrufen → baudorf.de, CRM … melden ab.
        await foreach (var token in tokens.FindBySubjectAsync(target.Id, ct))
            await tokens.TryRevokeAsync(token, ct);
        return n;
    }

    private async Task AuditAsync(BaudorfUser actor, BaudorfUser target, string aktion, string? details, CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = actor.Id, ActorEmail = actor.Email,
            TargetUserId = target.Id, TargetEmail = target.Email,
            Aktion = aktion, Details = details?.Length > 1000 ? details[..1000] : details,
            IpAdresse = http.HttpContext?.Connection.RemoteIpAddress?.ToString()
        });
        await db.SaveChangesAsync(ct);
        logger.LogWarning("ID-Admin {Actor}: {Aktion} für {Target} {Details}", actor.Id, aktion, target.Id, details);
    }

    private string Label(string clientId) => clients.Find(clientId)?.Kurz ?? clientId;
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
