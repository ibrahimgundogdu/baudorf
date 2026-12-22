using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Auth.Pages.Admin;

/// <summary>Anmeldungen und Verwaltungsaktionen, durchsuchbar nach E-Mail.</summary>
public class ProtokollModel(UserManager<BaudorfUser> userManager, AuthDbContext db) : AdminPageModel(userManager)
{
    public const int PageSize = 50;

    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string T { get; set; } = "login";
    [BindProperty(SupportsGet = true)] public int P { get; set; } = 1;

    public List<LoginEvent> Logins { get; private set; } = [];
    public List<AuditEvent> Audit { get; private set; } = [];
    public bool HasMore { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        ViewData["Sub"] = "log";
        P = Math.Max(1, P);
        var term = string.IsNullOrWhiteSpace(Q) ? null : $"%{Q.Trim()}%";
        if (T == "admin")
        {
            var q = db.AuditEvents.AsNoTracking();
            if (term is not null) q = q.Where(e => EF.Functions.ILike(e.TargetEmail ?? "", term) || EF.Functions.ILike(e.ActorEmail ?? "", term));
            var list = await q.OrderByDescending(e => e.Zeitpunkt).Skip((P - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
            HasMore = list.Count > PageSize; Audit = list.Take(PageSize).ToList();
        }
        else
        {
            T = "login";
            var q = db.LoginEvents.AsNoTracking();
            if (term is not null) q = q.Where(e => EF.Functions.ILike(e.Email ?? "", term));
            var list = await q.OrderByDescending(e => e.Zeitpunkt).Skip((P - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
            HasMore = list.Count > PageSize; Logins = list.Take(PageSize).ToList();
        }
    }
}
