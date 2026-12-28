using Baudorf.Crm.Services.Protokollierung;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;
using Weiterleitung = Baudorf.Web.Models.Entities.Redirect;

namespace Baudorf.Crm.Controllers;

/// <summary>Weiterleitungen alter Adressen auf baudorf.de und die Liste der Adressen, die ins Leere führen.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/weiterleitungen")]
public class WeiterleitungenController(ApplicationDbContext db, WebStatus web, ILogger<WeiterleitungenController> logger) : CrmController
{
    private const int ProSeite = 50;

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(new WeiterleitungenVm(
        await db.Redirects.AsNoTracking().OrderByDescending(r => r.Treffer).ThenBy(r => r.VonPfad).ToListAsync(),
        await Seiten(db.NotFoundHits.Where(n => !n.Erledigt)).CountAsync()));

    /// <summary>Automatische Programme suchen ständig nach Dateien wie /.env oder /wp-login.php. Übrig bleiben Adressen, die wie Seiten aussehen.</summary>
    private static IQueryable<NotFoundHit> Seiten(IQueryable<NotFoundHit> q) => q.Where(n =>
        !n.Pfad.Contains(".") && !n.Pfad.Contains("wp-") && !n.Pfad.Contains("/_") && !n.Pfad.Contains("@") && !n.Pfad.Contains("phpinfo")
        && !n.Pfad.StartsWith("/actuator") && !n.Pfad.StartsWith("/env") && !n.Pfad.StartsWith("/api") && !n.Pfad.StartsWith("/server-"));

    [HttpGet("fehlend")]
    public async Task<IActionResult> Fehlend(string filter = "seiten", int seite = 1)
    {
        if (filter is not ("alle" or "erledigt")) filter = "seiten";
        var offen = db.NotFoundHits.AsNoTracking().Where(n => !n.Erledigt);
        var fertig = db.NotFoundHits.AsNoTracking().Where(n => n.Erledigt);
        int nSeiten = await Seiten(offen).CountAsync(), nAlle = await offen.CountAsync(), nErledigt = await fertig.CountAsync();
        var (q, gesamt) = filter switch { "alle" => (offen, nAlle), "erledigt" => (fertig, nErledigt), _ => (Seiten(offen), nSeiten) };
        var seiten = Math.Max(1, (int)Math.Ceiling(gesamt / (double)ProSeite));
        seite = Math.Clamp(seite, 1, seiten);
        return View(new FehlendVm(await q.OrderByDescending(n => n.Anzahl).ThenByDescending(n => n.Zuletzt).ThenBy(n => n.Id).Skip((seite - 1) * ProSeite).Take(ProSeite).ToListAsync(),
            filter, seite, seiten, nSeiten, nAlle, nErledigt));
    }

    [HttpPost("fehlend/{id:int}/erledigt")]
    public async Task<IActionResult> Erledigt(int id, bool erledigt, string? returnUrl)
    {
        await db.NotFoundHits.Where(n => n.Id == id).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s.SetProperty(n => n.Erledigt, erledigt)));
        return Zurueck(returnUrl, "/web/weiterleitungen/fehlend");
    }

    [HttpGet("neu")]
    public IActionResult Neu(string? von) => View("Formular", new WeiterleitungForm { Von = von });

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var r = await db.Redirects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return r is null ? NotFound() : View("Formular", new WeiterleitungForm
        {
            Id = id, Stand = Stand(r), Von = r.VonPfad, Nach = r.NachPfad, Voruebergehend = r.Code == 302, IstAktiv = r.IstAktiv, Notiz = r.Notiz, Treffer = r.Treffer, LetzterTreffer = r.LetzterTreffer,
        });
    }

    [HttpPost("neu"), HttpPost("{id:int}")]
    public async Task<IActionResult> Speichern(int id, WeiterleitungForm f)
    {
        f.Id = id;
        var r = id == 0 ? new Weiterleitung() : await db.Redirects.FirstOrDefaultAsync(x => x.Id == id);
        if (r is null) return NotFound();
        (f.Treffer, f.LetzterTreffer) = (r.Treffer, r.LetzterTreffer);

        var von = WebWeiterleitung.Von(f.Von, web.BaseUrl);
        var nach = f.Nach?.Trim() == r.NachPfad && id != 0 ? r.NachPfad : WebWeiterleitung.Ziel(f.Nach, web.BaseUrl);
        if (Leer(f.Von) is not null)
        {
            if (von is null || von.Length > 400) ModelState.AddModelError(nameof(f.Von), T("Bitte eine Adresse von baudorf.de eingeben, zum Beispiel /alte-seite."));
            else if (von != r.VonPfad)
            {
                if (WebWeiterleitung.OhneWirkung(von)) ModelState.AddModelError(nameof(f.Von), T("Unter dieser Adresse liegen Dateien oder Bereiche der Website. Eine Weiterleitung hätte hier keine Wirkung."));
                else if (await db.GibtEsAsync(von)) ModelState.AddModelError(nameof(f.Von), T("Unter dieser Adresse gibt es eine Seite. Eine Weiterleitung würde sie unerreichbar machen."));
                else if (await db.Redirects.AnyAsync(x => x.VonPfad == von && x.Id != id)) ModelState.AddModelError(nameof(f.Von), T("Für diese Adresse gibt es schon eine Weiterleitung."));
            }
        }
        if (Leer(f.Nach) is not null)
        {
            if (nach is null || nach.Length > 600) ModelState.AddModelError(nameof(f.Nach), T("Bitte eine Adresse eingeben, die mit / oder https:// beginnt."));
            else if (von is not null && f.IstAktiv)
            {
                var andere = await db.Redirects.Where(x => x.IstAktiv && x.Id != id).ToDictionaryAsync(x => x.VonPfad, x => x.NachPfad);
                if (WebWeiterleitung.IstSchleife(von, nach, andere)) ModelState.AddModelError(nameof(f.Nach), T("Diese Adresse führt wieder zur alten Adresse zurück."));
            }
        }
        if (id != 0 && f.Stand != Stand(r))
            ModelState.AddModelError("", T("Diese Weiterleitung wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        if (!ModelState.IsValid) return View("Formular", f);

        (r.VonPfad, r.NachPfad, r.Code, r.IstAktiv, r.Notiz) = (von!, nach!, f.Voruebergehend ? 302 : 301, f.IstAktiv, Leer(f.Notiz));
        if (id == 0) db.Redirects.Add(r);
        await db.SaveChangesAsync();
        if (r.IstAktiv) await db.NotFoundHits.Where(n => n.Pfad == von).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s.SetProperty(n => n.Erledigt, true)));
        logger.LogInformation("Weiterleitung {Id} gespeichert von {Person}.", r.Id, Ich);
        Hinweis("Gespeichert. Die Weiterleitung gilt innerhalb einer Minute.");
        return LocalRedirect("/web/weiterleitungen");
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        if (await db.Redirects.Where(r => r.Id == id).ProtokolliertAsync(db, q => q.ExecuteDeleteAsync()) == 0) return NotFound();
        logger.LogInformation("Weiterleitung {Id} gelöscht von {Person}.", id, Ich);
        Hinweis("Gelöscht.");
        return LocalRedirect("/web/weiterleitungen");
    }

    /// <summary>Ohne Trefferzahl: die ändert die Website laufend.</summary>
    private static string Stand(Weiterleitung r) => WebStand.Von(r.VonPfad, r.NachPfad, r.Code, r.IstAktiv, r.Notiz);
}
