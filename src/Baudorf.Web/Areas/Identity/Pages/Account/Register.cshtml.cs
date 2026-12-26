using System.ComponentModel.DataAnnotations;
using System.Net;
using Baudorf.Shared.Eingang;
using Baudorf.Web.Data;
using Baudorf.Web.Models;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Models.Validation;
using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace Baudorf.Web.Areas.Identity.Pages.Account;

/// <summary>
/// Investoren-Zugang. Konto, E-Mail und Name entstehen in Baudorf ID (prompt=create);
/// hier ergänzt der Investor nur das, was baudorf.de für die Freigabe braucht.
/// </summary>
public class RegisterModel(
    UserManager<ApplicationUser> userManager, ApplicationDbContext db, IEmailService mail,
    IOptions<EmailOptions> emailOptions, IOptions<EingangOptions> crm, IOptions<SiteOptions> site,
    ILogger<RegisterModel> logger) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string ReturnUrl { get; set; } = "/";
    public string? AnzeigeName { get; set; }
    public string? Email { get; set; }

    public class InputModel
    {
        [Display(Name = "Firma (optional)")]
        [MaxLength(160)]
        public string? Firma { get; set; }

        [Required(ErrorMessage = "Bitte geben Sie Ihre Telefonnummer ein.")]
        [Telefon(ErrorMessage = "Bitte geben Sie eine gültige Telefonnummer ein.")]
        [MaxLength(40)]
        [Display(Name = "Telefon")]
        public string Telefon { get; set; } = string.Empty;

        [Required(ErrorMessage = "Bitte wählen Sie Ihren Investorentyp.")]
        [MaxLength(80)]
        [Display(Name = "Investorentyp")]
        public string Investorentyp { get; set; } = string.Empty;

        [Required(ErrorMessage = "Bitte geben Sie Ihren Beruf an.")]
        [MaxLength(120)]
        [Display(Name = "Beruf")]
        public string Beruf { get; set; } = string.Empty;

        [Required(ErrorMessage = "Bitte teilen Sie uns kurz mit, warum Sie sich registrieren möchten.")]
        [MaxLength(2000)]
        [Display(Name = "Warum möchten Sie sich registrieren?")]
        public string Registrierungsgrund { get; set; } = string.Empty;

        [MustBeTrue(ErrorMessage = "Bitte akzeptieren Sie die AGB und Datenschutzerklärung.")]
        [Display(Name = "AGB & Datenschutz akzeptieren")]
        public bool AgbAkzeptiert { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(string? returnUrl = null)
    {
        ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl! : "/";

        // Noch nicht angemeldet → Konto in Baudorf ID anlegen; danach geht es hierher zurück.
        if (User.Identity?.IsAuthenticated != true)
        {
            var props = new OpenIdConnectChallengeProperties
            {
                RedirectUri = Url.Page("./Register", new { returnUrl = ReturnUrl }),
                Prompt = "create"
            };
            return Challenge(props, BaudorfIdOptions.Scheme);
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null) return LocalRedirect(ReturnUrl);
        if (user.AgbAkzeptiertAm is not null || BaudorfIdSignIn.IstPersonal(User)) return LocalRedirect(ReturnUrl);

        Fill(user);
        Input.Telefon = user.PhoneNumber ?? "";
        Input.Firma = user.Firma;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl! : "/";
        var user = await userManager.GetUserAsync(User);
        if (user is null) return RedirectToPage("./Login", new { returnUrl = ReturnUrl });

        if (!ModelState.IsValid)
        {
            Fill(user);
            return Page();
        }

        var erstmals = user.AgbAkzeptiertAm is null;
        user.PhoneNumber = Input.Telefon.Trim();
        user.Firma = string.IsNullOrWhiteSpace(Input.Firma) ? null : Input.Firma.Trim();
        user.Beruf = Input.Beruf.Trim();
        user.Investorentyp = Input.Investorentyp.Trim();
        user.Registrierungsgrund = Input.Registrierungsgrund.Trim();
        user.AgbAkzeptiertAm = DateTimeOffset.UtcNow;

        // Neuer Investor: ins CRM vormerken. UpdateAsync speichert beides zusammen (derselbe DbContext).
        EingangDaten? eingang = null;
        if (erstmals && !BaudorfIdSignIn.IstPersonal(User))
        {
            eingang = new EingangDaten
            {
                Art = EingangArten.Registrierung,
                Name = user.AnzeigeName, Email = user.Email, Telefon = user.PhoneNumber, Firma = user.Firma,
                Betreff = "Zugang zu Off-Market-Objekten", Nachricht = user.Registrierungsgrund,
                Link = crm.Value.Seite("/web/kunden/" + user.Id) ?? SeoUrls.Absolute(Request, site.Value, "/Admin/Users/Details/" + user.Id),
                DatenschutzAm = user.AgbAkzeptiertAm?.UtcDateTime,
            }.Feld("Investorentyp", user.Investorentyp).Feld("Beruf", user.Beruf);
            db.EingangVormerken(eingang);
        }
        var gespeichert = await userManager.UpdateAsync(user);
        if (!gespeichert.Succeeded)
        {
            logger.LogError("Investorenprofil {UserId} nicht gespeichert: {Fehler}", user.Id, string.Join("; ", gespeichert.Errors.Select(e => e.Code)));
            ModelState.AddModelError(string.Empty, "Ihre Angaben konnten nicht gespeichert werden. Bitte versuchen Sie es erneut.");
            Fill(user);
            return Page();
        }
        if (eingang is not null) await MeldenAsync(user, eingang);

        logger.LogInformation("Investorenprofil vervollständigt: {UserId} (wartet auf Freigabe).", user.Id);
        return RedirectToPage("./RegisterConfirmation");
    }

    private async Task MeldenAsync(ApplicationUser u, EingangDaten d)
    {
        static string E(string? s) => WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(s) ? "nicht angegeben" : s);
        try
        {
            var an = string.IsNullOrWhiteSpace(emailOptions.Value.NotifyTo) ? "andrea.krueger@baudorf.de" : emailOptions.Value.NotifyTo;
            await mail.SendAsync(an, "Neue Registrierung wartet auf Freigabe", $"""
                <h2>Neue Registrierung auf baudorf.de</h2>
                <p>Name: {E(u.AnzeigeName)}<br>E-Mail: {E(u.Email)}<br>Telefon: {E(u.PhoneNumber)}<br>Firma: {E(u.Firma)}<br>Investorentyp: {E(u.Investorentyp)}<br>Beruf: {E(u.Beruf)}</p>
                <p style="white-space:pre-wrap">{E(u.Registrierungsgrund)}</p>
                <p><a href="{E(d.Link)}">Zugang prüfen und freigeben</a></p>
                {crm.Value.MailKnopf(d.Schluessel)}
                """);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Benachrichtigung zur Registrierung {UserId} fehlgeschlagen.", u.Id);
        }
    }

    private void Fill(ApplicationUser user)
    {
        AnzeigeName = user.AnzeigeName;
        Email = user.Email;
    }
}
