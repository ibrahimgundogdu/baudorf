using System.ComponentModel.DataAnnotations;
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

/// <summary>Angaben, die auf jeder Seite von baudorf.de stehen: Kontakt, Texte im Fuß, WhatsApp, Cookie-Hinweis. Dazu das Protokoll der Einwilligungen.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web")]
public class WebEinstellungenController(ApplicationDbContext db, ILogger<WebEinstellungenController> logger) : CrmController
{
    [HttpGet("einstellungen")]
    public async Task<IActionResult> Index()
    {
        var w = await WerteAsync();
        string? V(string k) => w.GetValueOrDefault(k);
        return View(new WebAngabenForm
        {
            Stand = Stand(w),
            Firma = V(WebAngaben.Firma), Strasse = V(WebAngaben.Strasse), Ort = V(WebAngaben.Ort), OrtKurz = V(WebAngaben.OrtKurz),
            Telefon = V(WebAngaben.Telefon), Email = V(WebAngaben.Email), Zeiten = V(WebAngaben.Zeiten),
            Slogan = V(WebAngaben.Slogan), Footer = V(WebAngaben.Footer),
            CookieTitel = V(WebAngaben.CookieTitel), CookieText = V(WebAngaben.CookieText),
            WhatsAppAn = string.Equals(V(WebAngaben.WhatsAppAn), "true", StringComparison.OrdinalIgnoreCase),
            WhatsAppNummer = V(WebAngaben.WhatsAppNummer), WhatsAppText = V(WebAngaben.WhatsAppText),
        });
    }

    [HttpPost("einstellungen")]
    public async Task<IActionResult> Speichern(WebAngabenForm f)
    {
        var alt = await WerteAsync();
        var whatsapp = WebAngaben.WhatsApp(f.WhatsAppNummer);
        if (f.WhatsAppAn && whatsapp == "" || Leer(f.WhatsAppNummer) is not null && whatsapp == "")
            ModelState.AddModelError(nameof(f.WhatsAppNummer), T("Bitte eine gültige Handynummer eingeben, zum Beispiel 0177 1234567."));
        if (Leer(f.Telefon) is { } tel && tel.Count(char.IsAsciiDigit) < 6)
            ModelState.AddModelError(nameof(f.Telefon), T("Bitte eine gültige Telefonnummer eingeben."));
        if (f.Stand != Stand(alt))
            ModelState.AddModelError("", T("Die Einstellungen wurden inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        if (!ModelState.IsValid) return View("Index", f);

        var neu = new Dictionary<string, string?>
        {
            [WebAngaben.Firma] = f.Firma, [WebAngaben.Strasse] = f.Strasse, [WebAngaben.Ort] = f.Ort, [WebAngaben.OrtKurz] = f.OrtKurz,
            [WebAngaben.Telefon] = f.Telefon, [WebAngaben.Email] = f.Email, [WebAngaben.Zeiten] = f.Zeiten,
            [WebAngaben.Slogan] = f.Slogan, [WebAngaben.Footer] = f.Footer,
            [WebAngaben.CookieTitel] = f.CookieTitel, [WebAngaben.CookieText] = f.CookieText,
            [WebAngaben.WhatsAppAn] = f.WhatsAppAn ? "true" : "false", [WebAngaben.WhatsAppNummer] = whatsapp, [WebAngaben.WhatsAppText] = f.WhatsAppText,
        };
        // Neue Version des Hinweises: die Website fragt alle Besucher noch einmal.
        if (f.CookieNeuFragen) neu[WebAngaben.CookieVersion] = DateTime.UtcNow.ToString("yyyy-MM-dd-HHmm");

        var zeilen = await db.SiteSettings.Where(s => neu.Keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key);
        var geaendert = new List<string>();
        foreach (var (key, wert) in neu)
        {
            if (WebHtml.Gleich(wert, zeilen.GetValueOrDefault(key)?.Value)) continue;
            var text = (wert ?? "").Replace("\r\n", "\n").Trim();
            if (zeilen.TryGetValue(key, out var z)) z.Value = text; else db.SiteSettings.Add(new SiteSetting { Key = key, Value = text });
            geaendert.Add(key);
        }
        await db.SaveChangesAsync();
        if (geaendert.Count > 0) logger.LogInformation("Einstellungen {Schluessel} geändert von {Person}.", string.Join(", ", geaendert), Ich);
        Hinweis("Gespeichert. Die Änderungen sind sofort auf der Website.");
        return LocalRedirect("/web/einstellungen");
    }

    private Task<Dictionary<string, string?>> WerteAsync() =>
        db.SiteSettings.AsNoTracking().Where(s => WebAngaben.Alle.Contains(s.Key)).ToDictionaryAsync(s => s.Key, s => s.Value);

    private static string Stand(Dictionary<string, string?> w) => WebStand.Von(WebAngaben.Alle.Select(k => (object?)w.GetValueOrDefault(k)).ToArray());

    /// <summary>Nachweis der Cookie-Entscheidungen, nur lesend. Ohne IP-Adresse und Browser.</summary>
    [HttpGet("einwilligungen")]
    public async Task<IActionResult> Einwilligungen(string filter = "alle", int seite = 1)
    {
        if (filter is not ("accept" or "reject" or "custom")) filter = "alle";
        var zahlen = await db.ConsentLogs.GroupBy(c => c.Aktion).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N);
        var gesamt = filter == "alle" ? zahlen.Values.Sum() : zahlen.GetValueOrDefault(filter);
        var seiten = Math.Max(1, (int)Math.Ceiling(gesamt / 50.0));
        seite = Math.Clamp(seite, 1, seiten);
        var zeilen = await db.ConsentLogs.Where(c => filter == "alle" || c.Aktion == filter)
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).Skip((seite - 1) * 50).Take(50)
            .Select(c => new Einwilligung(c.Referenz, c.Aktion, c.Kategorien, c.Version, c.CreatedAt)).ToListAsync();
        return View(new EinwilligungenVm(zeilen, filter, seite, seiten, zahlen));
    }
}
