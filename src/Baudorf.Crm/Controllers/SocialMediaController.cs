using Baudorf.Crm.Services.Protokollierung;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Data;
using Baudorf.Web.Models;
using Baudorf.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Social-Media-Profile im Fuß jeder Seite von baudorf.de.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/social")]
public class SocialMediaController(ApplicationDbContext db, ILogger<SocialMediaController> logger) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await AlleAsync());

    private Task<List<SocialLink>> AlleAsync() => db.SocialLinks.OrderBy(s => s.Reihenfolge).ThenBy(s => s.Id).ToListAsync();

    [HttpGet("neu")]
    public IActionResult Neu() => View("Formular", new SocialForm());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var s = await db.SocialLinks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return s is null ? NotFound() : View("Formular", new SocialForm { Id = s.Id, Stand = Stand(s), Plattform = s.Plattform, Url = s.Url, Bezeichnung = s.Bezeichnung, IstAktiv = s.IstAktiv });
    }

    [HttpPost("neu"), HttpPost("{id:int}")]
    public async Task<IActionResult> Speichern(int id, SocialForm f)
    {
        f.Id = id;
        var s = id == 0 ? new SocialLink() : await db.SocialLinks.FirstOrDefaultAsync(x => x.Id == id);
        if (s is null) return NotFound();
        var url = SocialPlatforms.NormalizeUrl(f.Url);
        if (Leer(f.Url) is not null && (url is null || url.Length > 500 || !new Uri(url).Host.Contains('.')))
            ModelState.AddModelError(nameof(f.Url), T("Bitte die vollständige Adresse des Profils eingeben, zum Beispiel https://www.instagram.com/name."));
        if (id != 0 && f.Stand != Stand(s))
            ModelState.AddModelError("", T("Dieses Profil wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        if (!ModelState.IsValid) return View("Formular", f);

        (s.Plattform, s.Url, s.Bezeichnung, s.IstAktiv) = (SocialPlatforms.Get(f.Plattform).Key, url!, Leer(f.Bezeichnung), f.IstAktiv);
        if (id == 0)
        {
            s.Reihenfolge = (await db.SocialLinks.MaxAsync(x => (int?)x.Reihenfolge) ?? 0) + 1;
            db.SocialLinks.Add(s);
        }
        await db.SaveChangesAsync();
        logger.LogInformation("Social-Media-Profil {Id} gespeichert von {Person}.", s.Id, Ich);
        Hinweis("Gespeichert. Die Website zeigt die Änderung innerhalb einer Minute.");
        return LocalRedirect("/web/social");
    }

    [HttpPost("{id:int}/verschieben")]
    public async Task<IActionResult> Verschieben(int id, bool hoch)
    {
        if (WebListe.Verschieben(await AlleAsync(), s => s.Id == id, hoch, (s, n) => s.Reihenfolge = n)) await db.SaveChangesAsync();
        return LocalRedirect("/web/social");
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        if (await db.SocialLinks.Where(s => s.Id == id).ProtokolliertAsync(db, q => q.ExecuteDeleteAsync()) == 0) return NotFound();
        logger.LogInformation("Social-Media-Profil {Id} gelöscht von {Person}.", id, Ich);
        Hinweis("Gelöscht.");
        return LocalRedirect("/web/social");
    }

    private static string Stand(SocialLink s) => WebStand.Von(s.Plattform, s.Url, s.Bezeichnung, s.IstAktiv);
}
