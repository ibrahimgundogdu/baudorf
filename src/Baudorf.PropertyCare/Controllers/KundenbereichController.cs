using System.Net;
using Baudorf.PropertyCare.Data;
using Baudorf.PropertyCare.Services;
using Baudorf.Shared.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.PropertyCare.Controllers;

public record Aktivitaet(DateTime Zeit, string Icon, string Titel, string Text, string? Link);

public class UebersichtVm
{
    public List<Objekt> Objekte { get; set; } = [];
    public Dictionary<int, Bericht?> LetzterBericht { get; set; } = [];
    public List<Hinweis> OffeneHinweise { get; set; } = [];
    public Besuch? NaechsterBesuch { get; set; }
    public List<Aktivitaet> Aktivitaeten { get; set; } = [];
}

[Authorize(Policy = Rollen.PolicyKunde)]
[Route("kundenbereich")]
public class KundenbereichController(
    PcDbContext db, Kundenzugang zugang, IEmailService mail, IOptions<EmailOptions> emailOptions,
    ILogger<KundenbereichController> logger) : Controller
{
    private string Name => User.FindFirst("name")?.Value ?? User.FindFirst("email")?.Value ?? "";

    public override void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context)
    {
        ViewData["Kunde"] = Name;
        base.OnActionExecuting(context);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int? objekt)
    {
        var objekte = await zugang.Objekte(User).OrderBy(o => o.Id).ToListAsync();
        ViewData["Nav"] = "uebersicht";
        if (objekte.Count == 0) return View("Leer");

        var ids = objekte.Select(o => o.Id).ToList();
        if (objekt is int f && ids.Contains(f)) ids = [f];
        ViewData["Filter"] = objekt;

        var vm = new UebersichtVm { Objekte = objekte };
        var berichte = await db.Berichte.AsNoTracking().Where(b => ids.Contains(b.ObjektId) && b.Veroeffentlicht)
            .OrderByDescending(b => b.Beginn).Take(30).Select(b => new { b.Id, b.ObjektId, b.Nummer, b.Beginn, b.Status, b.VeroeffentlichtAm, Fotos = b.Fotos.Count })
            .ToListAsync();
        foreach (var o in objekte)
        {
            var b = berichte.FirstOrDefault(x => x.ObjektId == o.Id);
            vm.LetzterBericht[o.Id] = b is null ? null : new Bericht { Id = b.Id, Nummer = b.Nummer, Beginn = b.Beginn, Status = b.Status };
        }
        vm.OffeneHinweise = await db.Hinweise.AsNoTracking().Include(h => h.Objekt)
            .Where(h => ids.Contains(h.ObjektId) && h.Status == HinweisStatus.Offen).OrderByDescending(h => h.ErstelltAm).ToListAsync();
        vm.NaechsterBesuch = await db.Besuche.AsNoTracking().Include(b => b.Objekt)
            .Where(b => ids.Contains(b.ObjektId) && b.GeplantAm >= DateTime.UtcNow.Date).OrderBy(b => b.GeplantAm).FirstOrDefaultAsync();

        var name = objekte.ToDictionary(o => o.Id, o => $"{o.Bezeichnung} {o.Ort}");
        foreach (var b in berichte.Take(6))
            vm.Aktivitaeten.Add(new(b.VeroeffentlichtAm ?? b.Beginn, "file", Sprache.T("Kontrollbericht veröffentlicht", "Inspection report published"),
                $"{name[b.ObjektId]} · {b.Fotos} {(b.Fotos == 1 ? Sprache.T("Foto", "photo") : Sprache.T("Fotos", "photos"))}", $"/kundenbereich/bericht/{b.Id}"));
        foreach (var h in await db.Hinweise.AsNoTracking().Where(h => ids.Contains(h.ObjektId)).OrderByDescending(h => h.ErstelltAm).Take(4).ToListAsync())
            vm.Aktivitaeten.Add(new(h.ErstelltAm, "alert", Sprache.T("Neuer Hinweis: ", "New note: ") + h.Titel, name[h.ObjektId], "/kundenbereich/hinweise"));
        foreach (var d in await db.Dokumente.AsNoTracking().Where(d => ids.Contains(d.ObjektId)).OrderByDescending(d => d.ErstelltAm).Take(4).ToListAsync())
            vm.Aktivitaeten.Add(new(d.ErstelltAm, "doc", Sprache.T("Dokument hinzugefügt: ", "Document added: ") + d.Titel, name[d.ObjektId], "/kundenbereich/dokumente"));
        foreach (var s in await db.Schluessel.AsNoTracking().Where(s => ids.Contains(s.ObjektId)).OrderByDescending(s => s.Zeitpunkt).Take(4).ToListAsync())
            vm.Aktivitaeten.Add(new(s.Zeitpunkt, "key", s.Text, name[s.ObjektId], "/kundenbereich/schluessel"));
        vm.Aktivitaeten = vm.Aktivitaeten.OrderByDescending(a => a.Zeit).Take(8).ToList();
        return View(vm);
    }

    [HttpGet("berichte")]
    public async Task<IActionResult> Berichte()
    {
        ViewData["Nav"] = "berichte";
        var ids = await zugang.Objekte(User).Select(o => o.Id).ToListAsync();
        var liste = await db.Berichte.AsNoTracking().Include(b => b.Objekt).Include(b => b.Fotos)
            .Where(b => ids.Contains(b.ObjektId) && b.Veroeffentlicht).OrderByDescending(b => b.Beginn).Take(200).ToListAsync();
        return View(liste);
    }

    [HttpGet("bericht/{id:int}")]
    public async Task<IActionResult> Bericht(int id)
    {
        ViewData["Nav"] = "berichte";
        var b = await db.Berichte.AsNoTracking()
            .Include(x => x.Objekt).Include(x => x.Fotos).Include(x => x.PruefPunkte).Include(x => x.Zaehlerstaende)
            .FirstOrDefaultAsync(x => x.Id == id && x.Veroeffentlicht);
        if (b is null || !await zugang.DarfAsync(User, b.ObjektId)) return NotFound();
        ViewData["Hinweise"] = await db.Hinweise.AsNoTracking().Where(h => h.BerichtId == id || (h.ObjektId == b.ObjektId && h.Status == HinweisStatus.Offen)).ToListAsync();
        return View(b);
    }

    [HttpGet("hinweise")]
    public async Task<IActionResult> Hinweise()
    {
        ViewData["Nav"] = "hinweise";
        var ids = await zugang.Objekte(User).Select(o => o.Id).ToListAsync();
        return View(await db.Hinweise.AsNoTracking().Include(h => h.Objekt).Where(h => ids.Contains(h.ObjektId))
            .OrderBy(h => h.Status).ThenByDescending(h => h.ErstelltAm).Take(200).ToListAsync());
    }

    [HttpPost("hinweis/{id:int}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> HinweisEntscheiden(int id, string aktion, string? text)
    {
        var h = await db.Hinweise.Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        if (h is null || !await zugang.DarfAsync(User, h.ObjektId)) return NotFound();
        if (h.Status != HinweisStatus.Offen) return RedirectToAction(nameof(Hinweise));

        if (aktion == "freigeben") h.Status = HinweisStatus.Freigegeben;
        else if (aktion == "rueckfrage" && !string.IsNullOrWhiteSpace(text))
        {
            h.Status = HinweisStatus.Rueckfrage;
            h.Rueckfrage = text.Trim()[..Math.Min(text.Trim().Length, 2000)];
        }
        else return RedirectToAction(nameof(Hinweise));
        h.EntschiedenAm = DateTime.UtcNow;
        h.EntschiedenVon = Name;
        await db.SaveChangesAsync();

        var was = h.Status == HinweisStatus.Freigegeben ? "freigegeben" : "Rückfrage gestellt";
        await BenachrichtigenAsync($"Property Care: Hinweis {was} ({h.Objekt.Bezeichnung} {h.Objekt.Ort})",
            $"<p><strong>{E(Name)}</strong> hat den Hinweis <strong>{E(h.Titel)}</strong> zu {E(h.Objekt.Bezeichnung)} {E(h.Objekt.Ort)} {was}.</p>"
            + (h.Rueckfrage is null ? "" : $"<p style=\"white-space:pre-wrap\">{E(h.Rueckfrage)}</p>"));
        TempData["Hinweis"] = h.Status == HinweisStatus.Freigegeben
            ? Sprache.T("Danke, die Freigabe ist bei uns angekommen.", "Thank you, your approval has been received.")
            : Sprache.T("Danke, wir melden uns zu Ihrer Rückfrage.", "Thank you, we will get back to you about your question.");
        return RedirectToAction(nameof(Hinweise));
    }

    [HttpGet("dokumente")]
    public async Task<IActionResult> Dokumente()
    {
        ViewData["Nav"] = "dokumente";
        var ids = await zugang.Objekte(User).Select(o => o.Id).ToListAsync();
        return View(await db.Dokumente.AsNoTracking().Include(d => d.Objekt).Where(d => ids.Contains(d.ObjektId))
            .OrderBy(d => d.Kategorie).ThenByDescending(d => d.ErstelltAm).ToListAsync());
    }

    [HttpGet("schluessel")]
    public async Task<IActionResult> Schluessel()
    {
        ViewData["Nav"] = "schluessel";
        var ids = await zugang.Objekte(User).Select(o => o.Id).ToListAsync();
        return View(await db.Schluessel.AsNoTracking().Include(s => s.Objekt).Where(s => ids.Contains(s.ObjektId))
            .OrderByDescending(s => s.Zeitpunkt).Take(200).ToListAsync());
    }

    [HttpPost("besuch/{id:int}/wunsch")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> BesuchWunsch(int id, string? text)
    {
        var b = await db.Besuche.Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        if (b is null || !await zugang.DarfAsync(User, b.ObjektId)) return NotFound();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var neu = text.Trim()[..Math.Min(text.Trim().Length, 500)];
            var alle = string.IsNullOrEmpty(b.KundenWunsch) ? neu : b.KundenWunsch + "\n" + neu;
            b.KundenWunsch = alle.Length > 2000 ? alle[..2000] : alle;
            await db.SaveChangesAsync();
            await BenachrichtigenAsync($"Property Care: Wunsch zum Besuch am {b.GeplantAm:dd.MM.yyyy}",
                $"<p><strong>{E(Name)}</strong> ({E(b.Objekt.Bezeichnung)} {E(b.Objekt.Ort)}):</p><p style=\"white-space:pre-wrap\">{E(neu)}</p>");
            TempData["Hinweis"] = Sprache.T("Ihr Wunsch wurde zum Besuch hinzugefügt.", "Your request has been added to the visit.");
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("anliegen")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> Anliegen(string? text, string? zurueck)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim()[..Math.Min(text.Trim().Length, 3000)];
            await BenachrichtigenAsync("Property Care: Anliegen aus dem Kundenbereich",
                $"<p><strong>{E(Name)}</strong> ({E(User.FindFirst("email")?.Value)}):</p><p style=\"white-space:pre-wrap\">{E(t)}</p>");
            TempData["Hinweis"] = Sprache.T("Danke, Ihr Anliegen ist bei uns angekommen.", "Thank you, your request has been received.");
        }
        return LocalRedirect(Url.IsLocalUrl(zurueck) ? zurueck! : "/kundenbereich");
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    private async Task BenachrichtigenAsync(string betreff, string html)
    {
        try { await mail.SendAsync(emailOptions.Value.NotifyTo, betreff, html); }
        catch (Exception ex) { logger.LogError(ex, "Benachrichtigung fehlgeschlagen: {Betreff}", betreff); }
    }
}
