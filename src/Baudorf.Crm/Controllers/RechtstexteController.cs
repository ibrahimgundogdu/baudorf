using System.Net;
using System.Text.RegularExpressions;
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

/// <summary>
/// Impressum, Datenschutz und AGB von baudorf.de. Die drei Seiten sind fest verlinkt:
/// hier werden sie nur bearbeitet, nie angelegt oder gelöscht.
/// </summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/rechtstexte")]
public partial class RechtstexteController(ApplicationDbContext db, WebStatus web, ILogger<RechtstexteController> logger) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await db.LegalPages.AsNoTracking().OrderBy(l => l.Id).ToListAsync());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var l = await db.LegalPages.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return l is null ? NotFound() : View("Formular", Anzeige(new RechtstextForm { Stand = Stand(l), Titel = l.Titel, Overline = l.Overline, Text = FuerEditor(l) }, l));
    }

    [HttpPost("{id:int}"), RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Speichern(int id, RechtstextForm f)
    {
        var l = await db.LegalPages.FirstOrDefaultAsync(x => x.Id == id);
        if (l is null) return NotFound();

        // Unverändert abgeschickter Text bleibt Zeichen für Zeichen, wie er ist.
        var text = WebHtml.Gleich(f.Text, FuerEditor(l)) ? l.BodyHtml : WebHtml.Saeubern(f.Text);
        if (string.IsNullOrWhiteSpace(WebUtility.HtmlDecode(Tag().Replace(text ?? "", " "))))
            ModelState.AddModelError(nameof(f.Text), T("Der Text darf nicht leer sein. Die Website verlinkt diese Seite überall."));
        if (f.Stand != Stand(l))
            ModelState.AddModelError("", T("Dieser Rechtstext wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        if (!ModelState.IsValid) return View("Formular", Anzeige(f, l));

        l.Titel = f.Titel!.Trim();
        l.Overline = Leer(f.Overline);
        l.BodyHtml = text!;
        if (db.ChangeTracker.HasChanges())
        {
            l.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            logger.LogInformation("Rechtstext {Slug} gespeichert von {Person}.", l.Slug, Ich);
        }
        Hinweis("Gespeichert. Die Änderung ist auf der Website.");
        return LocalRedirect($"/web/rechtstexte/{id}");
    }

    private RechtstextForm Anzeige(RechtstextForm f, LegalPage l)
    {
        f.Id = l.Id; f.GeaendertAm = l.UpdatedAt; f.Seite = web.Seite(l);
        return f;
    }

    private static string Stand(LegalPage l) => WebStand.Von(l.Titel, l.Overline, l.BodyHtml);

    /// <summary>Leere Absätze sieht man auf der Website nicht, der Editor würde daraus sichtbare Leerzeilen machen.</summary>
    private static string FuerEditor(LegalPage l) => LeererAbsatz().Replace(l.BodyHtml, "");

    [GeneratedRegex(@"<p>\s*</p>")] private static partial Regex LeererAbsatz();
    [GeneratedRegex("<[^>]*>")] private static partial Regex Tag();
}
