using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Dokumente der Objekte. Der Kunde sieht sie im Kundenbereich, sobald „Für den Kunden sichtbar“ an ist.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/dokumente")]
public class CareDokumenteController(PcDbContext db, CareDokumente dokumente, IDateiSpeicher speicher) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int? objekt, string? kat)
    {
        var objekte = await db.WahlAsync();
        if (!objekte.Any(o => o.Id == objekt)) objekt = null;
        if (!DokumentKategorien.Alle.Contains(kat)) kat = null;
        var q = db.Dokumente.AsNoTracking().Include(d => d.Objekt).AsQueryable();
        if (objekt is not null) q = q.Where(d => d.ObjektId == objekt);
        if (kat is not null) q = q.Where(d => d.Kategorie == kat);
        return View(new CareDokumenteVm
        {
            Objekte = objekte, Objekt = objekt, Kategorie = kat,
            Zeilen = await q.OrderByDescending(d => d.ErstelltAm).ThenByDescending(d => d.Id).Take(300).ToListAsync(),
        });
    }

    [HttpPost("hochladen"), RequestSizeLimit(CareDokumente.MaxBytes + 1024 * 1024)]
    public async Task<IActionResult> Hochladen(int objektId, IFormFile? datei, string? titel, string? kategorie, bool sichtbar, CancellationToken ct)
    {
        if (!await db.Objekte.AnyAsync(o => o.Id == objektId, ct)) { Fehler("Bitte ein Objekt wählen."); return LocalRedirect("/care/dokumente"); }
        try
        {
            await dokumente.AblegenAsync(objektId, datei, titel, kategorie ?? "", sichtbar, ct);
            await db.SaveChangesAsync(ct);
            Hinweis(sichtbar ? "Dokument hochgeladen. Der Kunde sieht es jetzt." : "Dokument hochgeladen. Der Kunde sieht es noch nicht.");
        }
        catch (CareEingabeException e) { Fehler(e.Message); }
        return LocalRedirect($"/care/dokumente?objekt={objektId}");
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var d = await db.Dokumente.AsNoTracking().Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        return d is null ? NotFound() : View(new CareDokumentVm(d, await dokumente.IstAngebotAsync(id)));
    }

    [HttpPost("{id:int}")]
    public async Task<IActionResult> Speichern(int id, string? titel, string? kategorie, bool sichtbar)
    {
        var d = await db.Dokumente.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        if (CareDokumente.Kuerzen(titel, 160) is not { } t) { Fehler("Bitte einen Titel angeben."); return LocalRedirect($"/care/dokumente/{id}"); }
        d.Titel = t;
        if (d.Kategorie != DokumentKategorien.VonIhnen && !await dokumente.IstAngebotAsync(id))
        {
            if (!DokumentKategorien.Alle.Contains(kategorie) || kategorie == DokumentKategorien.VonIhnen) return BadRequest();
            d.Kategorie = kategorie!;
            d.Veroeffentlicht = sichtbar;
        }
        await db.SaveChangesAsync();
        Hinweis("Änderungen gespeichert.");
        return LocalRedirect($"/care/dokumente?objekt={d.ObjektId}");
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        var d = await db.Dokumente.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        if (await dokumente.IstAngebotAsync(id))
        {
            Fehler("Dieses Angebot gehört zu einem Hinweis und kann hier nicht gelöscht werden.");
            return LocalRedirect($"/care/dokumente/{id}");
        }
        await dokumente.LoeschenAsync(d);
        Hinweis("Dokument gelöscht.");
        return LocalRedirect($"/care/dokumente?objekt={d.ObjektId}");
    }

    [HttpGet("{id:int}/datei")]
    public async Task<IActionResult> Datei(int id)
    {
        var d = await db.Dokumente.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        var datei = d is null ? null : await speicher.OeffnenAsync(d.Pfad, HttpContext.RequestAborted);
        if (datei is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        // Immer als Download: fremde Dateien nie im Fenster des CRM ausführen
        return File(datei.Inhalt, d!.ContentType, d.Titel + Path.GetExtension(d.Pfad));
    }
}
