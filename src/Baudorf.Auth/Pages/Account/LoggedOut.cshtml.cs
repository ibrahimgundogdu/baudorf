using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Account;

/// <summary>
/// Abmelde-Bestätigung. Lädt unsichtbar die Front-Channel-Logout-Adressen aller Anwendungen,
/// damit auch baudorf.de, CRM und PropertyCare die lokale Sitzung beenden.
/// </summary>
public class LoggedOutModel(IClientCatalog clients) : PageModel
{
    public IReadOnlyList<string> LogoutFrames { get; private set; } = [];
    public string Next { get; private set; } = "/Account/Login";

    public void OnGet(string? next)
    {
        LogoutFrames = clients.All
            .Select(c => c.FrontChannelLogoutUri)
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Select(u => u!)
            .ToList();
        if (!string.IsNullOrEmpty(next) && Url.IsLocalUrl(next)) Next = next;
    }
}
