using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Account;

/// <summary>Konto ist angemeldet, hat aber keine Rolle in der angefragten Anwendung (z. B. CRM).</summary>
public class AccessDeniedModel(UserManager<BaudorfUser> users) : PageModel
{
    public string App { get; private set; } = Sprache.T("diese Anwendung", "this application");
    public string? Email { get; private set; }

    public async Task OnGetAsync(string? app)
    {
        if (!string.IsNullOrWhiteSpace(app)) App = app;
        Email = (await users.GetUserAsync(User))?.Email;
    }
}
