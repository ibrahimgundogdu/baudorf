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

/// <summary>Startseite von baudorf.de: Texte, Bilder und Listen der festen Abschnitte.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/startseite")]
public class StartseiteController(ApplicationDbContext db, WebStatus web, ILogger<StartseiteController> logger) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await db.HomeSections.AsNoTracking().Include(s => s.Items).ToDictionaryAsync(s => s.Key));

    private Task<HomeSection?> LadenAsync(string key) => db.HomeSections.Include(s => s.Items).FirstOrDefaultAsync(s => s.Key == key);

    [HttpGet("{key}")]
    public async Task<IActionResult> Bearbeiten(string key)
    {
        if (WebStartseite.Finde(key) is not { } a || await LadenAsync(key) is not { } s) return NotFound();
        return await FormularAsync(a, s, new AbschnittForm
        {
            Stand = Stand(s), IstSichtbar = s.IstSichtbar, Overline = s.Overline, Titel = WebStartseite.ZuText(s.Titel),
            Text = TextFeld(a, s.Text), BildUrl = s.BildUrl, CtaText = s.CtaText, CtaUrl = s.CtaUrl, Cta2Text = s.Cta2Text, Cta2Url = s.Cta2Url,
            Eintraege = a.Liste == Liste.Keine ? [] : Sortiert(s).Select((i, n) => AlsForm(a, i, n)).ToList(),
        });
    }

    private async Task<IActionResult> FormularAsync(Abschnitt a, HomeSection s, AbschnittForm f)
    {
        f.Abschnitt = a;
        f.Seite = s.IstSichtbar ? $"{web.BaseUrl}/{a.Anker}" : null;
        if (a.Key == "leistungen") f.Leistungen = await db.Leistungen.CountAsync(l => l.IstVeroeffentlicht);
        return View("Formular", f);
    }

    [HttpPost("{key}"), RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Speichern(string key, AbschnittForm f)
    {
        if (WebStartseite.Finde(key) is not { } a || await LadenAsync(key) is not { } s) return NotFound();
        if (f.Stand != Stand(s))
            ModelState.AddModelError("", T("Dieser Abschnitt wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));

        // Leere Zeilen zählen nicht. Die Reihenfolge im Formular ist die Reihenfolge auf der Website.
        f.Eintraege = f.Eintraege.Where(e => Leer(e.Titel) is not null || Leer(e.Text) is not null || Leer(e.Overline) is not null || Leer(e.Einheit) is not null || Leer(e.BildUrl) is not null).ToList();

        // Nur Bilder der eigenen Mediathek; was der Abschnitt schon zeigt, darf bleiben.
        var bisher = s.Items.Select(i => i.BildUrl).Append(s.BildUrl).ToHashSet();
        async Task BildAsync(string? url, string feld, bool video)
        {
            if (Leer(url) is { } u && !bisher.Contains(u) && (!video && WebStartseite.IstVideo(u) || !await db.MediaAssets.AnyAsync(m => m.Url == u)))
                ModelState.AddModelError(feld, T("Bitte ein Bild aus der Mediathek wählen oder hochladen."));
        }
        void Link(string? text, string? url, string? alt, string feld)
        {
            if (Leer(text) is null) return;
            if (Leer(url) is not { } u || u != alt && !WebStartseite.IstLink(u))
                ModelState.AddModelError(feld, T("Bitte eine Seite auswählen oder einen Link eingeben, der mit https:// beginnt."));
        }

        if (a.Bild) await BildAsync(f.BildUrl, nameof(f.BildUrl), false);
        if (a.Knopf) Link(f.CtaText, f.CtaUrl, s.CtaUrl, nameof(f.CtaUrl));
        if (a.Knopf2) Link(f.Cta2Text, f.Cta2Url, s.Cta2Url, nameof(f.Cta2Url));

        var titel = WebHtml.Gleich(f.Titel, WebStartseite.ZuText(s.Titel)) ? s.Titel : WebStartseite.ZuHtml(f.Titel);
        if (a.Titel && titel is null) ModelState.AddModelError(nameof(f.Titel), T("Bitte einen Titel eingeben."));
        if (titel?.Length > 300) ModelState.AddModelError(nameof(f.Titel), T("Dieser Text ist zu lang."));

        var neu = new List<HomeSectionItem>();
        if (a.Liste != Liste.Keine)
        {
            foreach (var e in f.Eintraege)
            {
                string Feld(string n) => $"Eintraege[{e.Nr}].{n}";
                var alt = s.Items.FirstOrDefault(i => i.Id == e.Id && e.Id != 0 && !neu.Contains(i));
                var i = alt ?? new HomeSectionItem();
                var t = Titel(a, e, alt);
                if (t is null) ModelState.AddModelError(Feld("Titel"), T(a.Liste == Liste.Stimmen ? "Bitte einen Namen eingeben." : a.Liste == Liste.Zahlen ? "Bitte eine Zahl oder ein Wort eingeben." : "Bitte einen Titel eingeben."));
                if (t?.Length > 160) ModelState.AddModelError(Feld("Titel"), T("Dieser Text ist zu lang."));
                if (a.Liste == Liste.Stimmen && Leer(e.Text) is null) ModelState.AddModelError(Feld("Text"), T("Bitte den Text der Stimme eingeben."));
                if (a.Liste == Liste.Slides)
                {
                    if (Leer(e.BildUrl) is null) ModelState.AddModelError(Feld("BildUrl"), T("Bitte ein Bild oder Video wählen."));
                    else await BildAsync(e.BildUrl, Feld("BildUrl"), true);
                }
                if (ModelState.IsValid)
                {
                    i.Titel = t;
                    if (a.Liste != Liste.Namen && !WebHtml.Gleich(e.Text, i.Text)) i.Text = Zeilen(e.Text);
                    if (a.Liste == Liste.Slides) { if (!WebHtml.Gleich(e.Overline, i.Overline)) i.Overline = Leer(e.Overline); i.BildUrl = Leer(e.BildUrl); }
                }
                neu.Add(i);
            }
            if (a.Liste == Liste.Slides && neu.Count == 0) ModelState.AddModelError("", T("Der Titelbereich braucht mindestens ein Bild."));
            if (neu.Count > a.Hoechstens) ModelState.AddModelError("", TF("Höchstens {0} Einträge sind möglich.", a.Hoechstens));
        }
        if (!ModelState.IsValid) return await FormularAsync(a, s, f);

        s.IstSichtbar = f.IstSichtbar;
        if (a.Kopf && !WebHtml.Gleich(f.Overline, s.Overline)) s.Overline = Leer(f.Overline);
        if (a.Titel) s.Titel = titel;
        // Unverändert abgeschickter Text bleibt Zeichen für Zeichen, wie er ist.
        if (a.Text && !WebHtml.Gleich(f.Text, TextFeld(a, s.Text))) s.Text = TextHtml(a) ? WebStartseite.ZuHtml(f.Text, absaetze: true) : Zeilen(f.Text);
        if (a.Bild) s.BildUrl = Leer(f.BildUrl);
        if (a.Knopf) (s.CtaText, s.CtaUrl) = (Leer(f.CtaText), Leer(f.CtaUrl));
        if (a.Knopf2) (s.Cta2Text, s.Cta2Url) = (Leer(f.Cta2Text), Leer(f.Cta2Url));
        if (a.Liste != Liste.Keine)
        {
            db.HomeSectionItems.RemoveRange(s.Items.Except(neu).ToList());
            var letzte = -1;
            foreach (var i in neu)
            {
                var istNeu = i.Id == 0;
                if (istNeu || i.Reihenfolge <= letzte) i.Reihenfolge = letzte + 1;
                letzte = i.Reihenfolge;
                if (istNeu) s.Items.Add(i);
            }
            // Ohne eigene Stimmen zeigt die Website sonst den alten Beispieltext des Abschnitts.
            if (a.Liste == Liste.Stimmen && neu.Count == 0) (s.Titel, s.Text) = (null, null);
        }
        await db.SaveChangesAsync();
        logger.LogInformation("Startseite, Abschnitt {Key} gespeichert von {Person}.", key, Ich);
        Hinweis(s.IstSichtbar ? "Gespeichert. Die Änderung ist auf der Website." : "Gespeichert. Der Abschnitt ist nicht auf der Website.");
        return LocalRedirect($"/web/startseite/{key}");
    }

    /// <summary>Titel, wie ihn die Website braucht; unverändert abgeschickt bleibt er Zeichen für Zeichen.</summary>
    private static string? Titel(Abschnitt a, EintragForm e, HomeSectionItem? alt)
    {
        if (alt is not null && AlsForm(a, alt, 0) is var v && WebHtml.Gleich(v.Titel, e.Titel) && WebHtml.Gleich(v.Einheit, e.Einheit)) return alt.Titel;
        if (Leer(e.Titel) is not { } t) return null;
        return a.Liste == Liste.Slides ? WebStartseite.ZuHtml(t) : a.Key == "zahlen" ? WebStartseite.Zusammensetzen(t, Leer(e.Einheit)) : t;
    }

    private static EintragForm AlsForm(Abschnitt a, HomeSectionItem i, int nr)
    {
        var (zahl, einheit) = a.Key == "zahlen" ? WebStartseite.Zerlegen(i.Titel) : (a.Liste == Liste.Slides ? WebStartseite.ZuText(i.Titel) : i.Titel, null);
        return new() { Nr = nr.ToString(), Id = i.Id, Overline = i.Overline, Titel = zahl, Einheit = einheit, Text = i.Text, BildUrl = i.BildUrl };
    }

    /// <summary>Nur dieser Text erscheint auf der Website als HTML mit Absätzen.</summary>
    private static bool TextHtml(Abschnitt a) => a.Key == "philosophie";
    private static string? TextFeld(Abschnitt a, string? text) => TextHtml(a) ? WebStartseite.ZuText(text) : text;
    private static string? Zeilen(string? s) => Leer(s)?.Replace("\r\n", "\n");
    private static IEnumerable<HomeSectionItem> Sortiert(HomeSection s) => s.Items.OrderBy(i => i.Reihenfolge).ThenBy(i => i.Id);

    private static string Stand(HomeSection s) => WebStand.Von(s.Overline, s.Titel, s.Text, s.BildUrl, s.CtaText, s.CtaUrl, s.Cta2Text, s.Cta2Url, s.IstSichtbar,
        Sortiert(s).Select(i => new { i.Id, i.Overline, i.Titel, i.Text, i.BildUrl }));
}
