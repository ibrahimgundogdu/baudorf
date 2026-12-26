using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Objektarten für die Immobilien von baudorf.de: Auswahl im Formular und Filter auf der Website.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/objektarten")]
public class ObjektartenController(ApplicationDbContext db, ILogger<ObjektartenController> logger) : CrmController
{
    private const string Kategorie = "objektart";

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var zahlen = await db.Properties.Where(p => p.ArtKey != null).GroupBy(p => p.ArtKey!).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N);
        return View(new ObjektartenVm(await AlleAsync(), zahlen));
    }

    private Task<List<LookupOption>> AlleAsync() =>
        db.LookupOptions.Where(l => l.Kategorie == Kategorie).OrderBy(l => l.Reihenfolge).ThenBy(l => l.Label).ToListAsync();

    private Task<LookupOption?> LadenAsync(int id) => db.LookupOptions.FirstOrDefaultAsync(l => l.Id == id && l.Kategorie == Kategorie);

    [HttpGet("neu")]
    public IActionResult Neu() => View("Formular", new ObjektartForm());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id) =>
        await LadenAsync(id) is { } o ? View("Formular", new ObjektartForm { Id = id, Label = o.Label, IstAktiv = o.IstAktiv, Benutzt = await BenutztAsync(o.Wert) }) : NotFound();

    [HttpPost("neu"), HttpPost("{id:int}")]
    public async Task<IActionResult> Speichern(int id, ObjektartForm f)
    {
        f.Id = id;
        var o = id == 0 ? new LookupOption { Kategorie = Kategorie } : await LadenAsync(id);
        if (o is null) return NotFound();
        f.Benutzt = id == 0 ? 0 : await BenutztAsync(o.Wert);
        if (Leer(f.Label) is { } label)
        {
            var klein = label.ToLower();
            if (await db.LookupOptions.AnyAsync(l => l.Kategorie == Kategorie && l.Id != id && l.Label.ToLower() == klein))
                ModelState.AddModelError(nameof(f.Label), T("Diese Objektart gibt es schon."));
        }
        if (!ModelState.IsValid) return View("Formular", f);

        (o.Label, o.IstAktiv) = (f.Label!.Trim(), f.IstAktiv);
        if (id == 0)
        {
            var name = o.Label.Length > 50 ? o.Label[..50] : o.Label;
            o.Wert = await WebListe.FreierSlugAsync(name, "option", s => db.LookupOptions.AnyAsync(l => l.Kategorie == Kategorie && l.Wert == s));
            o.Reihenfolge = (await db.LookupOptions.Where(l => l.Kategorie == Kategorie).MaxAsync(l => (int?)l.Reihenfolge) ?? 0) + 1;
            db.LookupOptions.Add(o);
        }
        await db.SaveChangesAsync();
        logger.LogInformation("Objektart {Id} gespeichert von {Person}.", o.Id, Ich);
        Hinweis("Gespeichert. Die Website zeigt die Änderung innerhalb einer Minute.");
        return LocalRedirect("/web/objektarten");
    }

    [HttpPost("{id:int}/verschieben")]
    public async Task<IActionResult> Verschieben(int id, bool hoch)
    {
        if (WebListe.Verschieben(await AlleAsync(), l => l.Id == id, hoch, (l, n) => l.Reihenfolge = n)) await db.SaveChangesAsync();
        return LocalRedirect("/web/objektarten");
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        if (await LadenAsync(id) is not { } o) return NotFound();
        if (await BenutztAsync(o.Wert) > 0)
        {
            Fehler("Diese Objektart wird noch verwendet. Sie können sie ausschalten, dann steht sie nicht mehr zur Auswahl.");
            return LocalRedirect($"/web/objektarten/{id}");
        }
        db.LookupOptions.Remove(o);
        await db.SaveChangesAsync();
        logger.LogInformation("Objektart {Id} gelöscht von {Person}.", id, Ich);
        Hinweis("Gelöscht.");
        return LocalRedirect("/web/objektarten");
    }

    /// <summary>Auch Immobilien im Papierkorb zählen, sie lassen sich wiederherstellen.</summary>
    private Task<int> BenutztAsync(string wert) => db.Properties.IgnoreQueryFilters().CountAsync(p => p.ArtKey == wert);
}
