using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Baudorf.Auth.Pages.Account;

/// <summary>Schritt 2: per E-Mail zugestellten 6-stelligen Code eingeben.</summary>
[EnableRateLimiting("login")]
public class CodeModel(
    EmailLoginService codes,
    LoginChallengeCookie challengeCookie,
    SignInFlow flow,
    ILogger<CodeModel> logger) : PageModel
{
    [BindProperty] public string Code { get; set; } = string.Empty;
    [BindProperty] public bool RememberMe { get; set; } = true;
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public string MaskedEmail { get; private set; } = string.Empty;
    public bool IsRegistration { get; private set; }
    public int ResendWait { get; private set; }
    public string? Error { get; set; }
    public string? Info { get; set; }

    // Meldungen nach "Code erneut senden" (Post/Redirect/Get — F5 sendet nichts erneut).
    [TempData] public string? ResendError { get; set; }
    [TempData] public string? ResendInfo { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        var state = challengeCookie.Get(HttpContext);
        if (state is null) return RedirectToPage("./Login", new { returnUrl = ReturnUrl });
        Error = ResendError;
        Info = ResendInfo;
        await LoadAsync(state, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var state = challengeCookie.Get(HttpContext);
        if (state is null) return RedirectToPage("./Login", new { returnUrl = ReturnUrl });

        var result = await codes.VerifyAsync(state.ChallengeId, Code ?? string.Empty, ct);
        switch (result.Status)
        {
            case VerifyStatus.Ok:
                challengeCookie.Clear(HttpContext);
                var user = result.User!;

                if (user.TwoFactorEnabled)
                {
                    await flow.BeginAuthenticatorStepAsync(user);
                    return RedirectToPage("./Authenticator", new { returnUrl = ReturnUrl, rememberMe = RememberMe });
                }

                await flow.SignInWithEmailCodeAsync(user, RememberMe);
                logger.LogInformation("Anmeldung per E-Mail-Code: {UserId}", user.Id);

                if (await flow.MustEnrollAuthenticatorAsync(user))
                    return RedirectToPage("/Account/Manage/EnableAuthenticator", new { returnUrl = ReturnUrl, pflicht = true });

                return LocalRedirect(!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)
                    ? ReturnUrl : Url.Content("~/Account/Manage"));

            case VerifyStatus.LockedOut:
                challengeCookie.Clear(HttpContext);
                return RedirectToPage("./Lockout");

            case VerifyStatus.Invalid:
                Error = result.RemainingAttempts == 1
                    ? Sprache.T("Der Code ist nicht korrekt. Sie haben noch einen Versuch.", "The code is not correct. You have one attempt left.")
                    : Sprache.T($"Der Code ist nicht korrekt. Sie haben noch {result.RemainingAttempts} Versuche.", $"The code is not correct. You have {result.RemainingAttempts} attempts left.");
                break;

            case VerifyStatus.TooManyAttempts:
                Error = Sprache.T("Zu viele Fehlversuche für diesen Code. Bitte fordern Sie einen neuen Code an.", "Too many failed attempts for this code. Please request a new code.");
                break;

            default:
                Error = Sprache.T("Dieser Code ist abgelaufen oder wurde bereits verwendet. Bitte fordern Sie einen neuen Code an.", "This code has expired or has already been used. Please request a new code.");
                break;
        }

        Code = string.Empty;
        await LoadAsync(state, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostResendAsync(CancellationToken ct)
    {
        var state = challengeCookie.Get(HttpContext);
        if (state is null) return RedirectToPage("./Login", new { returnUrl = ReturnUrl });

        var result = await codes.ResendAsync(state.ChallengeId, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        switch (result.Status)
        {
            case StartStatus.Sent:
                state = state with { ChallengeId = result.ChallengeId };
                challengeCookie.Set(HttpContext, state);
                ResendInfo = Sprache.T("Wir haben Ihnen einen neuen Code gesendet.", "We have sent you a new code.");
                break;
            case StartStatus.TooSoon:
                ResendError = Sprache.T($"Bitte warten Sie noch {result.WaitSeconds} Sekunden.", $"Please wait another {result.WaitSeconds} seconds.");
                break;
            case StartStatus.Throttled:
                ResendError = Sprache.T("Zu viele Code-Anforderungen. Bitte versuchen Sie es in einigen Minuten erneut.", "Too many code requests. Please try again in a few minutes.");
                break;
            default:
                ResendError = Sprache.T("Der Code konnte nicht versendet werden. Bitte versuchen Sie es später erneut.", "The code could not be sent. Please try again later.");
                break;
        }

        return RedirectToPage("./Code", new { returnUrl = ReturnUrl });
    }

    private async Task LoadAsync(LoginChallengeState state, CancellationToken ct)
    {
        MaskedEmail = Mask(state.Email);
        IsRegistration = state.IsRegistration;
        ResendWait = await codes.SecondsUntilResendAsync(state.Email, ct);
    }

    /// <summary>a••••@baudorf.de — genug zum Wiedererkennen, ohne die Adresse vollständig zu zeigen.</summary>
    private static string Mask(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 1) return email;
        var name = email[..at];
        var shown = name.Length <= 3 ? name[..1] : name[..2];
        return shown + new string('•', Math.Min(6, Math.Max(2, name.Length - shown.Length))) + email[at..];
    }
}
