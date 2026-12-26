using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Kontrollberichte schreiben. Die POST-Endpunkte unter {id} ruft care.js einzeln und wiederholbar auf (Funklöcher).</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/berichte")]
public class CareBerichteController(PcDbContext db, BerichtService berichte) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int? objekt, string? status)
    {
        var basis = db.Berichte.AsNoTracking();
        if (objekt is not null) basis = basis.Where(b => b.ObjektId == objekt);
        if (status == "entwurf") basis = basis.Where(b => !b.Veroeffentlicht);
        else if (status == "veroeffentlicht") basis = basis.Where(b => b.Veroeffentlicht);
        else status = null;
        return View(new CareBerichteVm
        {
            Objekt = objekt, Status = status,
            Objekte = (await db.Objekte.AsNoTracking().OrderBy(o => o.Ort).Select(o => new { o.Id, Name = o.Bezeichnung + ", " + o.Ort }).ToListAsync()).Select(o => (o.Id, o.Name)).ToList(),
            Zeilen = await basis.OrderByDescending(b => b.Beginn).Take(200).Select(CareController.AlsZeile(db)).ToListAsync(),
        });
    }

    /// <summary>Bericht ohne geplanten Besuch.</summary>
    [HttpPost("neu")]
    public async Task<IActionResult> Neu(int objektId) =>
        await berichte.OhneTerminAsync(objektId, Ich) is int id ? LocalRedirect($"/care/berichte/{id}") : NotFound();

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var vm = await berichte.EditorAsync(id);
        if (vm is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return vm.Bericht.Veroeffentlicht ? LocalRedirect($"/care/berichte/{id}/fertig") : View(vm);
    }

    [HttpGet("{id:int}/vorschau")]
    public async Task<IActionResult> Vorschau(int id)
    {
        Response.Headers.CacheControl = "no-store";
        return await berichte.VorschauAsync(id) is { } v ? PartialView("_Vorschau", v) : NotFound();
    }

    [HttpGet("{id:int}/fertig")]
    public async Task<IActionResult> Fertig(int id, bool neu = false)
    {
        var v = await berichte.VorschauAsync(id);
        if (v is null) return NotFound();
        if (!v.Bericht.Veroeffentlicht) return LocalRedirect($"/care/berichte/{id}");
        var ab = Ortszeit.Utc(Zeit.Jetzt.Date);
        var n = !neu ? null : await db.Besuche.AsNoTracking().Include(b => b.Objekt)
            .Where(b => b.Objekt.Aktiv && b.GeplantAm >= ab && !db.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht)).OrderBy(b => b.GeplantAm).FirstOrDefaultAsync();
        return View(new CareFertigVm
        {
            Bericht = v.Bericht, Vorschau = v, Neu = neu, KundenUrl = berichte.KundenUrl(id),
            Naechster = n is null ? null : new CareBesuch(n.Id, n.ObjektId, n.Objekt.Bezeichnung, n.Objekt.Ort, Ortszeit.Lokal(n.GeplantAm), n.Durch, [], null, null,
                n.Objekt.TitelbildPfad is null ? null : $"/care/titelbild/{n.ObjektId}", null),
        });
    }

    // ------------------------------------------------------------------ Einzeln speichern

    private async Task<IActionResult> Speichern(Func<Task> tun)
    {
        try { await tun(); }
        catch (CareEingabeException e) { return BadRequest(e.Message); }
        return Json(new { ok = true });
    }

    [HttpPost("{id:int}/feld")]
    public Task<IActionResult> Feld(int id, string name, string? wert) => Speichern(() => berichte.FeldAsync(id, name, wert));

    [HttpPost("{id:int}/punkt")]
    public Task<IActionResult> Punkt(int id, int punkt, string zustand, string? ergebnis) => Speichern(() => berichte.PunktAsync(id, punkt, zustand, ergebnis));

    [HttpPost("{id:int}/aufgabe")]
    public Task<IActionResult> Aufgabe(int id, int aufgabe, bool erledigt) => Speichern(() => berichte.AufgabeAsync(id, aufgabe, erledigt));

    [HttpPost("{id:int}/zaehler")]
    public Task<IActionResult> Zaehler(int id, string art, string? wert) => Speichern(() => berichte.ZaehlerAsync(id, art, wert));

    [HttpPost("{id:int}/foto"), RequestSizeLimit(12 * 1024 * 1024)]
    public Task<IActionResult> Foto(int id, Guid clientId, string? raum, long zeit, int? punkt, IFormFile? datei, CancellationToken ct) =>
        Speichern(() => berichte.FotoAsync(id, clientId, raum, zeit, punkt, datei, ct));

    [HttpPost("{id:int}/foto/raum")]
    public Task<IActionResult> FotoRaum(int id, Guid clientId, string? raum) => Speichern(() => berichte.FotoRaumAsync(id, clientId, raum));

    [HttpPost("{id:int}/foto/loeschen")]
    public Task<IActionResult> FotoLoeschen(int id, Guid clientId) => Speichern(() => berichte.FotoLoeschenAsync(id, clientId));

    [HttpPost("{id:int}/hinweis"), RequestSizeLimit(17 * 1024 * 1024)]
    public Task<IActionResult> Hinweis(int id, Guid clientId, string? titel, string? text, bool empfehlung, string? betrag, string? von, int? punkt, IFormFile? pdf, CancellationToken ct) =>
        Speichern(() => berichte.HinweisAsync(id, new CareHinweisDaten(clientId, titel ?? "", text ?? "", empfehlung, betrag, von, null, punkt), pdf, Ich, ct));

    [HttpPost("{id:int}/hinweis/loeschen")]
    public Task<IActionResult> HinweisLoeschen(int id, Guid clientId) => Speichern(() => berichte.HinweisLoeschenAsync(id, clientId));

    // ------------------------------------------------------------------ Abschluss

    [HttpPost("{id:int}/veroeffentlichen")]
    public async Task<IActionResult> Veroeffentlichen(int id, int[]? empfaenger, CancellationToken ct)
    {
        try
        {
            var (ok, fehler) = await berichte.VeroeffentlichenAsync(id, empfaenger ?? [], ct);
            TempData["Benachrichtigt"] = string.Join(", ", ok);
            if (fehler.Count > 0) Fehler(TF("Der Bericht ist veröffentlicht, aber die E-Mail an {0} konnte nicht gesendet werden.", string.Join(", ", fehler)));
            return LocalRedirect($"/care/berichte/{id}/fertig?neu=true");
        }
        catch (CareEingabeException e)
        {
            Fehler(e.Message);
            return LocalRedirect($"/care/berichte/{id}#vorschau");
        }
    }

    [HttpPost("{id:int}/zurueckziehen")]
    public async Task<IActionResult> Zurueckziehen(int id)
    {
        try { await berichte.ZurueckziehenAsync(id); }
        catch (CareEingabeException e) { Fehler(e.Message); }
        return LocalRedirect($"/care/berichte/{id}");
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        try { await berichte.LoeschenAsync(id); }
        catch (CareEingabeException e)
        {
            Fehler(e.Message);
            return LocalRedirect($"/care/berichte/{id}");
        }
        Hinweis("Entwurf gelöscht.");
        return LocalRedirect("/care/berichte");
    }
}
