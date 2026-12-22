using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;

namespace Baudorf.Auth.Pages.Admin;

/// <summary>Anwendungen (Portale) mit Rollen und Anzahl der Konten je Rolle. Konfiguration: appsettings "Clients".</summary>
public class AppsModel(UserManager<BaudorfUser> userManager, AdminUserService admin, IClientCatalog clients,
    Microsoft.Extensions.Options.IOptions<SecurityOptions> security) : AdminPageModel(userManager)
{
    public IReadOnlyList<ClientApp> Apps => clients.All;
    public Dictionary<(string Client, string Rolle), int> Counts { get; private set; } = new();
    public int IdAdmins { get; private set; }
    public Dictionary<string, int> UsersPerClient { get; private set; } = new();
    public IReadOnlyCollection<string> TwoFactorRoles => security.Value.TwoFactorRequiredRoles;

    public async Task OnGetAsync(CancellationToken ct)
    {
        ViewData["Sub"] = "apps";
        Counts = await admin.RoleCountsAsync(ct);
        IdAdmins = await admin.IdAdminCountAsync(ct);
        UsersPerClient = await admin.UsersPerClientAsync(ct);
    }

    public int Count(string client, string role) => Counts.TryGetValue((client, role), out var n) ? n : 0;
}
