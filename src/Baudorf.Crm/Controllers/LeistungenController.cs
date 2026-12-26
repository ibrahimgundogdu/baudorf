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

/// <summary>Leistungen von baudorf.de: Karten auf der Startseite und unter /Leistungen, jede mit eigener Seite.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/leistungen")]
public class LeistungenController(ApplicationDbContext db, WebStatus web, ILogger<LeistungenController> logger) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await AlleAsync());

    private Task<List<Leistung>> AlleAsync() => db.Leistungen.OrderBy(l => l.Reihenfolge).ThenBy(l => l.Id).ToListAsync();

    [HttpGet("neu")]
    public IActionResult Neu() => View("Formular", new LeistungForm());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var l = await db.Leistungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return l is null ? NotFound() : View("Formular", new LeistungForm
        {
            Id = l.Id, Stand = Stand(l), Seite = Seite(l), Titel = l.Titel, Slug = l.Slug, Overline = l.Overline, Teaser = l.Teaser, Body = l.Body, CoverUrl = l.CoverUrl,
            MetaTitle = l.MetaTitle, MetaDescription = l.MetaDescription, IstVeroeffentlicht = l.IstVeroeffentlicht,
        });
    }

    [HttpPost("neu"), HttpPost("{id:int}"), RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Speichern(int id, LeistungForm f)
    {
        f.Id = id;
        var l = id == 0 ? new Leistung() : await db.Leistungen.FirstOrDefaultAsync(x => x.Id == id);
        if (l is null) return NotFound();

        // Nur Bilder der eigenen Mediathek; das bisherige Bild darf bleiben.
        var bild = Leer(f.CoverUrl);
        if (bild is not null && bild != l.CoverUrl && !await db.MediaAssets.AnyAsync(m => m.Url == bild))
            ModelState.AddModelError(nameof(f.CoverUrl), T("Bitte ein Bild aus der Mediathek wählen oder hochladen."));
        if (id != 0 && f.Stand != Stand(l))
            ModelState.AddModelError("", T("Diese Leistung wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        if (!ModelState.IsValid)
        {
            f.Seite = id == 0 ? null : Seite(l);
            return View("Formular", f);
        }

        l.Titel = f.Titel!.Trim();
        l.Slug = await WebListe.FreierSlugAsync(Leer(f.Slug) ?? l.Titel, "leistung", s => db.Leistungen.AnyAsync(x => x.Slug == s && x.Id != id));
        l.Overline = Leer(f.Overline); l.CoverUrl = bild;
        // Unverändert abgeschickter Text bleibt Zeichen für Zeichen, wie er ist.
        if (!WebHtml.Gleich(f.Teaser, l.Teaser)) l.Teaser = Leer(f.Teaser);
        if (!WebHtml.Gleich(f.Body, l.Body)) l.Body = WebHtml.Saeubern(f.Body);
        l.MetaTitle = Leer(f.MetaTitle); l.MetaDescription = Leer(f.MetaDescription);
        l.IstVeroeffentlicht = f.IstVeroeffentlicht;
        if (id == 0)
        {
            l.Reihenfolge = (await db.Leistungen.MaxAsync(x => (int?)x.Reihenfolge) ?? 0) + 1;
            db.Leistungen.Add(l);
        }
        await db.SaveChangesAsync();
        logger.LogInformation("Leistung {Id} gespeichert von {Person}.", l.Id, Ich);
        Hinweis(l.IstVeroeffentlicht ? "Gespeichert. Die Leistung ist auf der Website." : "Gespeichert. Die Leistung ist nicht auf der Website.");
        return LocalRedirect($"/web/leistungen/{l.Id}");
    }

    [HttpPost("{id:int}/verschieben")]
    public async Task<IActionResult> Verschieben(int id, bool hoch)
    {
        if (WebListe.Verschieben(await AlleAsync(), l => l.Id == id, hoch, (l, n) => l.Reihenfolge = n)) await db.SaveChangesAsync();
        return LocalRedirect("/web/leistungen");
    }

    /// <summary>Löscht die Leistung mit ihrer Seite. Das Titelbild bleibt in der Mediathek.</summary>
    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        var l = await db.Leistungen.FirstOrDefaultAsync(x => x.Id == id);
        if (l is null) return NotFound();
        db.Leistungen.Remove(l);
        await db.SaveChangesAsync();
        logger.LogInformation("Leistung {Id} gelöscht von {Person}.", id, Ich);
        Hinweis("Leistung gelöscht.");
        return LocalRedirect("/web/leistungen");
    }

    private string? Seite(Leistung l) => l.IstVeroeffentlicht ? web.Seite(l) : null;

    private static string Stand(Leistung l) => WebStand.Von(l.Titel, l.Slug, l.Overline, l.Teaser, l.Body, l.CoverUrl, l.MetaTitle, l.MetaDescription, l.IstVeroeffentlicht);
}
