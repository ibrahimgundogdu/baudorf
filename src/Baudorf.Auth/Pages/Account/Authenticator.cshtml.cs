using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Baudorf.Auth.Pages.Account;

/// <summary>Schritt 3 (nur bei aktiver 2FA): Code aus der Authenticator-App.</summary>
[EnableRateLimiting("login")]
public class AuthenticatorModel(
    SignInManager<BaudorfUser> signInManager,
    SignInFlow flow,
    ILogger<AuthenticatorModel> logger) : PageModel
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

        var code = new string((Code ?? string.Empty).Where(char.IsDigit).ToArray());
        var result = await signInManager.TwoFactorAuthenticatorSignInAsync(code, RememberMe, rememberClient: false);

        if (result.Succeeded)
        {
            await flow.RecordAsync(user, SignInFlow.MethodAuthenticator);
            logger.LogInformation("Anmeldung mit Authenticator: {UserId}", user.Id);
            return LocalRedirect(!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)
                ? ReturnUrl : Url.Content("~/Account/Manage"));
        }
        if (result.IsLockedOut) return RedirectToPage("./Lockout");

        Error = Sprache.T("Der Code ist nicht korrekt. Achten Sie darauf, den aktuellen Code der App zu verwenden.", "The code is not correct. Please make sure you use the current code from the app.");
        Code = string.Empty;
        return Page();
    }
}
