using System.ComponentModel.DataAnnotations;
using Baudorf.PropertyCare.Data;
using Baudorf.PropertyCare.Services;
using Baudorf.Shared.Eingang;
using Baudorf.Shared.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Baudorf.PropertyCare.Controllers;

public class ZugangsanfrageForm
{
    [MaxLength(120)] public string? Name { get; set; }
    [MaxLength(200)] public string? Email { get; set; }
    [MaxLength(60)] public string? Telefon { get; set; }
    [MaxLength(200)] public string? Objekt { get; set; }
    public Beziehung? Beziehung { get; set; }
    [MaxLength(1000)] public string? Nachricht { get; set; }
    public bool Datenschutz { get; set; }
    /// <summary>Honeypot.</summary>
    public string? Website { get; set; }
}

[Route("konto")]
public class KontoController(Zugaenge zugaenge, PcDbContext db, ITurnstileVerifier turnstile,
    IOptions<TurnstileOptions> turnstileOptions, ILogger<KontoController> logger) : Controller
{
    [HttpGet("anmelden")]
    public IActionResult Anmelden(string? r)
    {
        var ziel = Url.IsLocalUrl(r) ? r! : "/kundenbereich";
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(ziel);
        ViewData["Ziel"] = ziel;
        return View();
    }

    [HttpGet("anmelden/start")]
    public IActionResult AnmeldenStart(string? r)
    {
        var ziel = Url.IsLocalUrl(r) ? r! : "/kundenbereich";
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(ziel);
        return Challenge(new AuthenticationProperties { RedirectUri = ziel }, OpenIdConnectDefaults.AuthenticationScheme);
    }

    [HttpPost("abmelden")]
    [ValidateAntiForgeryToken]
    public IActionResult Abmelden(string? r) =>
        SignOut(new AuthenticationProperties { RedirectUri = Url.IsLocalUrl(r) ? r : "/konto/abgemeldet" },
            CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme);

    // ------------------------------------------------------------ Einladung

    [HttpGet("einladung/{token}")]
    public async Task<IActionResult> Einladung(string token, CancellationToken ct)
    {
        var (e, status) = await zugaenge.FindenAsync(token, ct);
        ViewData["Token"] = token;
        ViewData["Status"] = status;
        return View("Einladung", e);
    }

    /// <summary>Nach der Anmeldung über Baudorf ID (E-Mail vorbelegt) die Einladung annehmen.</summary>
    [HttpGet("einladung/{token}/annehmen")]
    public async Task<IActionResult> EinladungAnnehmen(string token, bool neu, CancellationToken ct)
    {
        var (e, status) = await zugaenge.FindenAsync(token, ct);
        if (e is null || status != AnnahmeErgebnis.Ok) return RedirectToAction(nameof(Einladung), new { token });

        if (User.Identity?.IsAuthenticated != true)
        {
            var props = new AuthenticationProperties { RedirectUri = Url.Action(nameof(EinladungAnnehmen), new { token }) };
            props.Items["login_hint"] = e.Email;
            // Noch kein Baudorf-ID-Konto: direkt zur Kontoanlage (prompt=create), danach zurück hierher.
            if (neu) props.Items["prompt"] = "create";
            return Challenge(props, OpenIdConnectDefaults.AuthenticationScheme);
        }

        var (_, ergebnis) = await zugaenge.AnnehmenAsync(token, User, ct);
        if (ergebnis == AnnahmeErgebnis.Ok)
        {
            TempData["Hinweis"] = Sprache.T("Willkommen. Ihr Zugang ist eingerichtet.", "Welcome. Your access is set up.");
            return LocalRedirect("/kundenbereich");
        }
        ViewData["Token"] = token;
        ViewData["Status"] = ergebnis;
        ViewData["Angemeldet"] = Kundenzugang.Email(User);
        return View("Einladung", e);
    }

    // ------------------------------------------------------------ Zugang anfragen

    private void Vorbereiten() =>
        ViewData["TurnstileSiteKey"] = turnstileOptions.Value.Enabled ? turnstileOptions.Value.SiteKey : null;

    [HttpGet("zugang-anfragen")]
    public IActionResult ZugangAnfragen()
    {
        Vorbereiten();
        var f = new ZugangsanfrageForm();
        if (Kundenzugang.Email(User) is string m) f.Email = m;
        if (User.FindFirst("name")?.Value is string n) f.Name = n;
        return View(f);
    }

    [HttpPost("zugang-anfragen")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("anfrage")]
    public async Task<IActionResult> ZugangAnfragenSenden(ZugangsanfrageForm f, CancellationToken ct)
    {
        Vorbereiten();
        if (!string.IsNullOrWhiteSpace(f.Website))
        {
            logger.LogWarning("Honeypot (Zugangsanfrage) ausgelöst, verworfen.");
            return RedirectToAction(nameof(ZugangAngefragt));
        }
        string T(string de, string en) => Sprache.T(de, en);
        if (string.IsNullOrWhiteSpace(f.Name)) ModelState.AddModelError(nameof(f.Name), T("Bitte geben Sie Ihren Namen an.", "Please enter your name."));
        if (string.IsNullOrWhiteSpace(f.Email) || !new EmailAddressAttribute().IsValid(f.Email.Trim()))
            ModelState.AddModelError(nameof(f.Email), T("Bitte geben Sie eine gültige E-Mail-Adresse an.", "Please enter a valid email address."));
        var tel = f.Telefon?.Trim() ?? "";
        if (tel.Count(char.IsDigit) < 6) ModelState.AddModelError(nameof(f.Telefon), T("Bitte geben Sie eine Telefonnummer an. Wir rufen vor jeder Freigabe zurück.", "Please enter a phone number. We call back before granting access."));
        if (string.IsNullOrWhiteSpace(f.Objekt) || f.Objekt.Trim().Length < 3)
            ModelState.AddModelError(nameof(f.Objekt), T("Bitte nennen Sie Adresse oder Ort der Immobilie.", "Please enter the address or town of the property."));
        if (f.Beziehung is null || !Enum.IsDefined(f.Beziehung.Value))
            ModelState.AddModelError(nameof(f.Beziehung), T("Bitte wählen Sie Ihre Beziehung zur Immobilie.", "Please choose your relationship to the property."));
        if (!f.Datenschutz) ModelState.AddModelError(nameof(f.Datenschutz), T("Bitte bestätigen Sie die Datenschutzhinweise.", "Please confirm the privacy notice."));

        if (turnstile.Enabled && ModelState.IsValid &&
            !await turnstile.VerifyAsync(Request.Form["cf-turnstile-response"].ToString(), null, ct))
            ModelState.AddModelError("", T("Die Sicherheitsprüfung ist fehlgeschlagen. Bitte versuchen Sie es erneut.", "The security check failed. Please try again."));

        if (!ModelState.IsValid) return View("ZugangAnfragen", f);

        var a = new Zugangsanfrage
        {
            Name = f.Name!.Trim(), Email = Zugaenge.Normalisieren(f.Email!), Telefon = tel, ObjektAngabe = f.Objekt!.Trim(),
            Beziehung = f.Beziehung!.Value, Nachricht = string.IsNullOrWhiteSpace(f.Nachricht) ? null : f.Nachricht.Trim(),
            Sprache = Sprache.Code, DatenschutzAkzeptiertAm = DateTime.UtcNow,
        };
        db.Zugangsanfragen.Add(a);
        zugaenge.Protokollieren("anfrage", a.Email, null, a.Email);
        var eingang = new EingangDaten
        {
            Art = EingangArten.Zugangsanfrage, Name = a.Name, Email = a.Email, Telefon = a.Telefon,
            Betreff = "Zugang zum Kundenbereich", Nachricht = a.Nachricht, Link = zugaenge.VerwaltungUrl,
            Sprache = a.Sprache, DatenschutzAm = a.DatenschutzAkzeptiertAm,
        }.Feld("Objekt", a.ObjektAngabe).Feld("Beziehung zur Immobilie", Zugaenge.BeziehungText(a.Beziehung).De);
        db.EingangVormerken(eingang);
        await db.SaveChangesAsync(ct);
        await zugaenge.AnfrageMeldenAsync(a, eingang.Schluessel, ct);
        return RedirectToAction(nameof(ZugangAngefragt));
    }

    [HttpGet("zugang-angefragt")]
    public IActionResult ZugangAngefragt() => View();

    [HttpGet("abgemeldet")] public IActionResult Abgemeldet() => View();
    [HttpGet("kein-zugang")] public IActionResult KeinZugang() => View();
    [HttpGet("fehler")] public IActionResult Fehler() => View();

    [HttpGet("sprache/{l}")]
    public IActionResult SpracheWechseln(string l, string? r)
    {
        Response.Cookies.Append(Sprache.CookieName, l == "en" ? "en" : "de", Sprache.Cookie());
        return LocalRedirect(Url.IsLocalUrl(r) ? r! : "/kundenbereich");
    }
}
