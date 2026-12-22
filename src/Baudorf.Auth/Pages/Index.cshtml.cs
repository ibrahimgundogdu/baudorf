using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages;

/// <summary>Startseite von auth.baudorf.de → eigenes Konto (bzw. Anmeldung).</summary>
public class IndexModel : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Account/Manage/Index");
}
