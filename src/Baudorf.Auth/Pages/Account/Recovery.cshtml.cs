using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Baudorf.Auth.Pages.Account;

/// <summary>Ersatz für den Authenticator-Code: einmal verwendbarer Wiederherstellungscode.</summary>
[EnableRateLimiting("login")]
public class RecoveryModel(
    SignInManager<BaudorfUser> signInManager,
    UserManager<BaudorfUser> userManager,
    SignInFlow flow,
    ILogger<RecoveryModel> logger) : PageModel
{
    [BindProperty] public string Code { get; set; } = string.Empty;
    [BindProperty(SupportsGet = true)] public bool RememberMe { get; set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? Error { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is null)
            return RedirectToPage("./Login", new { returnUrl = ReturnUrl });
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user is null) return RedirectToPage("./Login", new { returnUrl = ReturnUrl });

        var code = (Code ?? string.Empty).Replace(" ", string.Empty);
        var result = await signInManager.TwoFactorRecoveryCodeSignInAsync(code);

        if (result.Succeeded)
        {
            await flow.RecordAsync(user, SignInFlow.MethodRecovery);
            var left = await userManager.CountRecoveryCodesAsync(user);
            logger.LogWarning("Anmeldung mit Wiederherstellungscode: {UserId} ({Left} übrig)", user.Id, left);
            TempData["Status"] = left <= 3
                ? Sprache.T($"Sie haben sich mit einem Wiederherstellungscode angemeldet. Nur noch {left} Codes übrig. Bitte erzeugen Sie neue.", $"You have signed in with a recovery code. Only {left} codes left. Please generate new ones.")
                : Sprache.T("Sie haben sich mit einem Wiederherstellungscode angemeldet. Dieser Code ist nun verbraucht.", "You have signed in with a recovery code. This code has now been used up.");
            return LocalRedirect(!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)
                ? ReturnUrl : Url.Content("~/Account/Manage"));
        }
        if (result.IsLockedOut) return RedirectToPage("./Lockout");

        Error = Sprache.T("Dieser Wiederherstellungscode ist ungültig oder wurde bereits verwendet.", "This recovery code is invalid or has already been used.");
        return Page();
    }
}
