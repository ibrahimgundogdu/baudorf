using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

public class HomeController(CrmDbContext db, MatchingService matching, FeedService feed, EingangService eingang) : CrmController
{
    [HttpGet("/")]
    public async Task<IActionResult> Index()
    {
        var heute = Zeit.Jetzt.Date;
        var ich = Ich;
        var offen = db.Aktivitaeten.Where(a => a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt);

        var phasen = await db.Dealphasen.AsNoTracking().Where(p => p.Aktiv).OrderBy(p => p.Sortierung).ToListAsync();
        var deals = await db.Deals.AsNoTracking().Include(d => d.Objekt)
            .Select(d => new { d.DealphaseId, Wert = d.Angebotspreis ?? (d.Objekt != null ? d.Objekt.Kaufpreis : null) ?? 0 })
            .ToListAsync();
        var pipeline = phasen.Where(p => !p.IstVerloren)
            .Select(p => new PhaseSumme(p, deals.Count(d => d.DealphaseId == p.Id), deals.Where(d => d.DealphaseId == p.Id).Sum(d => d.Wert)))
            .ToList();
        var offenePhasen = phasen.Where(p => !p.IstAbschluss && !p.IstVerloren).Select(p => p.Id).ToHashSet();

        var matches = await matching.AlleAsync();
        var besteJeObjekt = matches
            .GroupBy(m => (m.Objekt.Id, m.Profil.KontaktId)).Select(g => g.OrderByDescending(m => m.Score).First())
            .OrderByDescending(m => m.Score).ThenByDescending(m => m.Objekt.ErstelltAm)
            .ToList();

        var neueEingaenge = eingang.Sichtbar(User).AsNoTracking().Where(e => e.Status == EingangStatus.Neu);
        var vm = new UebersichtVm
        {
            NeueEingaenge = await neueEingaenge.OrderByDescending(e => e.ErstelltAm).ThenByDescending(e => e.Id).Take(4).ToListAsync(),
            EingaengeNeu = await neueEingaenge.CountAsync(),
            Vorname = User.Vorname(),
            Kontakte = await db.Kontakte.CountAsync(k => !k.Archiviert),
            KontakteNeu30 = await db.Kontakte.CountAsync(k => !k.Archiviert && k.ErstelltAm >= heute.AddDays(-30)),
            ObjekteAktiv = await db.Objekte.CountAsync(o => o.Objektstatus != null && o.Objektstatus.Name == "Aktiv"),
            ObjekteGesamt = await db.Objekte.CountAsync(),
            DealsOffen = deals.Count(d => offenePhasen.Contains(d.DealphaseId)),
            DealVolumen = deals.Where(d => offenePhasen.Contains(d.DealphaseId)).Sum(d => d.Wert),
            AufgabenOffen = await offen.CountAsync(a => a.Zustaendig == ich || a.Zustaendig == null),
            AufgabenUeberfaellig = await offen.CountAsync(a => (a.Zustaendig == ich || a.Zustaendig == null) && a.FaelligAm < heute),
            MeineAufgaben = await offen.AsNoTracking()
                .Where(a => a.Zustaendig == ich || a.Zustaendig == null)
                .Include(a => a.Kontakt).Include(a => a.Objekt).Include(a => a.Kategorie)
                .OrderBy(a => a.FaelligAm == null).ThenBy(a => a.FaelligAm).ThenByDescending(a => a.ErstelltAm)
                .Take(7).ToListAsync(),
            Pipeline = pipeline,
            Matches = besteJeObjekt.Take(5).ToList(),
            MatchesGesamt = besteJeObjekt.Count,
            Feed = await feed.LadenAsync(anzahl: 8)
        };
        return View(vm);
    }

    /// <summary>Mobile "Mehr"-Seite (Navigation, die in der Tab-Leiste keinen Platz hat).</summary>
    [HttpGet("/mehr")]
    public IActionResult Mehr() => View();
}
