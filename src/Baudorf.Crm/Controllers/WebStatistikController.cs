using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Was auf baudorf.de passiert: Aufrufe der Immobilien, WhatsApp-Klicks und Anmeldungen. Ohne IP-Adressen.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/statistik")]
public class WebStatistikController(ApplicationDbContext db) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int tage = 30)
    {
        if (tage is not (7 or 90)) tage = 30;
        var ab = DateTimeOffset.UtcNow.AddDays(-tage);
        var aufrufe = db.PropertyViews.Where(v => v.CreatedAt >= ab);
        // Klicks auf den Knopf kommen von einer Seite. Ohne Herkunft ruft meist ein Programm die Adresse direkt auf.
        var alleKlicks = db.WhatsAppClicks.Where(w => w.CreatedAt >= ab);
        var klicks = alleKlicks.Where(w => w.Quelle != null && w.Quelle != "" && !w.Quelle.Contains("/WhatsApp/Chat"));

        var jeObjekt = await aufrufe.GroupBy(v => v.PropertyId).Select(g => new { g.Key, N = g.Count(), A = g.Count(v => v.UserId != null) }).ToListAsync();
        var jeKlick = await klicks.Where(w => w.PropertyId != null).GroupBy(w => w.PropertyId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N);
        var titel = await db.Properties.Select(p => new { p.Id, p.Titel, p.IstVeroeffentlicht }).ToDictionaryAsync(p => p.Id);
        return View(new WebStatistikVm
        {
            Tage = tage,
            Online = titel.Values.Count(p => p.IstVeroeffentlicht), Immobilien = titel.Count,
            Aufrufe = jeObjekt.Sum(o => o.N), Angemeldet = jeObjekt.Sum(o => o.A),
            WhatsApp = await klicks.CountAsync(), WhatsAppGesamt = await alleKlicks.CountAsync(),
            Anmeldungen = await db.LoginEvents.CountAsync(l => l.CreatedAt >= ab), Kunden = await db.Kunden().CountAsync(), Wartend = await db.Kunden().Wartend().CountAsync(),
            Objekte = jeObjekt.Where(o => titel.ContainsKey(o.Key)).OrderByDescending(o => o.N).ThenBy(o => titel[o.Key].Titel)
                .Select(o => new ObjektZahl(o.Key, titel[o.Key].Titel, o.N, o.A, jeKlick.GetValueOrDefault(o.Key))).ToList(),
            LetzteAufrufe = await aufrufe.Where(v => v.UserId != null).OrderByDescending(v => v.CreatedAt).Take(20)
                .Select(v => new PersonEreignis(v.UserId, v.User!.AnzeigeName ?? v.User.Email, v.PropertyId, v.Property!.Titel, v.CreatedAt)).ToListAsync(),
            LetzteAnmeldungen = await db.LoginEvents.OrderByDescending(l => l.CreatedAt).Take(20)
                .Select(l => new PersonEreignis(l.UserId, l.User!.AnzeigeName ?? l.Email, null, null, l.CreatedAt)).ToListAsync(),
            Kundenkonten = (await db.Kunden().Select(u => u.Id).ToListAsync()).ToHashSet(),
        });
    }
}
