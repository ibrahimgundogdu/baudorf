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

/// <summary>Team auf der Startseite von baudorf.de ("Über uns"): die erste sichtbare Person groß, alle weiteren als Karte.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/team")]
public class TeamController(ApplicationDbContext db, ILogger<TeamController> logger) : CrmController
{
    private const string MindestensEine = "Mindestens eine Person muss auf der Website sichtbar bleiben.";

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await AlleAsync());

    private Task<List<TeamMember>> AlleAsync() => db.TeamMembers.OrderBy(t => t.Reihenfolge).ThenBy(t => t.Id).ToListAsync();

    [HttpGet("neu")]
    public IActionResult Neu() => View("Formular", new TeamForm());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var t = await db.TeamMembers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return t is null ? NotFound() : View("Formular", new TeamForm
        {
            Id = t.Id, Stand = Stand(t), Name = t.Name, Rolle = t.Rolle, Bio = WebHtml.AlsHtml(t.Bio), FotoUrl = t.FotoUrl, IstSichtbar = t.IstSichtbar,
        });
    }

    [HttpPost("neu"), HttpPost("{id:int}"), RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Speichern(int id, TeamForm f)
    {
        f.Id = id;
        var t = id == 0 ? new TeamMember() : await db.TeamMembers.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();

        // Nur Bilder der eigenen Mediathek; das bisherige Bild darf bleiben.
        var bild = Leer(f.FotoUrl);
        if (bild is not null && bild != t.FotoUrl && !await db.MediaAssets.AnyAsync(m => m.Url == bild))
            ModelState.AddModelError(nameof(f.FotoUrl), T("Bitte ein Bild aus der Mediathek wählen oder hochladen."));
        if (id != 0 && f.Stand != Stand(t))
            ModelState.AddModelError("", T("Diese Person wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        else if (id != 0 && !f.IstSichtbar && await LetzteSichtbareAsync(t))
            ModelState.AddModelError("", T(MindestensEine));
        if (!ModelState.IsValid) return View("Formular", f);

        t.Name = f.Name!.Trim();
        if (!WebHtml.Gleich(f.Rolle, t.Rolle)) t.Rolle = Leer(f.Rolle)?.Replace("\r\n", "\n");
        // Unverändert abgeschickter Text bleibt Zeichen für Zeichen, wie er ist.
        if (!WebHtml.Gleich(f.Bio, WebHtml.AlsHtml(t.Bio))) t.Bio = WebHtml.Saeubern(f.Bio);
        t.FotoUrl = bild;
        t.IstSichtbar = f.IstSichtbar;
        if (id == 0)
        {
            t.Reihenfolge = (await db.TeamMembers.MaxAsync(x => (int?)x.Reihenfolge) ?? 0) + 1;
            db.TeamMembers.Add(t);
        }
        await db.SaveChangesAsync();
        logger.LogInformation("Teammitglied {Id} gespeichert von {Person}.", t.Id, Ich);
        Hinweis(t.IstSichtbar ? "Gespeichert. Die Person ist auf der Website." : "Gespeichert. Die Person ist nicht auf der Website.");
        return LocalRedirect($"/web/team/{t.Id}");
    }

    [HttpPost("{id:int}/verschieben")]
    public async Task<IActionResult> Verschieben(int id, bool hoch)
    {
        var alle = await AlleAsync();
        var i = alle.FindIndex(t => t.Id == id);
        var j = hoch ? i - 1 : i + 1;
        if (i >= 0 && j >= 0 && j < alle.Count)
        {
            (alle[i], alle[j]) = (alle[j], alle[i]);
            for (var n = 0; n < alle.Count; n++) alle[n].Reihenfolge = n + 1;
            await db.SaveChangesAsync();
        }
        return LocalRedirect("/web/team");
    }

    /// <summary>Entfernt die Person. Das Foto bleibt in der Mediathek, es kann woanders verwendet sein.</summary>
    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        var t = await db.TeamMembers.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (await LetzteSichtbareAsync(t)) { Fehler(MindestensEine); return LocalRedirect($"/web/team/{id}"); }
        db.TeamMembers.Remove(t);
        await db.SaveChangesAsync();
        logger.LogInformation("Teammitglied {Id} gelöscht von {Person}.", id, Ich);
        Hinweis("Person gelöscht.");
        return LocalRedirect("/web/team");
    }

    /// <summary>Ohne sichtbare Person verschwindet der ganze Abschnitt "Über uns" von der Startseite.</summary>
    private async Task<bool> LetzteSichtbareAsync(TeamMember t) => t.IstSichtbar && !await db.TeamMembers.AnyAsync(x => x.IstSichtbar && x.Id != t.Id);

    private static string Stand(TeamMember t) => WebStand.Von(t.Name, t.Rolle, t.Bio, t.FotoUrl, t.IstSichtbar);
}
