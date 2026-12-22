using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Auth.Pages.Account.Manage;

/// <summary>Konto endgültig löschen (Art. 17 DSGVO). Bestätigung durch Eingabe der E-Mail-Adresse
/// und — bei aktiver 2FA — des App-Codes. Der letzte ID-Administrator kann sich nicht löschen.</summary>
public class DeleteModel(
    UserManager<BaudorfUser> userManager,
    SignInManager<BaudorfUser> signInManager,
    AuthenticatorSetup setup,
    AuthDbContext db,
    ILogger<DeleteModel> logger) : PageModel
{
    [BindProperty] public string ConfirmEmail { get; set; } = string.Empty;
    [BindProperty] public string? Code { get; set; }
    public bool NeedsCode { get; private set; }
    public bool LastAdmin { get; private set; }
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        await LoadAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        await LoadAsync(user);
        if (LastAdmin) return Page();

        if (!string.Equals(ConfirmEmail.Trim(), user.Email, StringComparison.OrdinalIgnoreCase))
        {
            Error = "Die eingegebene E-Mail-Adresse stimmt nicht mit Ihrem Konto überein.";
            return Page();
        }
        if (NeedsCode && !await setup.VerifyAsync(user, Code ?? string.Empty))
        {
            await userManager.AccessFailedAsync(user);
            Error = "Der App-Code ist nicht korrekt.";
            return Page();
        }

        var id = user.Id;
        await db.UserSessions.Where(s => s.UserId == id).ExecuteDeleteAsync();
        await db.EmailLoginCodes.Where(c => c.UserId == id || c.Email == user.NormalizedEmail!.ToLower()).ExecuteDeleteAsync();
        var result = await userManager.DeleteAsync(user);
        if (!result.Succeeded)
        {
            Error = "Das Konto konnte nicht gelöscht werden. Bitte wenden Sie sich an uns.";
            return Page();
        }
        logger.LogWarning("Konto {UserId} vom Nutzer gelöscht.", id);
        await signInManager.SignOutAsync();
        return RedirectToPage("/Account/LoggedOut", new { next = Url.Page("/Account/Login") });
    }

    private async Task LoadAsync(BaudorfUser user)
    {
        NeedsCode = user.TwoFactorEnabled;
        LastAdmin = await userManager.IsInRoleAsync(user, AuthRoles.IdAdmin)
                    && (await userManager.GetUsersInRoleAsync(AuthRoles.IdAdmin)).Count <= 1;
    }
}
