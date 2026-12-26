using System.Net;
using Baudorf.Shared.Eingang;
using Baudorf.Web.Data;
using Baudorf.Web.Models;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Models.ViewModels;
using Baudorf.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.Web.Controllers;

public class KontaktController(
    ApplicationDbContext db,
    IEmailService email,
    ITurnstileVerifier turnstile,
    IOptions<TurnstileOptions> turnstileOptions,
    IOptions<EmailOptions> emailOptions,
    IOptions<EingangOptions> crm,
    IOptions<SiteOptions> site,
    ILogger<KontaktController> logger) : Controller
{
    /// <summary>Site-Key fürs Turnstile-Widget; null = CAPTCHA deaktiviert (z. B. lokal ohne Keys).</summary>
    private string? TurnstileSiteKey => turnstileOptions.Value.Enabled ? turnstileOptions.Value.SiteKey : null;

    [HttpGet]
    public async Task<IActionResult> Index(string? objekt)
    {
        ViewData["TurnstileSiteKey"] = TurnstileSiteKey;
        var vm = new KontaktViewModel();

        if (!string.IsNullOrWhiteSpace(objekt))
        {
            var p = await db.Properties.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Slug == objekt && x.IstVeroeffentlicht);
            if (p is not null)
            {
                vm.ObjektSlug = p.Slug;
                vm.ObjektTitel = p.Titel;
                vm.Interesse = InterestType.KaeuferPrivatinvestor;
                vm.Nachricht = $"Ich interessiere mich für das Objekt \"{p.Titel}\" und bitte um vertrauliche Informationen.";
            }
        }

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kontakt")]
    public async Task<IActionResult> Senden(KontaktViewModel vm)
    {
        ViewData["TurnstileSiteKey"] = TurnstileSiteKey;

        // Honeypot: ausgefülltes verstecktes Feld → Bot. Stillschweigend "Erfolg" zeigen, nichts speichern.
        if (!string.IsNullOrWhiteSpace(vm.Website))
        {
            logger.LogWarning("Honeypot ausgelöst — Anfrage verworfen.");
            ViewData["Gesendet"] = true;
            return View(nameof(Index), new KontaktViewModel());
        }

        // CAPTCHA (nur wenn konfiguriert) — Bots aussperren.
        if (turnstile.Enabled)
        {
            var token = Request.Form["cf-turnstile-response"].ToString();
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
            if (!await turnstile.VerifyAsync(token, ip))
            {
                ModelState.AddModelError(string.Empty, "Die Sicherheitsprüfung ist fehlgeschlagen. Bitte versuchen Sie es erneut.");
            }
        }

        if (!ModelState.IsValid)
            return View(nameof(Index), vm);

        var objekt = string.IsNullOrWhiteSpace(vm.ObjektSlug) ? null : await db.Properties
            .Where(p => p.Slug == vm.ObjektSlug)
            .Select(p => new { p.Id, p.Titel, p.Slug })
            .FirstOrDefaultAsync();

        var lead = new Lead
        {
            Vorname = vm.Vorname.Trim(),
            Nachname = vm.Nachname.Trim(),
            Email = vm.Email.Trim(),
            Telefon = vm.Telefon?.Trim(),
            Firma = vm.Firma?.Trim(),
            Strasse = vm.Strasse?.Trim(),
            Plz = vm.Plz?.Trim(),
            Ort = vm.Ort?.Trim(),
            Interesse = vm.Interesse,
            Nachricht = vm.Nachricht.Trim(),
            PropertyId = objekt?.Id,
            Status = LeadStatus.Neu,
            DsgvoAkzeptiert = vm.DsgvoAkzeptiert,
            IpAdresse = HttpContext.Connection.RemoteIpAddress?.ToString()
        };

        var eingang = new EingangDaten
        {
            Art = objekt is null ? EingangArten.Anfrage : EingangArten.Objektanfrage,
            Vorname = lead.Vorname, Nachname = lead.Nachname, Firma = lead.Firma, Email = lead.Email, Telefon = lead.Telefon,
            Strasse = lead.Strasse, Plz = lead.Plz, Ort = lead.Ort,
            Betreff = objekt?.Titel ?? lead.Interesse.Label(), Nachricht = lead.Nachricht,
            Link = objekt is null ? null : SeoUrls.Absolute(Request, site.Value, $"/Immobilien/Details/{Uri.EscapeDataString(objekt.Slug)}"),
            DatenschutzAm = lead.DsgvoAkzeptiert ? DateTime.UtcNow : null,
        }.Feld("Interesse", lead.Interesse.Label()).Feld("Objekt", objekt?.Titel);

        // Eigener Datensatz und Vormerkung fürs CRM in einer Transaktion
        db.Leads.Add(lead);
        db.EingangVormerken(eingang);
        await db.SaveChangesAsync();

        await NotifyAdminAsync(lead, objekt?.Titel, eingang.Schluessel);

        ViewData["Gesendet"] = true;
        return View(nameof(Index), new KontaktViewModel());
    }

    private async Task NotifyAdminAsync(Lead lead, string? objektTitel, Guid schluessel)
    {
        try
        {
            var adminEmail = string.IsNullOrWhiteSpace(emailOptions.Value.NotifyTo)
                ? "andrea.krueger@baudorf.de"
                : emailOptions.Value.NotifyTo;

            var objektZeile = objektTitel is null ? "" : $"<p><strong>Objekt:</strong> {WebUtility.HtmlEncode(objektTitel)}</p>";
            var body = $"""
                <h2>Neue Anfrage über das Kontaktformular</h2>
                <p><strong>Name:</strong> {WebUtility.HtmlEncode(lead.Vorname)} {WebUtility.HtmlEncode(lead.Nachname)}</p>
                <p><strong>E-Mail:</strong> {WebUtility.HtmlEncode(lead.Email)}</p>
                <p><strong>Telefon:</strong> {WebUtility.HtmlEncode(lead.Telefon ?? "—")}</p>
                <p><strong>Firma:</strong> {WebUtility.HtmlEncode(lead.Firma ?? "—")}</p>
                <p><strong>Anschrift:</strong> {WebUtility.HtmlEncode(lead.Strasse ?? "—")}, {WebUtility.HtmlEncode(lead.Plz ?? "")} {WebUtility.HtmlEncode(lead.Ort ?? "")}</p>
                <p><strong>Interesse:</strong> {WebUtility.HtmlEncode(lead.Interesse.Label())}</p>
                {objektZeile}
                <p><strong>Nachricht:</strong><br />{WebUtility.HtmlEncode(lead.Nachricht).Replace("\n", "<br />")}</p>
                {crm.Value.MailKnopf(schluessel)}
                """;

            await email.SendAsync(adminEmail, "Neue Anfrage — Baudorf Website", body);
        }
        catch (Exception ex)
        {
            // Mailversand darf die Lead-Speicherung nicht scheitern lassen.
            logger.LogError(ex, "Admin-Benachrichtigung für Lead {LeadId} fehlgeschlagen.", lead.Id);
        }
    }
}
