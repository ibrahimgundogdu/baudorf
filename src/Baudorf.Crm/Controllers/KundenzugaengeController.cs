using Baudorf.Crm.Services.Protokollierung;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Shared.Eingang;
using Baudorf.Shared.Email;
using Baudorf.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.Crm.Controllers;

/// <summary>Registrierte Kunden von baudorf.de: Zugang zu geschützten (Off-Market-)Immobilien freigeben oder entziehen.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/kunden")]
public class KundenzugaengeController(
    ApplicationDbContext db, CrmDbContext crm, WebStatus web, IEmailService mail, IOptions<EmailOptions> emailOptions,
    IWebHostEnvironment env, Protokollant protokollant, ILogger<KundenzugaengeController> logger) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string filter = "alle", string? q = null)
    {
        if (filter is not ("wartend" or "freigegeben")) filter = "alle";
        q = Leer(q);
        var alle = await db.Kunden().AlsZugang().ToListAsync();
        var zeilen = alle.Where(k => filter switch { "wartend" => k.Wartet, "freigegeben" => k.Freigegeben, _ => true });
        if (q is not null)
            zeilen = zeilen.Where(k => new[] { k.Name, k.Email, k.Firma, k.Telefon }.Any(s => s?.Contains(q, StringComparison.CurrentCultureIgnoreCase) == true));
        return View(new KundenzugaengeVm(
            zeilen.OrderByDescending(k => k.Wartet).ThenByDescending(k => k.ErstelltAm).ToList(),
            filter, q, alle.Count, alle.Count(k => k.Wartet), alle.Count(k => k.Freigegeben)));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Details(string id)
    {
        var k = await db.Kunden().Where(u => u.Id == id).AlsZugang().FirstOrDefaultAsync();
        if (k is null) return NotFound();
        var aufrufe = await db.PropertyViews.Where(v => v.UserId == id).GroupBy(v => new { v.PropertyId, v.Property!.Titel })
            .Select(g => new KundenAufruf(g.Key.PropertyId, g.Key.Titel, g.Count(), g.Max(v => v.CreatedAt))).ToListAsync();
        var anmeldungen = db.LoginEvents.Where(l => l.UserId == id);
        return View(new KundenzugangVm(k, aufrufe.OrderByDescending(a => a.Zuletzt).Take(20).ToList(),
            await anmeldungen.CountAsync(), await anmeldungen.MaxAsync(l => (DateTimeOffset?)l.CreatedAt)));
    }

    [HttpPost("{id}/freigeben")]
    public async Task<IActionResult> Freigeben(string id, bool benachrichtigen)
    {
        var k = await db.Kunden().Where(u => u.Id == id).AlsZugang().FirstOrDefaultAsync();
        if (k is null) return NotFound();

        // Bedingung im UPDATE: bei Doppelklick gibt es nur eine Freigabe und nur eine E-Mail.
        var jetzt = DateTimeOffset.UtcNow;
        var n = await db.Kunden().Wartend().Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IstFreigegeben, true).SetProperty(u => u.FreigegebenAm, jetzt));
        if (n == 0)
        {
            Fehler(k.AgbAm is null ? "Die Person hat die Registrierung noch nicht abgeschlossen und die AGB noch nicht akzeptiert. Die Freigabe ist danach möglich."
                : "Die Freigabe wurde inzwischen schon geändert.");
            return LocalRedirect($"/web/kunden/{id}");
        }
        await protokollant.KundenkontoAsync(db, id, k.Name, new Feldwechsel("IstFreigegeben", "Nein", "Ja"));
        logger.LogInformation("Off-Market-Zugang {Id} freigegeben von {Person}.", id, Ich);

        // Die Registrierung im Posteingang ist damit erledigt.
        var ende = "/" + id;
        await crm.Eingaenge.Where(e => e.Quelle == EingangQuellen.Web && e.Art == EingangArten.Registrierung && e.Status != EingangStatus.Erledigt && e.Link != null && e.Link.EndsWith(ende))
            .ProtokolliertAsync(crm, q => q.ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, EingangStatus.Erledigt).SetProperty(e => e.ErledigtAm, Zeit.Jetzt)
                .SetProperty(e => e.ErledigtVon, Ich).SetProperty(e => e.Zustaendig, e => e.Zustaendig ?? Ich)));

        if (!benachrichtigen) Hinweis("Zugang freigegeben.");
        else if (await MeldenAsync(k)) Hinweis("Zugang freigegeben. Die Person wurde per E-Mail benachrichtigt.");
        else Fehler("Der Zugang ist freigegeben, aber die E-Mail konnte nicht gesendet werden. Bitte die Person selbst informieren.");
        return LocalRedirect($"/web/kunden/{id}");
    }

    [HttpPost("{id}/entziehen")]
    public async Task<IActionResult> Entziehen(string id)
    {
        if (!await db.Kunden().AnyAsync(u => u.Id == id)) return NotFound();
        var n = await db.Kunden().Where(u => u.Id == id && u.IstFreigegeben)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IstFreigegeben, false).SetProperty(u => u.FreigegebenAm, (DateTimeOffset?)null));
        if (n == 0) Fehler("Die Freigabe wurde inzwischen schon geändert.");
        else
        {
            await protokollant.KundenkontoAsync(db, id, await db.Kunden().Where(u => u.Id == id).Select(u => u.AnzeigeName ?? u.Email).FirstOrDefaultAsync(), new Feldwechsel("IstFreigegeben", "Ja", "Nein"));
            logger.LogInformation("Off-Market-Zugang {Id} entzogen von {Person}.", id, Ich);
            Hinweis("Freigabe entzogen.");
        }
        return LocalRedirect($"/web/kunden/{id}");
    }

    /// <summary>
    /// Löscht das Kundenkonto auf baudorf.de samt Merkliste; Statistik bleibt ohne Namen. Die Datenbankfunktion
    /// (Migration KundenkontoLoeschen) weist Konten des Personals ab, mehr darf die Rolle des CRM nicht löschen.
    /// </summary>
    [HttpPost("{id}/loeschen")]
    public async Task<IActionResult> Loeschen(string id)
    {
        if (!await db.Kunden().AnyAsync(u => u.Id == id)) return NotFound();
        if (!(await db.Database.SqlQuery<bool>($"SELECT kundenkonto_loeschen({id}) AS \"Value\"").ToListAsync()).Single()) return NotFound();
        await protokollant.KundenkontoAsync(db, id, null);
        logger.LogInformation("Kundenkonto {Id} gelöscht von {Person}.", id, Ich);
        Hinweis("Kundenkonto gelöscht.");
        return LocalRedirect("/web/kunden");
    }

    private async Task<bool> MeldenAsync(Kundenzugang k)
    {
        if (string.IsNullOrWhiteSpace(k.Email) || (!emailOptions.Value.IsConfigured && !env.IsDevelopment())) return false;
        try { await mail.FreigabeMeldenAsync(k, web.BaseUrl); return true; }
        catch (Exception e) { logger.LogError(e, "E-Mail zur Freigabe {Id} fehlgeschlagen.", k.Id); return false; }
    }
}
