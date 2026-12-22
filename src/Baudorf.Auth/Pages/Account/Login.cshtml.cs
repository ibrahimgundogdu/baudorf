using System.ComponentModel.DataAnnotations;
using Baudorf.Auth.Services;
using Baudorf.Shared.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Baudorf.Auth.Pages.Account;

/// <summary>Schritt 1 der passwortlosen Anmeldung: nur die E-Mail-Adresse.</summary>
[EnableRateLimiting("login")]
public class LoginModel(
    EmailLoginService codes,
    LoginChallengeCookie challengeCookie,
    ITurnstileVerifier turnstile) : PageModel
{
    [BindProperty]
    [Required(ErrorMessage = "Bitte geben Sie Ihre E-Mail-Adresse ein.")]
    [EmailAddress(ErrorMessage = "Bitte geben Sie eine gültige E-Mail-Adresse ein.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public string? Error { get; set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true)
            return LocalRedirect(SafeReturnUrl());
        Email = challengeCookie.Get(HttpContext)?.Email ?? string.Empty;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();

        if (!await turnstile.VerifyAsync(Request.Form["cf-turnstile-response"], null, ct))
        {
            Error = "Die Sicherheitsprüfung ist fehlgeschlagen. Bitte versuchen Sie es erneut.";
            return Page();
        }

        var result = await codes.StartAsync(Email, HttpContext.Connection.RemoteIpAddress?.ToString(), ct: ct);
        switch (result.Status)
        {
            case StartStatus.Sent:
                challengeCookie.Set(HttpContext, new LoginChallengeState(result.ChallengeId, EmailLoginService.Normalize(Email), false));
                return RedirectToPage("./Code", new { returnUrl = ReturnUrl });

            case StartStatus.TooSoon:
                // Es wurde gerade erst ein Code gesendet → direkt zur Eingabe, sofern derselbe Ablauf läuft.
                if (challengeCookie.Get(HttpContext)?.Email == EmailLoginService.Normalize(Email))
                    return RedirectToPage("./Code", new { returnUrl = ReturnUrl });
                Error = $"Bitte warten Sie {result.WaitSeconds} Sekunden, bevor Sie einen neuen Code anfordern.";
                return Page();

            case StartStatus.Throttled:
                Error = "Zu viele Code-Anforderungen. Bitte versuchen Sie es in einigen Minuten erneut.";
                return Page();

            default:
                Error = "Der Code konnte gerade nicht versendet werden. Bitte versuchen Sie es später erneut.";
                return Page();
        }
    }

    private string SafeReturnUrl() =>
        !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : Url.Content("~/Account/Manage");
}
