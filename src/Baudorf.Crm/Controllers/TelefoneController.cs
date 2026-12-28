using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.App;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>App und Telefone: Telefone freischalten und sperren, Anmeldungen, Versionen. Nur für Admins.</summary>
[Authorize(Policy = CrmRollen.PolicyAdmin)]
public class TelefoneController(CrmDbContext db, TelefonDienst dienst) : CrmController
{
    private const int ProSeite = 100;
    private bool Teil => Request.Headers.XRequestedWith == "fetch";

    [HttpGet("/telefone")]
    public async Task<IActionResult> Index(string? q)
    {
        q = Leer(q) is { } s ? s[..Math.Min(s.Length, 80)] : null;
        var alle = await db.AppTelefone.AsNoTracking().OrderBy(t => t.Gesperrt).ThenByDescending(t => t.GesehenAm).ThenByDescending(t => t.Id).ToListAsync();
        return View(new TelefoneVm
        {
            Q = q, Gesamt = alle.Count, Gesperrt = alle.Count(t => t.Gesperrt), Neueste = await dienst.NeuesteAsync(), Einstellung = await dienst.EinstellungAsync(),
            Telefone = q is null ? alle : [.. alle.Where(t => $"{t.Name} {t.Modell} {t.Email}".Contains(q, StringComparison.CurrentCultureIgnoreCase))],
        });
    }

    [HttpGet("/telefone/{id:int}")]
    public async Task<IActionResult> Telefon(int id)
    {
        if (await db.AppTelefone.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id) is not { } telefon) return NotFound();
        var vm = new TelefonVm
        {
            T = telefon, Neueste = await dienst.NeuesteAsync(), Einstellung = await dienst.EinstellungAsync(),
            Zuletzt = await db.AppEreignisse.AsNoTracking().Where(e => e.TelefonId == id).OrderByDescending(e => e.Id).Take(8).ToListAsync(),
        };
        return Teil ? PartialView("_Telefon", vm) : View("Telefon", vm);
    }

    [HttpPost("/telefone/{id:int}/sperren")]
    public Task<IActionResult> Sperren(int id) => Aendern(id, t => dienst.SperrenAsync(t, Ich), "Telefon gesperrt.");

    [HttpPost("/telefone/{id:int}/abmelden")]
    public Task<IActionResult> Abmelden(int id) => Aendern(id, t => dienst.AbmeldenAsync(t, Ich), "Telefon abgemeldet.");

    [HttpPost("/telefone/{id:int}/entfernen")]
    public async Task<IActionResult> Entfernen(int id)
    {
        if (await db.AppTelefone.FindAsync(id) is not { } t) return NotFound();
        if (!t.Gesperrt) { Fehler("Bitte das Telefon zuerst sperren."); return LocalRedirect("/telefone"); }
        await dienst.EntfernenAsync(t, Ich);
        Hinweis("Telefon aus der Liste entfernt.");
        return LocalRedirect("/telefone");
    }

    private async Task<IActionResult> Aendern(int id, Func<AppTelefon, Task> tun, string text)
    {
        if (await db.AppTelefone.FindAsync(id) is not { } t) return NotFound();
        await tun(t);
        Hinweis(text);
        return LocalRedirect("/telefone");
    }

    // ------------------------------------------------ Telefon hinzufügen

    [HttpGet("/telefone/neu")]
    public async Task<IActionResult> Neu()
    {
        var vm = new TelefonNeuVm { Adresse = $"{Request.Host}/app", Qr = QrCode.Svg($"{Request.Scheme}://{Request.Host}/app"), Personen = await db.Benutzer.AsNoTracking().OrderBy(b => b.Name).ThenBy(b => b.Email).ToListAsync() };
        return Teil ? PartialView("_Neu", vm) : View("Neu", vm);
    }

    [HttpPost("/telefone/code")]
    public async Task<IActionResult> Code(int person)
    {
        if (await db.Benutzer.AsNoTracking().FirstOrDefaultAsync(b => b.Id == person) is not { } b) return NotFound();
        var (eintrag, code) = await dienst.CodeErstellenAsync(b, Ich);
        Response.Headers.CacheControl = "no-store";
        return Json(new { id = eintrag.Id, code, sekunden = TelefonDienst.GueltigMinuten * 60 });
    }

    /// <summary>Hat ein Telefon den Code schon eingegeben? Der Dialog fragt alle paar Sekunden.</summary>
    [HttpGet("/telefone/code/{id:int}")]
    public async Task<IActionResult> CodeStand(int id)
    {
        if (await db.AppCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id) is not { } c) return NotFound();
        var telefon = c.TelefonId is { } t ? await db.AppTelefone.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t) : null;
        Response.Headers.CacheControl = "no-store";
        return Json(new { fertig = telefon is not null, text = telefon is null ? null : Sprache.TF("{0} ist freigeschaltet und gehört jetzt zu {1}.", telefon.Modell, telefon.Name) });
    }

    // ------------------------------------------------ Anmeldungen

    [HttpGet("/telefone/anmeldungen")]
    public async Task<IActionResult> Anmeldungen(string? person, string? zeitraum, int seite = 1)
    {
        person = Leer(person);
        zeitraum = zeitraum is "heute" or "woche" or "monat" ? zeitraum : "";
        seite = Math.Clamp(seite, 1, 1000);
        var q = db.AppEreignisse.AsNoTracking();
        if (person is not null) q = q.Where(e => e.Email == person);
        if (zeitraum != "")
        {
            var ab = Zeit.Heute.AddDays(zeitraum switch { "heute" => 0, "woche" => -6, _ => -29 }).ToDateTime(default);
            q = q.Where(e => e.Zeitpunkt >= ab);
        }
        var zeilen = await q.OrderByDescending(e => e.Id).Skip((seite - 1) * ProSeite).Take(ProSeite + 1).ToListAsync();
        var personen = await db.AppEreignisse.Where(e => e.Email != null).GroupBy(e => e.Email!).Select(g => new { Email = g.Key, Name = g.Max(e => e.Name) }).ToListAsync();
        return View(new TelefonAnmeldungenVm
        {
            Person = person, Zeitraum = zeitraum, Seite = seite, Mehr = zeilen.Count > ProSeite, Zeilen = [.. zeilen.Take(ProSeite)],
            Personen = [.. personen.Select(p => (p.Email, p.Name ?? p.Email)).OrderBy(p => p.Item2)],
        });
    }

    // ------------------------------------------------ Versionen

    [HttpGet("/telefone/versionen")]
    public async Task<IActionResult> Versionen() => View(new TelefonVersionenVm
    {
        Versionen = await db.AppVersionen.AsNoTracking().OrderByDescending(v => v.Code).ToListAsync(), Einstellung = await dienst.EinstellungAsync(),
        Telefone = (await db.AppTelefone.AsNoTracking().Select(t => new { t.VersionCode, t.Gesperrt }).ToListAsync())
            .GroupBy(t => t.VersionCode).ToDictionary(g => g.Key, g => (g.Count(t => !t.Gesperrt), g.Count(t => t.Gesperrt))),
    });

    [HttpPost("/telefone/versionen/mindest")]
    public async Task<IActionResult> Mindest(int code)
    {
        if (code != 0 && !await db.AppVersionen.AnyAsync(v => v.Code == code)) return NotFound();
        await dienst.EinstellenAsync(e => e.MindestCode = code, Ich);
        Hinweis("Gespeichert.");
        return LocalRedirect("/telefone/versionen");
    }

    [HttpPost("/telefone/versionen/anbieten")]
    public async Task<IActionResult> Anbieten(bool an)
    {
        await dienst.EinstellenAsync(e => e.Anbieten = an, Ich);
        Hinweis("Gespeichert.");
        return LocalRedirect("/telefone/versionen");
    }

    /// <summary>Ende der Umstellung: ab jetzt kommt kein Telefon mehr ohne Code hinein.</summary>
    [HttpPost("/telefone/nur-mit-code")]
    public async Task<IActionResult> NurMitCode()
    {
        await dienst.EinstellenAsync(e => e.NurMitCode = true, Ich);
        Hinweis("Ab jetzt funktionieren nur noch freigeschaltete Telefone.");
        return LocalRedirect("/telefone");
    }

    // ------------------------------------------------ Öffentliche Seite auf dem Telefon

    [AllowAnonymous, HttpGet("/app")]
    public async Task<IActionResult> Laden() => View(await dienst.NeuesteAsync());

    /// <summary>Die Datei selbst. Ohne Code nützt sie niemandem etwas.</summary>
    [AllowAnonymous, HttpGet("/app/{datei}")]
    public async Task<IActionResult> Datei(string datei, [FromServices] AppBremse bremse, CancellationToken ct)
    {
        if (await db.AppVersionen.AsNoTracking().FirstOrDefaultAsync(v => v.Datei == datei, ct) is not { } v) return NotFound();
        if (!bremse.Laden(HttpContext.Connection.RemoteIpAddress)) return StatusCode(StatusCodes.Status429TooManyRequests);
        if (await dienst.OeffnenAsync(v, ct) is not { } g) return NotFound();
        Response.ContentLength = v.Groesse;
        return File(g.Inhalt, TelefonDienst.ApkTyp, v.Datei);
    }
}
