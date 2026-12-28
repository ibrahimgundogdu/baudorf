using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

[Route("suchprofile")]
public class SuchprofileController(CrmDbContext db, SuchprofilService profile, OrtsIndex orte) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string tab = "alle", string? q = null, int? preis = null, int? merkmal = null, int seite = 1) =>
        View(await profile.ListeAsync(tab, Leer(q), preis, merkmal, seite, 50));

    [HttpGet("neu"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Neu(int? kontaktId, string? returnUrl) =>
        View("Formular", await profile.ListenAsync(new() { KontaktId = kontaktId, Vermarktungsart = "Kauf", Umkreis = "20", ReturnUrl = returnUrl }));

    [HttpPost("neu"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Neu(SuchprofilForm f)
    {
        f.Id = 0;
        await profile.PruefenAsync(f, ModelState);
        if (!ModelState.IsValid) return View("Formular", await profile.ListenAsync(f));
        var s = SuchprofilService.Uebernehmen(f, new() { ErstelltAm = Zeit.Jetzt });
        await profile.ZuordnenAsync(f, s);
        db.Suchprofile.Add(s);
        await db.SaveChangesAsync();
        Hinweis("Suchprofil angelegt.");
        return Zurueck(f.ReturnUrl, "/suchprofile");
    }

    [HttpGet("{id:int}"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bearbeiten(int id, string? returnUrl)
    {
        if (await profile.LadenAsync(id) is not { } s) return NotFound();
        var f = SuchprofilService.Form(s);
        f.ReturnUrl = returnUrl;
        return View("Formular", await profile.ListenAsync(f));
    }

    [HttpPost("{id:int}"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bearbeiten(int id, SuchprofilForm f)
    {
        f.Id = id;
        if (await profile.LadenAsync(id) is not { } s) return NotFound();
        await profile.PruefenAsync(f, ModelState);
        if (!ModelState.IsValid) return View("Formular", await profile.ListenAsync(f));
        SuchprofilService.Uebernehmen(f, s);
        await profile.ZuordnenAsync(f, s);
        await db.SaveChangesAsync();
        Hinweis("Suchprofil gespeichert.");
        return Zurueck(f.ReturnUrl, "/suchprofile");
    }

    [HttpPost("{id:int}/loeschen"), Authorize(Policy = CrmRollen.PolicyAdmin)]
    public async Task<IActionResult> Loeschen(int id, string? returnUrl)
    {
        if (await profile.LadenAsync(id) is not { } s) return NotFound();
        db.Suchprofile.Remove(s);
        await db.SaveChangesAsync();
        Hinweis("Suchprofil gelöscht.");
        return Zurueck(returnUrl, "/suchprofile");
    }

    /// <summary>Passende Objekte zum gerade ausgefüllten Formular. Speichert nichts.</summary>
    [HttpPost("vorschau"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Vorschau(SuchprofilForm f) => PartialView("_Treffer", await profile.VorschauAsync(f));

    [HttpGet("/suche/orte")]
    public async Task<IActionResult> Orte(string? q) =>
        Json((await orte.VorschlaegeAsync(q ?? "")).Select(v => new { name = v.Name, sub = v.Zusatz }));
}
