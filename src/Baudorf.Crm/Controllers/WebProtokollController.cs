using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Einzelne Ereignisse auf baudorf.de, nur lesend: Anmeldungen, Aufrufe und WhatsApp-Klicks. Ohne IP-Adressen und Browser.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/protokoll")]
public class WebProtokollController(ApplicationDbContext db) : CrmController
{
    private const int JeSeite = 50;

    [HttpGet("")]
    public async Task<IActionResult> Index(string art = "anmeldungen", int seite = 1)
    {
        if (art is not ("aufrufe" or "whatsapp")) art = "anmeldungen";
        var zahlen = new Dictionary<string, int>
        {
            ["anmeldungen"] = await db.LoginEvents.CountAsync(),
            ["aufrufe"] = await db.PropertyViews.CountAsync(),
            ["whatsapp"] = await db.WhatsAppClicks.CountAsync(),
        };
        var seiten = Math.Max(1, (int)Math.Ceiling(zahlen[art] / (double)JeSeite));
        seite = Math.Clamp(seite, 1, seiten);
        var ab = (seite - 1) * JeSeite;

        var zeilen = art switch
        {
            "aufrufe" => await db.PropertyViews.OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id).Skip(ab).Take(JeSeite)
                .Select(v => new ProtokollZeile(v.UserId, v.User!.AnzeigeName ?? v.User.Email, v.PropertyId, v.Property!.Titel, null, v.CreatedAt)).ToListAsync(),
            "whatsapp" => await db.WhatsAppClicks.OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id).Skip(ab).Take(JeSeite)
                .Select(w => new ProtokollZeile(w.UserId, w.User!.AnzeigeName ?? w.User.Email, w.PropertyId, w.Property!.Titel, w.Quelle, w.CreatedAt)).ToListAsync(),
            _ => await db.LoginEvents.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id).Skip(ab).Take(JeSeite)
                .Select(l => new ProtokollZeile(l.UserId, l.User!.AnzeigeName ?? l.Email, null, null, null, l.CreatedAt)).ToListAsync(),
        };
        return View(new ProtokollVm(art, seite, seiten, zahlen, zeilen, (await db.Kunden().Select(u => u.Id).ToListAsync()).ToHashSet()));
    }
}
