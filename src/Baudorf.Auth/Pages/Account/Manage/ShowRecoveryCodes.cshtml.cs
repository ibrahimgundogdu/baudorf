using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Account.Manage;

/// <summary>Schritt 3: Wiederherstellungscodes einmalig anzeigen (werden nur gehasht gespeichert).</summary>
public class ShowRecoveryCodesModel : PageModel
{
    public string[] Codes { get; private set; } = [];
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public IActionResult OnGet()
    {
        if (TempData["RecoveryCodes"] is not string raw || raw.Length == 0) return RedirectToPage("./Index");
        Codes = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Page();
    }

    public string ContinueUrl => !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)
        ? ReturnUrl : Url.Content("~/Account/Manage");
}
