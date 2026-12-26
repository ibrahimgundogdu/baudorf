using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Eingang: alle Formulare von baudorf.de und baudorf-propertycare.de.</summary>
[Route("eingang")]
public class EingangController(CrmDbContext db, EingangService eingang) : CrmController
{
    private const int ProSeite = 50;

    [HttpGet("")]
    public async Task<IActionResult> Index(string filter = "offen", string? quelle = null, int seite = 1)
    {
        var darfCare = User.DarfCare();
        if (quelle is not ("web" or "care") || (quelle == "care" && !darfCare)) quelle = null;
        if (filter is not ("neu" or "erledigt")) filter = "offen";

        var basis = eingang.Sichtbar(User).AsNoTracking();
        if (quelle is not null)
        {
            var name = quelle == "care" ? EingangQuellen.Care : EingangQuellen.Web;
            basis = basis.Where(e => e.Quelle == name);
        }
        var q = filter switch
        {
            "neu" => basis.Where(e => e.Status == EingangStatus.Neu),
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
            Zeilen = await q.OrderByDescending(e => e.ErstelltAm).ThenByDescending(e => e.Id)
                .Skip((seite - 1) * ProSeite).Take(ProSeite).ToListAsync(),
        });
    }

    /// <summary>Link aus der E-Mail. Die Mail kann ein paar Sekunden vor dem Formular da sein.</summary>
    [HttpGet("{schluessel:guid}")]
    public async Task<IActionResult> AusMail(Guid schluessel)
    {
        var id = await eingang.Sichtbar(User).Where(e => e.Schluessel == schluessel).Select(e => (int?)e.Id).FirstOrDefaultAsync();
        return id is null ? View("NochNicht") : Redirect($"/eingang/{id}");
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var e = await eingang.Sichtbar(User).AsNoTracking().Include(x => x.Kontakt).FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        var weitere = e.KontaktId is null ? [] : await eingang.Sichtbar(User).AsNoTracking()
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
        return Redirect($"/eingang/{id}");
    }

    [HttpPost("{id:int}/notiz"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Notiz(int id, string? notiz, string? zustaendig)
    {
        if (await LadenAsync(id) is not { } e) return NotFound();
        e.Notiz = Leer(notiz) is { } n ? n[..Math.Min(n.Length, 2000)] : null;
        e.Zustaendig = Leer(zustaendig) is { } z ? z[..Math.Min(z.Length, 100)] : null;
        await db.SaveChangesAsync();
        Hinweis("Änderungen gespeichert.");
        return Redirect($"/eingang/{id}");
    }

    /// <summary>Automatische Zuordnung korrigieren. Der Feed-Eintrag wandert mit.</summary>
    [HttpPost("{id:int}/kontakt"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Kontakt(int id, int? kontaktId)
    {
        if (await LadenAsync(id) is not { } e) return NotFound();
        if (kontaktId is null || !await db.Kontakte.AnyAsync(k => k.Id == kontaktId && !k.Archiviert))
        {
            Fehler("Bitte einen Kontakt aus der Liste wählen.");
            return Redirect($"/eingang/{id}");
        }
        if (e.KontaktId != kontaktId)
        {
            e.KontaktId = kontaktId;
            e.KontaktNeu = false;
            if (e.AktivitaetId is int a && await db.Aktivitaeten.FindAsync(a) is { } akt) akt.KontaktId = kontaktId;
            await db.SaveChangesAsync();
        }
        Hinweis("Kontakt zugeordnet.");
        return Redirect($"/eingang/{id}");
    }

    [HttpPost("{id:int}/loeschen"), Authorize(Policy = CrmRollen.PolicyAdmin)]
    public async Task<IActionResult> Loeschen(int id)
    {
        if (await LadenAsync(id) is not { } e) return NotFound();
        Hinweis(await eingang.LoeschenAsync(e) ? "Eingang und neu angelegter Kontakt gelöscht." : "Eingang gelöscht.");
        return Redirect("/eingang");
    }

    private Task<Eingang?> LadenAsync(int id) => eingang.Sichtbar(User).FirstOrDefaultAsync(e => e.Id == id);
}
