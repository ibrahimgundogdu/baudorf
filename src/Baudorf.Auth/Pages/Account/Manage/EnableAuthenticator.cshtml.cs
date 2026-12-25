using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Account.Manage;

/// <summary>Authenticator einrichten: 1 App verbinden (QR) → 2 Code bestätigen → 3 Codes sichern.</summary>
public class EnableAuthenticatorModel(
    UserManager<BaudorfUser> userManager,
    SignInManager<BaudorfUser> signInManager,
    AuthenticatorSetup setup,
    ILogger<EnableAuthenticatorModel> logger) : PageModel
{
    [BindProperty] public string Code { get; set; } = string.Empty;
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    [BindProperty(SupportsGet = true)] public bool Pflicht { get; set; }

    public string SharedKey { get; private set; } = string.Empty;
    public string QrSvg { get; private set; } = string.Empty;
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        if (user.TwoFactorEnabled) return RedirectToPage("./Index");
        await LoadAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        if (user.TwoFactorEnabled) return RedirectToPage("./Index");

        if (!await setup.VerifyAsync(user, Code ?? string.Empty))
        {
            Error = Sprache.T("Der Code stimmt nicht. Prüfen Sie, ob Sie den Eintrag „Baudorf ID“ verwenden und die Uhrzeit des Telefons automatisch eingestellt ist.", "The code does not match. Please check that you are using the “Baudorf ID” entry and that your phone sets its time automatically.");
            Code = string.Empty;
            await LoadAsync(user);
            return Page();
        }

        await userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        await signInManager.RefreshSignInAsync(user);
        logger.LogInformation("Authenticator aktiviert: {UserId}", user.Id);

        TempData["RecoveryCodes"] = string.Join(' ', codes ?? []);
        return RedirectToPage("./ShowRecoveryCodes", new { returnUrl = ReturnUrl });
    }

    private async Task LoadAsync(BaudorfUser user)
    {
        var data = await setup.GetAsync(user);
        SharedKey = data.SharedKey;
        QrSvg = data.QrSvg;
    }
}
