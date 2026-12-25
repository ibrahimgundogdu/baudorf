using System.ComponentModel.DataAnnotations;
using Baudorf.Auth.Services;
using Baudorf.Shared.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Baudorf.Auth.Pages.Account;

/// <summary>
/// Registrierung ohne Passwort. Das Konto wird erst angelegt, wenn der per E-Mail gesendete
/// Code bestätigt ist — so kann niemand ein Konto mit fremder Adresse anlegen.
/// </summary>
[EnableRateLimiting("login")]
public class RegisterModel(
    EmailLoginService codes,
    LoginChallengeCookie challengeCookie,
    ITurnstileVerifier turnstile) : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? Error { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "Bitte geben Sie Ihren Vornamen ein.")]
        [StringLength(80)]
        public string Vorname { get; set; } = string.Empty;

        [Required(ErrorMessage = "Bitte geben Sie Ihren Nachnamen ein.")]
        [StringLength(80)]
        public string Nachname { get; set; } = string.Empty;

        [Required(ErrorMessage = "Bitte geben Sie Ihre E-Mail-Adresse ein.")]
        [EmailAddress(ErrorMessage = "Bitte geben Sie eine gültige E-Mail-Adresse ein.")]
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Range(typeof(bool), "true", "true", ErrorMessage = "Bitte stimmen Sie der Datenschutzerklärung zu.")]
        public bool Datenschutz { get; set; }
    }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(Url.Content("~/Account/Manage"));
        Input.Email = LoginHint.Aus(Url, ReturnUrl) ?? string.Empty;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();

        if (!await turnstile.VerifyAsync(Request.Form["cf-turnstile-response"], null, ct))
        {
            Error = Sprache.T("Die Sicherheitsprüfung ist fehlgeschlagen. Bitte versuchen Sie es erneut.", "The security check failed. Please try again.");
            return Page();
        }

        var registration = new RegistrationData(Input.Vorname.Trim(), Input.Nachname.Trim(), DateTimeOffset.UtcNow);
        var result = await codes.StartAsync(Input.Email, HttpContext.Connection.RemoteIpAddress?.ToString(), registration, ct);

        switch (result.Status)
        {
            case StartStatus.Sent:
                challengeCookie.Set(HttpContext,
                    new LoginChallengeState(result.ChallengeId, EmailLoginService.Normalize(Input.Email), true));
                return RedirectToPage("./Code", new { returnUrl = ReturnUrl });
            case StartStatus.TooSoon:
                Error = Sprache.T($"Bitte warten Sie {result.WaitSeconds} Sekunden, bevor Sie einen neuen Code anfordern.", $"Please wait {result.WaitSeconds} seconds before requesting a new code.");
                return Page();
            case StartStatus.Throttled:
                Error = Sprache.T("Zu viele Code-Anforderungen. Bitte versuchen Sie es in einigen Minuten erneut.", "Too many code requests. Please try again in a few minutes.");
                return Page();
            default:
                Error = Sprache.T("Die Bestätigungs-E-Mail konnte nicht versendet werden. Bitte versuchen Sie es später erneut.", "The confirmation email could not be sent. Please try again later.");
                return Page();
        }
    }
}
