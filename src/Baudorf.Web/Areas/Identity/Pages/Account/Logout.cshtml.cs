using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Web.Areas.Identity.Pages.Account;

/// <summary>
/// Abmeldung: lokales Cookie löschen und die Baudorf-ID-Sitzung beenden. Baudorf ID meldet
/// danach alle Anwendungen ab und schickt den Besucher zurück (returnUrl).
/// </summary>
public class LogoutModel(ILogger<LogoutModel> logger) : PageModel
{
    public IActionResult OnGet() => LocalRedirect("/");

    public IActionResult OnPost(string? returnUrl = null)
    {
        logger.LogInformation("Benutzer meldet sich ab.");
        var ziel = Url.IsLocalUrl(returnUrl) ? returnUrl! : "/";
        return SignOut(new AuthenticationProperties { RedirectUri = ziel },
            IdentityConstants.ApplicationScheme, BaudorfIdOptions.Scheme);
    }
}
