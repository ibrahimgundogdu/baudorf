using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Web.Areas.Identity.Pages.Account;

/// <summary>
/// Anmeldung läuft über Baudorf ID (auth.baudorf.de): diese Seite leitet direkt dorthin weiter.
/// Nur nach einem Fehler (?fehler=1) wird sie selbst angezeigt, damit keine Schleife entsteht.
/// </summary>
public class LoginModel : PageModel
{
    public bool Fehler { get; private set; }
    public string ReturnUrl { get; private set; } = "/";

    public IActionResult OnGet(string? returnUrl = null, bool fehler = false)
    {
        ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl! : "/";
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(ReturnUrl);

        Fehler = fehler;
        if (Fehler) return Page();

        return Challenge(new AuthenticationProperties { RedirectUri = ReturnUrl }, BaudorfIdOptions.Scheme);
    }
}
