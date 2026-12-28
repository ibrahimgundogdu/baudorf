using Baudorf.Crm.Services.Protokollierung;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

[Route("deals")]
public class DealsController(CrmDbContext db, VerlaufService verlauf) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var phasen = await db.Dealphasen.AsNoTracking().Where(p => p.Aktiv).OrderBy(p => p.Sortierung).ToListAsync();
        var deals = await db.Deals.AsNoTracking().Include(d => d.Kontakt).Include(d => d.Objekt).Include(d => d.Phase)
            .OrderByDescending(d => d.GeaendertAm ?? d.ErstelltAm).ToListAsync();
        // Abgeschlossene nur der letzten 90 Tage auf dem Board
        var grenze = Zeit.Heute.AddDays(-90);
        var spalten = phasen.Where(p => !p.IstVerloren).Select(p => new DealSpalte
        {
            Phase = p,
            Deals = deals.Where(d => d.DealphaseId == p.Id && (!p.IstAbschluss || d.AbgeschlossenAm is null || d.AbgeschlossenAm >= grenze)).ToList()
        }).ToList();
        decimal wert(Deal d) => d.Angebotspreis ?? d.Objekt?.Kaufpreis ?? 0;
        return View(new DealsVm
        {
            Spalten = spalten,
            Verloren = deals.Count(d => d.Phase.IstVerloren),
            Offen = deals.Count(d => !d.Phase.IstAbschluss && !d.Phase.IstVerloren),
            Pipeline = deals.Where(d => !d.Phase.IstAbschluss && !d.Phase.IstVerloren).Sum(wert),
            Gewonnen = deals.Where(d => d.Phase.IstAbschluss && d.AbgeschlossenAm?.Year == Zeit.Heute.Year).Sum(wert)
        });
    }

    [HttpGet("neu"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Neu(int? kontaktId, int? objektId, string? returnUrl)
    {
        var f = new DealForm { KontaktId = kontaktId, ObjektId = objektId, Zustaendig = Ich, ReturnUrl = returnUrl };
        if (kontaktId is not null) f.KontaktName = await db.Kontakte.Where(k => k.Id == kontaktId).Select(k => k.Anzeigename).FirstOrDefaultAsync();
        if (objektId is not null)
            f.Angebotspreis = await db.Objekte.Where(o => o.Id == objektId).Select(o => o.Kaufpreis).FirstOrDefaultAsync();
        await ListenAsync(f);
        f.DealphaseId = f.Phasen.First().Id;
        return View("Formular", f);
    }

    [HttpPost("neu"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Neu(DealForm f)
    {
        if (f.KontaktId is not null && !await db.Kontakte.AnyAsync(k => k.Id == f.KontaktId))
            ModelState.AddModelError(nameof(f.KontaktId), T("Kontakt nicht gefunden."));
        if (!ModelState.IsValid) return View("Formular", await ListenAsync(f));
        var phase = await db.Dealphasen.FindAsync(f.DealphaseId);
        if (phase is null) return BadRequest();
        var d = new Deal
        {
            KontaktId = f.KontaktId!.Value, ObjektId = f.ObjektId, DealphaseId = phase.Id, Angebotspreis = f.Angebotspreis,
            AbsagegrundId = phase.IstVerloren ? f.AbsagegrundId : null,
            Zustaendig = Leer(f.Zustaendig) ?? Ich, Notiz = Leer(f.Notiz),
            AbgeschlossenAm = phase.IstAbschluss || phase.IstVerloren ? Zeit.Heute : null,
            ErstelltAm = Zeit.Jetzt
        };
        db.Deals.Add(d);
        await db.SaveChangesAsync();
        var objekt = f.ObjektId is null ? null : await db.Objekte.FindAsync(f.ObjektId);
        verlauf.Protokoll("Kontakt", d.KontaktId, "Deal angelegt",
            VerlaufService.Diff([("Deal", null, objekt?.Anzeigename ?? $"Deal #{d.Id}"), ("Phase", null, phase.Name)]));
        if (objekt is not null)
            verlauf.Protokoll("Objekt", objekt.Id, "Deal angelegt", VerlaufService.Diff([("Phase", null, phase.Name)]));
        await db.SaveChangesAsync();
        Hinweis("Deal angelegt.");
        return Zurueck(f.ReturnUrl, "/deals");
    }

    [HttpGet("{id:int}"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bearbeiten(int id, string? returnUrl)
    {
        var d = await db.Deals.AsNoTracking().Include(x => x.Kontakt).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        var f = new DealForm
        {
            Id = d.Id, KontaktId = d.KontaktId, KontaktName = d.Kontakt.Anzeigename, ObjektId = d.ObjektId, DealphaseId = d.DealphaseId,
            Angebotspreis = d.Angebotspreis, AbsagegrundId = d.AbsagegrundId, Zustaendig = d.Zustaendig, Notiz = d.Notiz, ReturnUrl = returnUrl
        };
        return View("Formular", await ListenAsync(f));
    }

    [HttpPost("{id:int}"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bearbeiten(int id, DealForm f)
    {
        f.Id = id;
        var d = await db.Deals.Include(x => x.Phase).Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        if (!ModelState.IsValid) return View("Formular", await ListenAsync(f));
        var phase = await db.Dealphasen.FindAsync(f.DealphaseId);
        if (phase is null) return BadRequest();
        var diff = VerlaufService.Diff([("Phase", d.Phase.Name, phase.Name), ("Angebotspreis", d.Angebotspreis, f.Angebotspreis), ("Zuständig", d.Zustaendig, Leer(f.Zustaendig))]);
        PhaseSetzen(d, phase);
        d.KontaktId = f.KontaktId!.Value;
        d.ObjektId = f.ObjektId;
        d.Angebotspreis = f.Angebotspreis;
        d.AbsagegrundId = phase.IstVerloren ? f.AbsagegrundId : null;
        d.Zustaendig = Leer(f.Zustaendig);
        d.Notiz = Leer(f.Notiz);
        if (diff is not null) verlauf.Protokoll("Kontakt", d.KontaktId, $"Deal bearbeitet · {d.Objekt?.Anzeigename ?? "#" + d.Id}", diff);
        await db.SaveChangesAsync();
        Hinweis("Deal gespeichert.");
        return Zurueck(f.ReturnUrl, "/deals");
    }

    /// <summary>Phase per Drag & Drop (fetch, JSON) oder Formular ändern.</summary>
    [HttpPost("{id:int}/phase"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Phase(int id, int phaseId)
    {
        var d = await db.Deals.Include(x => x.Phase).Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        var phase = await db.Dealphasen.FindAsync(phaseId);
        if (d is null || phase is null) return NotFound();
        if (d.DealphaseId != phase.Id)
        {
            var bezeichnung = d.Objekt?.Anzeigename ?? $"Deal #{d.Id}";
            verlauf.Protokoll("Kontakt", d.KontaktId, $"Deal-Phase geändert · {bezeichnung}", VerlaufService.Diff([("Phase", d.Phase.Name, phase.Name)]));
            if (d.ObjektId is not null)
                verlauf.Protokoll("Objekt", d.ObjektId.Value, "Deal-Phase geändert", VerlaufService.Diff([("Phase", d.Phase.Name, phase.Name)]));
            PhaseSetzen(d, phase);
            await db.SaveChangesAsync();
        }
        if (Request.Headers.Accept.ToString().Contains("application/json")) return Json(new { ok = true });
        return Redirect("/deals");
    }

    [HttpPost("{id:int}/loeschen"), Authorize(Policy = CrmRollen.PolicyAdmin)]
    public async Task<IActionResult> Loeschen(int id)
    {
        var d = await db.Deals.Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        // Aktivitäten behalten, nur die Verknüpfung lösen
        await db.Aktivitaeten.Where(a => a.DealId == id).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s.SetProperty(a => a.DealId, (int?)null)));
        db.Deals.Remove(d);
        verlauf.Protokoll("Kontakt", d.KontaktId, "Deal gelöscht", VerlaufService.Diff([("Deal", d.Objekt?.Anzeigename ?? $"#{d.Id}", null)]));
        await db.SaveChangesAsync();
        Hinweis("Deal gelöscht.");
        return Redirect("/deals");
    }

    private void PhaseSetzen(Deal d, Dealphase phase)
    {
        d.DealphaseId = phase.Id;
        d.Phase = phase;
        d.AbgeschlossenAm = phase.IstAbschluss || phase.IstVerloren ? d.AbgeschlossenAm ?? Zeit.Heute : null;
        d.GeaendertAm = Zeit.Jetzt;
    }

    private async Task<DealForm> ListenAsync(DealForm f)
    {
        f.Phasen = await db.Dealphasen.AsNoTracking().Where(p => p.Aktiv).OrderBy(p => p.Sortierung).ToListAsync();
        f.Absagegruende = await db.Absagegruende.AsNoTracking().Where(a => a.Aktiv).OrderBy(a => a.Sortierung).ToListAsync();
        f.Objekte = (await db.Objekte.AsNoTracking().Include(o => o.Objektstatus)
                .Where(o => o.Id == f.ObjektId || o.Objektstatus == null || (o.Objektstatus.Name != "Verkauft" && o.Objektstatus.Name != "Inaktiv"))
                .ToListAsync())
            .OrderBy(o => o.Anzeigename).Select(o => (o.Id, o.Anzeigename + (o.Ort is null ? "" : " · " + o.Ort))).ToList();
        if (f.KontaktId is not null && f.KontaktName is null)
            f.KontaktName = await db.Kontakte.Where(k => k.Id == f.KontaktId).Select(k => k.Anzeigename).FirstOrDefaultAsync();
        return f;
    }
}
