using System.ComponentModel.DataAnnotations;
using System.Net;
using Baudorf.PropertyCare.Data;
using Baudorf.PropertyCare.Services;
using Baudorf.Shared.Eingang;
using Baudorf.Shared.Email;
using Baudorf.Shared.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Baudorf.PropertyCare.Controllers;

public class AnfrageForm
{
    [MaxLength(120)] public string? Name { get; set; }
    [MaxLength(200)] public string? Email { get; set; }
    [MaxLength(60)] public string? Telefon { get; set; }
    [MaxLength(120)] public string? Ort { get; set; }
    [MaxLength(40)] public string? Anliegen { get; set; }
    [MaxLength(4000)] public string? Nachricht { get; set; }
    public bool Datenschutz { get; set; }
    /// <summary>Honeypot: Menschen sehen das Feld nicht.</summary>
    public string? Website { get; set; }
}

public class KontaktController(
    PcDbContext db, IEmailService mail, ITurnstileVerifier turnstile,
    IOptions<TurnstileOptions> turnstileOptions, IOptions<EmailOptions> emailOptions, IOptions<EingangOptions> crm,
    ILogger<KontaktController> logger) : Controller
{
    private void Vorbereiten() =>
        ViewData["TurnstileSiteKey"] = turnstileOptions.Value.Enabled ? turnstileOptions.Value.SiteKey : null;

    [HttpGet("/kontakt")]
    public IActionResult Index(string? anliegen)
    {
        Vorbereiten();
        var f = new AnfrageForm();
        if (anliegen is not null && Inhalte.Anliegen.Any(a => a.Key == anliegen)) f.Anliegen = anliegen;
        return View(f);
    }

    [HttpGet("/kontakt/danke")]
    public IActionResult Danke() => View();

    [HttpPost("/kontakt")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("anfrage")]
    public async Task<IActionResult> Senden(AnfrageForm f, CancellationToken ct)
    {
        Vorbereiten();
        if (!string.IsNullOrWhiteSpace(f.Website))
        {
            logger.LogWarning("Honeypot ausgelöst, Anfrage verworfen.");
            return Redirect(Url.Content("~/kontakt/danke"));
        }

        string T(string de, string en) => Sprache.T(de, en);
        if (string.IsNullOrWhiteSpace(f.Name)) ModelState.AddModelError(nameof(f.Name), T("Bitte geben Sie Ihren Namen an.", "Please enter your name."));
        if (string.IsNullOrWhiteSpace(f.Email) || !new EmailAddressAttribute().IsValid(f.Email.Trim()))
            ModelState.AddModelError(nameof(f.Email), T("Bitte geben Sie eine gültige E-Mail-Adresse an.", "Please enter a valid email address."));
        var tel = f.Telefon?.Trim() ?? "";
        if (tel.Count(char.IsDigit) < 6) ModelState.AddModelError(nameof(f.Telefon), T("Bitte geben Sie eine Telefonnummer für den Rückruf an.", "Please enter a phone number for a call back."));
        if (string.IsNullOrWhiteSpace(f.Anliegen) || Inhalte.Anliegen.All(a => a.Key != f.Anliegen))
            ModelState.AddModelError(nameof(f.Anliegen), T("Bitte wählen Sie aus, worum es geht.", "Please choose what it is about."));
        if (string.IsNullOrWhiteSpace(f.Nachricht) || f.Nachricht.Trim().Length < 10)
            ModelState.AddModelError(nameof(f.Nachricht), T("Bitte beschreiben Sie kurz Ihre Situation.", "Please briefly describe your situation."));
        if (!f.Datenschutz) ModelState.AddModelError(nameof(f.Datenschutz), T("Bitte bestätigen Sie die Datenschutzhinweise.", "Please confirm the privacy notice."));

        if (turnstile.Enabled && ModelState.IsValid &&
            !await turnstile.VerifyAsync(Request.Form["cf-turnstile-response"].ToString(), null, ct))
            ModelState.AddModelError("", T("Die Sicherheitsprüfung ist fehlgeschlagen. Bitte versuchen Sie es erneut.", "The security check failed. Please try again."));

        if (!ModelState.IsValid) return View("Index", f);

        var a = new Anfrage
        {
            Name = f.Name!.Trim(), Email = f.Email!.Trim(), Telefon = tel, Ort = f.Ort?.Trim(),
            Anliegen = f.Anliegen!, Nachricht = f.Nachricht!.Trim(), Sprache = Sprache.Code,
            DatenschutzAkzeptiertAm = DateTime.UtcNow,
        };
        var anliegen = Inhalte.AnliegenText(a.Anliegen).De;
        var eingang = new EingangDaten
        {
            Art = EingangArten.Anfrage, Name = a.Name, Email = a.Email, Telefon = a.Telefon,
            Betreff = anliegen, Nachricht = a.Nachricht, Sprache = a.Sprache, DatenschutzAm = a.DatenschutzAkzeptiertAm,
        }.Feld("Ort der Immobilie", a.Ort);
        db.Anfragen.Add(a);
        db.EingangVormerken(eingang);
        await db.SaveChangesAsync(ct);

        try
        {
            string E(string? s) => WebUtility.HtmlEncode(s ?? "");
            var body = $"""
                <p><strong>Neue Anfrage über baudorf-propertycare.de</strong> ({(a.Sprache == "en" ? "englisch" : "deutsch")})</p>
                <p>Anliegen: {E(anliegen)}<br>Name: {E(a.Name)}<br>E-Mail: {E(a.Email)}<br>Telefon: {E(a.Telefon)}<br>Ort der Immobilie: {E(a.Ort)}</p>
                <p style="white-space:pre-wrap">{E(a.Nachricht)}</p>
                {crm.Value.MailKnopf(eingang.Schluessel)}
                <p style="color:#888">Anfrage Nr. {a.Id}, {a.ErstelltAm:dd.MM.yyyy HH:mm} UTC. Datenschutzhinweise bestätigt.</p>
                """;
            await mail.SendAsync(emailOptions.Value.NotifyTo, $"Property Care: Anfrage {anliegen}", body, ct);
        }
        catch (Exception ex)
        {
            // Anfrage ist gespeichert; Mailfehler darf den Kunden nicht blockieren.
            logger.LogError(ex, "Benachrichtigung zu Anfrage {Id} fehlgeschlagen.", a.Id);
        }

        return Redirect(Url.Content("~/kontakt/danke"));
    }
}
