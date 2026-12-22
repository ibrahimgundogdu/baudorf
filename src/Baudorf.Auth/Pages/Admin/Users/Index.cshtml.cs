using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;

namespace Baudorf.Auth.Pages.Admin.Users;

public class IndexModel(UserManager<BaudorfUser> userManager, AdminUserService admin, IClientCatalog clients)
    : AdminPageModel(userManager)
{
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)] public AdminUserService.Filter F { get; set; }
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)] public int P { get; set; } = 1;
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)] public string? App { get; set; }
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)] public string? Role { get; set; }
    public ClientApp? AppFilter => clients.Find(App);

    public AdminUserService.ListResult Result { get; private set; } = null!;
    public IClientCatalog Clients => clients;

    public async Task OnGetAsync(CancellationToken ct) => Result = await admin.ListAsync(Q, F, P, App, Role, ct);
}
