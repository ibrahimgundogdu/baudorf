using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Account;

/// <summary>Abmelden aus dem Konto-Bereich: Baudorf-ID-Sitzung beenden und alle Anwendungen
/// per Front-Channel abmelden (siehe LoggedOut).</summary>
public class LogoutModel(SignInManager<BaudorfUser> signInManager) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Account/Manage/Index");

    public async Task<IActionResult> OnPostAsync(string? next = null)
    {
        await signInManager.SignOutAsync();
        return RedirectToPage("./LoggedOut", new { next = Url.IsLocalUrl(next) ? next : Url.Page("./Login") });
    }
}
