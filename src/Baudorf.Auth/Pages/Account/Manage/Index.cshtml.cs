using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Auth.Pages.Account.Manage;

/// <summary>"Konto &amp; Sicherheit": Profil, Zwei-Faktor, aktive Sitzungen, Anwendungen.</summary>
public class IndexModel(
    UserManager<BaudorfUser> userManager,
    AppRoleService appRoles,
    AuthDbContext db) : PageModel
{
    public BaudorfUser Me { get; private set; } = null!;
    public bool TwoFactorRequired { get; private set; }
    public int RecoveryCodesLeft { get; private set; }
    public DateTimeOffset? LastLogin { get; private set; }
    public List<SessionView> Sessions { get; private set; } = [];
    public List<AppView> Apps { get; private set; } = [];

    [TempData] public string? Status { get; set; }

    public record SessionView(string Id, string Device, string? Ip, DateTimeOffset LastSeen, DateTimeOffset Created, bool IsCurrent);
    public record AppView(string Name, string? Url, IReadOnlyList<string> Roles, bool RequiresRole);

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        await LoadAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostRevokeSessionAsync(string id)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        var current = DbTicketStore.CurrentSessionId(HttpContext);
        if (id == current)
        {
            Status = Sprache.T("Die aktuelle Sitzung beenden Sie über „Abmelden“.", "To end the current session, use “Sign out”.");
            return RedirectToPage();
        }
        var n = await db.UserSessions.Where(s => s.Id == id && s.UserId == user.Id).ExecuteDeleteAsync();
        Status = n > 0 ? Sprache.T("Die Sitzung wurde beendet.", "The session has been ended.") : Sprache.T("Diese Sitzung existiert nicht mehr.", "This session no longer exists.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRevokeOthersAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        var current = DbTicketStore.CurrentSessionId(HttpContext);
        var n = await db.UserSessions.Where(s => s.UserId == user.Id && s.Id != current).ExecuteDeleteAsync();
        Status = n == 0 ? Sprache.T("Es gibt keine weiteren Sitzungen.", "There are no other sessions.") : Sprache.T($"{n} weitere Sitzung(en) wurden beendet.", $"{n} other session(s) have been ended.");
        return RedirectToPage();
    }

    private async Task LoadAsync(BaudorfUser user)
    {
        Me = user;
        TwoFactorRequired = await appRoles.IsTwoFactorRequiredAsync(user);
        RecoveryCodesLeft = user.TwoFactorEnabled ? await userManager.CountRecoveryCodesAsync(user) : 0;

        var current = DbTicketStore.CurrentSessionId(HttpContext);
        var now = DateTimeOffset.UtcNow;
        var sessions = await db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == user.Id && (s.ExpiresAt == null || s.ExpiresAt > now))
            .OrderByDescending(s => s.LastSeenAt)
            .Select(s => new { s.Id, s.UserAgent, s.IpAdresse, s.LastSeenAt, s.CreatedAt })
            .ToListAsync();
        Sessions = sessions
            .Select(s => new SessionView(s.Id, UserAgentInfo.Describe(s.UserAgent), s.IpAdresse, s.LastSeenAt, s.CreatedAt, s.Id == current))
            .OrderByDescending(s => s.IsCurrent).ThenByDescending(s => s.LastSeen)
            .ToList();

        LastLogin = user.LastLoginAt;

        var roles = await db.UserAppRoles.AsNoTracking().Where(r => r.UserId == user.Id).ToListAsync();
        Apps = appRoles.Clients
            .Select(c => new AppView(c.DisplayName, c.Url,
                roles.Where(r => r.ClientId == c.ClientId).Select(r => r.Rolle).OrderBy(r => r).ToList(),
                c.RequireRole))
            .ToList();
    }
}
