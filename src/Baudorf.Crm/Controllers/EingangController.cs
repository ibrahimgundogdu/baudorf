using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Web;
using Baudorf.Shared.Eingang;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Eingang der Formulare. /eingang zeigt beide Websites, /web/eingang und /care/eingang nur die des Arbeitsbereichs.</summary>
[Route("eingang")]
[Route("{bereich:regex(^(web|care)$)}/eingang")]
public class EingangController(CrmDbContext db, EingangService eingang, CareStatus care, WebStatus web, WiderrufBestaetigung bestaetigung) : CrmController
{
    private const int ProSeite = 50;

    private string? Bereich => RouteData.Values["bereich"] as string;
    private string Basis => Bereich is { } b ? $"/{b.ToLowerInvariant()}/eingang" : "/eingang";

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (Bereich is { } b)
        {
            var istCare = b.Equals("care", StringComparison.OrdinalIgnoreCase);
            if (!(istCare ? care.Aktiv : web.Aktiv)) context.Result = NotFound();
            else if (!(istCare ? User.DarfCare() : User.DarfWeb())) context.Result = Forbid();
        }
        ViewData["Basis"] = Basis;
        base.OnActionExecuting(context);
    }

    /// <summary>Was die Person sehen darf, im Arbeitsbereich nur dessen Website.</summary>
    private IQueryable<Eingang> Sichtbar() => Basis switch
    {
        "/web/eingang" => eingang.Sichtbar(User).Where(e => e.Quelle == EingangQuellen.Web),
        "/care/eingang" => eingang.Sichtbar(User).Where(e => e.Quelle == EingangQuellen.Care),
        _ => eingang.Sichtbar(User),
    };

    [HttpGet("")]
    public async Task<IActionResult> Index(string filter = "offen", string? quelle = null, int seite = 1)
    {
        var darfCare = User.DarfCare();
        if (Bereich is not null || quelle is not ("web" or "care") || (quelle == "care" && !darfCare)) quelle = null;
        if (filter is not ("neu" or "erledigt" or "widerruf")) filter = "offen";

        var basis = Sichtbar().AsNoTracking();
        if (quelle is not null)
        {
            var name = quelle == "care" ? EingangQuellen.Care : EingangQuellen.Web;
            basis = basis.Where(e => e.Quelle == name);
        }
        var q = filter switch
        {
            "neu" => basis.Where(e => e.Status == EingangStatus.Neu),
            // Alle Widerrufe, auch erledigte: sie müssen auffindbar bleiben.
            "widerruf" => basis.Where(e => e.Art == EingangArten.Widerruf),
            "erledigt" => basis.Where(e => e.Status == EingangStatus.Erledigt),
            _ => basis.Where(e => e.Status != EingangStatus.Erledigt),
        };
        var gesamt = await q.CountAsync();
        seite = Math.Clamp(seite, 1, Math.Max(1, (int)Math.Ceiling(gesamt / (double)ProSeite)));
        return View(new EingaengeVm
        {
            Filter = filter, Quelle = quelle, DarfCare = darfCare, Seite = seite, ProSeite = ProSeite, Gesamt = gesamt,
            Neu = await basis.CountAsync(e => e.Status == EingangStatus.Neu),
            Offen = await basis.CountAsync(e => e.Status != EingangStatus.Erledigt),
            Widerrufe = await basis.CountAsync(e => e.Art == EingangArten.Widerruf && e.Status != EingangStatus.Erledigt),
            Zeilen = await q.OrderByDescending(e => e.ErstelltAm).ThenByDescending(e => e.Id)
                .Skip((seite - 1) * ProSeite).Take(ProSeite).ToListAsync(),
        });
    }

    /// <summary>Link aus der E-Mail. Die Mail kann ein paar Sekunden vor dem Formular da sein.</summary>
    [HttpGet("{schluessel:guid}")]
    public async Task<IActionResult> AusMail(Guid schluessel)
    {
        var id = await Sichtbar().Where(e => e.Schluessel == schluessel).Select(e => (int?)e.Id).FirstOrDefaultAsync();
        return id is null ? View("NochNicht") : Redirect($"{Basis}/{id}");
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var e = await Sichtbar().AsNoTracking().Include(x => x.Kontakt).FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        var weitere = e.KontaktId is null ? [] : await Sichtbar().AsNoTracking()
            .Where(x => x.KontaktId == e.KontaktId && x.Id != id).OrderByDescending(x => x.ErstelltAm).Take(10).ToListAsync();
        return View(new EingangVm(e, weitere));
    }

    [HttpPost("{id:int}/status"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Status(int id, string status)
    {
        if (await LadenAsync(id) is not { } e) return NotFound();
        if (!EingangStatus.Alle.Contains(status)) return BadRequest();
        e.Status = status;
        var fertig = status == EingangStatus.Erledigt;
        e.ErledigtAm = fertig ? Zeit.Jetzt : null;
        e.ErledigtVon = fertig ? Ich : null;
        if (status != EingangStatus.Neu) e.Zustaendig ??= Ich;
        await db.SaveChangesAsync();
        Hinweis(fertig ? "Als erledigt markiert." : "Änderungen gespeichert.");
        return Redirect($"{Basis}/{id}");
    }

    /// <summary>Schickt der Person die Eingangsbestätigung zu ihrem Widerruf.</summary>
    [HttpPost("{id:int}/bestaetigen"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bestaetigen(int id)
    {
        if (await Sichtbar().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Art == EingangArten.Widerruf) is not { } e) return NotFound();
        switch (await bestaetigung.SendenAsync(e, Ich))
        {
            case WiderrufBestaetigung.Ergebnis.Gesendet: Hinweis("Die Eingangsbestätigung wurde gesendet."); break;
            case WiderrufBestaetigung.Ergebnis.SchonGesendet: Fehler("Die Eingangsbestätigung wurde schon gesendet."); break;
            default: Fehler("Die E-Mail konnte nicht gesendet werden. Bitte den Eingang selbst bestätigen, zum Beispiel über „Antworten“."); break;
        }
        return Redirect($"{Basis}/{id}");
    }

    [HttpPost("{id:int}/notiz"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Notiz(int id, string? notiz, string? zustaendig)
    {
        if (await LadenAsync(id) is not { } e) return NotFound();
        e.Notiz = Leer(notiz) is { } n ? n[..Math.Min(n.Length, 2000)] : null;
        e.Zustaendig = Leer(zustaendig) is { } z ? z[..Math.Min(z.Length, 100)] : null;
        await db.SaveChangesAsync();
        Hinweis("Änderungen gespeichert.");
        return Redirect($"{Basis}/{id}");
    }

    /// <summary>Automatische Zuordnung korrigieren. Der Feed-Eintrag wandert mit.</summary>
    [HttpPost("{id:int}/kontakt"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Kontakt(int id, int? kontaktId)
    {
        if (await LadenAsync(id) is not { } e) return NotFound();
        if (kontaktId is null || !await db.Kontakte.AnyAsync(k => k.Id == kontaktId && !k.Archiviert))
        {
            Fehler("Bitte einen Kontakt aus der Liste wählen.");
            return Redirect($"{Basis}/{id}");
        }
        if (e.KontaktId != kontaktId)
        {
            e.KontaktId = kontaktId;
            e.KontaktNeu = false;
            if (e.AktivitaetId is int a && await db.Aktivitaeten.FindAsync(a) is { } akt) akt.KontaktId = kontaktId;
            await db.SaveChangesAsync();
        }
        Hinweis("Kontakt zugeordnet.");
        return Redirect($"{Basis}/{id}");
    }

    [HttpPost("{id:int}/loeschen"), Authorize(Policy = CrmRollen.PolicyAdmin)]
    public async Task<IActionResult> Loeschen(int id)
    {
        if (await LadenAsync(id) is not { } e) return NotFound();
        Hinweis(await eingang.LoeschenAsync(e) ? "Eingang und neu angelegter Kontakt gelöscht." : "Eingang gelöscht.");
        return Redirect(Basis);
    }

    private Task<Eingang?> LadenAsync(int id) => Sichtbar().FirstOrDefaultAsync(e => e.Id == id);
}
