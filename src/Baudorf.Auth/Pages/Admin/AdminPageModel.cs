using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Admin;

/// <summary>
/// Basis aller ID-Admin-Seiten. Zusätzlich zur Rolle (Ordner-Policy "IdAdmin") ist ein aktiver
/// Authenticator Pflicht — mit dem E-Mail-Code allein ist der Adminbereich nicht erreichbar.
/// </summary>
public abstract class AdminPageModel(UserManager<BaudorfUser> userManager) : PageModel
{
    protected UserManager<BaudorfUser> UserManager { get; } = userManager;
    protected BaudorfUser Me { get; private set; } = null!;

    [TempData] public string? Status { get; set; }
    [TempData] public string? StatusError { get; set; }

    public override async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var me = await UserManager.GetUserAsync(User);
        if (me is null) { context.Result = Challenge(); return; }
        if (!me.TwoFactorEnabled)
        {
            context.Result = RedirectToPage("/Account/Manage/EnableAuthenticator",
                new { pflicht = true, returnUrl = Request.Path + Request.QueryString });
            return;
        }
        Me = me;
        ViewData["Nav"] = "admin";
        ViewData["Wide"] = true;
        await next();
    }
}
