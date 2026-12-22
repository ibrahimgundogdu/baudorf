using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

public class MatchingController(CrmDbContext db, MatchingService matching) : CrmController
{
    [HttpGet("/matching")]
    public async Task<IActionResult> Index(int? profil, string? q)
    {
        q = Leer(q);
        var alle = await matching.AlleAsync();
        var jeProfil = alle.GroupBy(m => m.Profil.Id)
            .Select(g => (Profil: g.First().Profil, Treffer: g.Select(m => m.Objekt.Id).Distinct().Count(), Bester: g.Max(m => m.Score)))
            .OrderByDescending(x => x.Bester).ThenByDescending(x => x.Treffer).ThenBy(x => x.Profil.Kontakt.Anzeigename)
            .ToList();
        if (q is not null)
            jeProfil = jeProfil.Where(x => (x.Profil.Kontakt.Anzeigename ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                                        || (x.Profil.Bezeichnung ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                                        || (x.Profil.Orte ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        Suchprofil? auswahl = null;
        var ergebnisse = new List<MatchErgebnis>();
        var id = profil ?? jeProfil.FirstOrDefault().Profil?.Id;
        if (id is not null)
        {
            auswahl = jeProfil.Select(x => x.Profil).FirstOrDefault(p => p.Id == id)
                      ?? await matching.AktiveProfile().FirstOrDefaultAsync(p => p.Id == id);
            if (auswahl is not null) ergebnisse = await matching.FuerProfilAsync(auswahl, 40);
        }

        return View(new MatchingVm
        {
            Q = q,
            Profile = jeProfil.Take(200).ToList(),
            ProfileGesamt = await db.Suchprofile.CountAsync(s => s.Aktiv),
            Auswahl = auswahl,
            Ergebnisse = ergebnisse
        });
    }
}
