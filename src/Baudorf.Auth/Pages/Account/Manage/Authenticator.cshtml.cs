using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Account.Manage;

/// <summary>
/// Authenticator neu einrichten (neues Telefon) oder deaktivieren. Beides nur mit aktuellem
/// App-Code oder einem Wiederherstellungscode — eine gestohlene Sitzung allein genügt nicht.
/// Deaktivieren ist für Konten mit 2FA-Pflicht nicht möglich.
/// </summary>
public class AuthenticatorModel(
    UserManager<BaudorfUser> userManager,
    SignInManager<BaudorfUser> signInManager,
    AppRoleService appRoles,
    AuthenticatorSetup setup,
    ILogger<AuthenticatorModel> logger) : PageModel
{
    [BindProperty(SupportsGet = true)] public string Mode { get; set; } = "reset";
    [BindProperty] public string Code { get; set; } = string.Empty;
    public bool Required { get; private set; }
    public string? Error { get; private set; }
    public bool IsDisable => Mode == "disable";

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        if (!user.TwoFactorEnabled) return RedirectToPage("./EnableAuthenticator");
        Required = await appRoles.IsTwoFactorRequiredAsync(user);
        if (IsDisable && Required) return RedirectToPage("./Index");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        if (!user.TwoFactorEnabled) return RedirectToPage("./EnableAuthenticator");
        Required = await appRoles.IsTwoFactorRequiredAsync(user);
        if (IsDisable && Required) return RedirectToPage("./Index");

        var input = (Code ?? string.Empty).Trim();
        var ok = await setup.VerifyAsync(user, input)
                 || (await userManager.RedeemTwoFactorRecoveryCodeAsync(user, input.Replace(" ", ""))).Succeeded;
        if (!ok)
        {
            await userManager.AccessFailedAsync(user);
            Error = Sprache.T("Der Code ist nicht korrekt.", "The code is not correct.");
            Code = string.Empty;
            return Page();
        }

        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);
        await signInManager.RefreshSignInAsync(user);
        logger.LogWarning("Authenticator {Aktion}: {UserId}", IsDisable ? "deaktiviert" : "zurückgesetzt", user.Id);

        if (IsDisable)
        {
            TempData["Status"] = Sprache.T("Die Authenticator-App wurde deaktiviert. Sie melden sich jetzt nur noch per E-Mail-Code an.", "The authenticator app has been turned off. You now sign in with the email code only.");
            return RedirectToPage("./Index");
        }
        return RedirectToPage("./EnableAuthenticator", new { pflicht = Required });
    }
}
