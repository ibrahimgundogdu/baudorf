using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.RegularExpressions;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Web;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Texte der festen Seiten von baudorf-propertycare.de. Gespeichert wird nur, was vom Original abweicht.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/texte")]
public sealed class CareTexteController(PcDbContext db, IOptions<CareOptions> care, ILogger<CareTexteController> logger) : CrmController
{
    private static readonly Dictionary<string, string> Links = new()
    {
        ["start"] = "/", ["akte"] = "/#akte", ["ablauf"] = "/ablauf", ["leistungen"] = "/leistungen", ["mandate"] = "/mandate", ["ueber"] = "/ueber-uns",
        ["ratgeber"] = "/ratgeber", ["faq"] = "/faq", ["kontakt"] = "/kontakt", ["allgemein"] = "/",
    };

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var geaendert = await db.WebTexte.Select(t => t.Schluessel).ToListAsync();
        return View(Textkatalog.Seiten.Select(s => (s, geaendert.Count(k => k.StartsWith(s.Schluessel + ".")))).ToList());
    }

    [HttpGet("{seite}")]
    public async Task<IActionResult> Bearbeiten(string seite)
    {
        var s = Textkatalog.Seiten.FirstOrDefault(x => x.Schluessel == seite);
        return s is null ? NotFound() : View("Formular", Form(s, await WerteAsync(s)));
    }

    private async Task<Dictionary<string, WebtextWert>> WerteAsync(Textseite s)
    {
        var da = await db.WebTexte.AsNoTracking().Where(t => t.Schluessel.StartsWith(s.Schluessel + ".")).ToDictionaryAsync(t => t.Schluessel);
        return Felder(s).ToDictionary(f => f.Schluessel, f => da.TryGetValue(f.Schluessel, out var t) ? new WebtextWert(t.De, t.En ?? "", true) : new WebtextWert(f.De, f.En, false));
    }

    private static IEnumerable<Textfeld> Felder(Textseite s) => s.Abschnitte.SelectMany(a => a.Felder);
    private static string Stand(Dictionary<string, WebtextWert> werte) => WebStand.Von(werte.Values.SelectMany(w => new object?[] { w.De, w.En }).ToArray());

    /// <summary>Etwas mehr Platz als das Original, damit längere Texte die Gestaltung nicht sprengen.</summary>
    public static int Max(Textfeld f) => Math.Min(Textkatalog.MaxLaenge, Math.Max(f.De.Length, f.En.Length) * 8 / 5 + 20);

    private WebtexteForm Form(Textseite s, Dictionary<string, WebtextWert> werte) =>
        new() { Seite = s, Werte = werte, Stand = Stand(werte), Link = care.Value.BaseUrl.TrimEnd('/') + Links[s.Schluessel] };

    [HttpPost("{seite}"), RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Speichern(string seite, string? stand)
    {
        var s = Textkatalog.Seiten.FirstOrDefault(x => x.Schluessel == seite);
        if (s is null) return NotFound();
        var alt = await WerteAsync(s);
        var neu = new Dictionary<string, WebtextWert>();
        var fehler = new Dictionary<string, string>();
        foreach (var f in Felder(s))
        {
            string Eingabe(string sprache) => string.Join(' ', Request.Form[$"{sprache}.{f.Schluessel}"].ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var ist = Request.Form.ContainsKey("de." + f.Schluessel) && Request.Form.ContainsKey("en." + f.Schluessel);
            string de = ist ? Eingabe("de") : alt[f.Schluessel].De, en = ist ? Eingabe("en") : alt[f.Schluessel].En;
            if (de == "") (de, en) = (f.De, f.En); // leer = Original wiederherstellen
            if (Math.Max(de.Length, en.Length) is var l && l > Max(f)) fehler[f.Schluessel] = TF("Höchstens {0} Zeichen, jetzt sind es {1}.", Max(f), l);
            neu[f.Schluessel] = new(de, en, de != f.De || en != f.En);
        }
        var meldung = stand != Stand(alt) ? T("Dieser Eintrag wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben.")
            : fehler.Count > 0 ? T("Bitte die markierten Felder prüfen.") : null;
        if (meldung is not null)
            return View("Formular", new WebtexteForm { Seite = s, Werte = neu, Fehler = fehler, Meldung = meldung, Stand = stand ?? "", Link = care.Value.BaseUrl.TrimEnd('/') + Links[s.Schluessel] });

        var da = await db.WebTexte.Where(t => t.Schluessel.StartsWith(s.Schluessel + ".")).ToDictionaryAsync(t => t.Schluessel);
        foreach (var (k, w) in neu.Where(n => n.Value != alt[n.Key]))
        {
            if (!w.Geaendert) { if (da.TryGetValue(k, out var weg)) db.WebTexte.Remove(weg); continue; }
            if (!da.TryGetValue(k, out var t)) db.WebTexte.Add(t = new WebText { Schluessel = k });
            t.De = w.De; t.En = Leer(w.En); t.GeaendertAm = DateTime.UtcNow; t.GeaendertVon = Ich[..Math.Min(Ich.Length, 120)];
        }
        if (await db.SaveChangesAsync() > 0) logger.LogInformation("Texte der Seite {Seite} gespeichert von {Person}.", seite, Ich);
        Hinweis("Gespeichert. Die Website zeigt die Änderung in etwa einer halben Minute.");
        return LocalRedirect("/care/texte/" + seite);
    }
}

/// <summary>Fotos auf festen Plätzen der Website und das Hochladen für alle Formulare.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/fotos")]
public sealed class CareFotosController(PcDbContext db, CareFotos fotos, IDateiSpeicher speicher, ILogger<CareFotosController> logger) : CrmController
{
    private static readonly Dictionary<string, (string Name, string Hinweis)> Namen = new()
    {
        ["andrea"] = ("Porträt Andrea Krüger", "Startseite, Über uns, Kontakt und Kundenbereich. Hochformat."),
        ["interior"] = ("Wohnraum", "Startseite neben dem Beispielbericht. Querformat."),
        ["schwerpunkt"] = ("Geerbtes Zuhause", "Startseite, Abschnitt Besonderer Schwerpunkt. Querformat."),
        ["hero"] = ("Haus von außen", "Vorschaubild beim Teilen von Links, Anmeldeseite und Beispielansicht der Immobilienakte. Querformat."),
        ["detail1"] = ("Beispielbericht, Foto 1", "Kleines Foto im Beispielbericht. Querformat."),
        ["detail2"] = ("Beispielbericht, Foto 2", "Kleines Foto im Beispielbericht. Querformat."),
        ["detail3"] = ("Beispielbericht, Foto 3", "Kleines Foto im Beispielbericht. Querformat."),
    };

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var da = await db.WebFotoPlaetze.ToDictionaryAsync(p => p.Schluessel, p => p.FotoId);
        return View(WebFotoPlatz.Alle.Select(p => new WebfotoZeile(p.Schluessel, T(Namen[p.Schluessel].Name), T(Namen[p.Schluessel].Hinweis), p.Standardbild,
            da.TryGetValue(p.Schluessel, out var f) ? f : null)).ToList());
    }

    /// <summary>Drei im Browser verkleinerte JPEG-Dateien. Das Foto erscheint erst, wenn es einem Platz oder Eintrag zugeordnet ist.</summary>
    [HttpPost("hochladen"), RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> Hochladen(IFormFile? bild480, IFormFile? bild960, IFormFile? bild1600, int breite, CancellationToken ct)
    {
        IFormFile?[] dateien = [bild480, bild960, bild1600];
        foreach (var d in dateien) if (!await CareFotos.IstJpegAsync(d, ct)) return BadRequest(T("Das Foto konnte nicht gelesen werden. Bitte ein anderes Bild wählen."));
        if (breite < WebFoto.MinBreite || breite > WebFoto.Groessen[^1]) return BadRequest(TF("Das Foto ist zu klein. Es muss mindestens {0} Pixel breit sein.", WebFoto.MinBreite));
        await fotos.AufraeumenAsync();
        var f = await fotos.SpeichernAsync(dateien!, breite, ct);
        logger.LogInformation("Websitefoto {Foto} hochgeladen von {Person}.", f.Id, Ich);
        return Json(new { id = f.Id, url = CareFotos.Url(f.Id, "") });
    }

    [HttpPost("platz/{schluessel}")]
    public async Task<IActionResult> Platz(string schluessel, Guid? fotoId)
    {
        if (!Namen.ContainsKey(schluessel)) return NotFound();
        var p = await db.WebFotoPlaetze.FirstOrDefaultAsync(x => x.Schluessel == schluessel);
        if (fotoId is not Guid g)
        {
            if (p is not null) db.WebFotoPlaetze.Remove(p);
            Hinweis("Das ursprüngliche Bild wird wieder gezeigt.");
        }
        else
        {
            if (!await fotos.GibtEsAsync(g)) return BadRequest(T("Das Foto wurde nicht gefunden. Bitte noch einmal hochladen."));
            if (p is null) db.WebFotoPlaetze.Add(p = new WebFotoPlatz { Schluessel = schluessel });
            p.FotoId = g; p.GeaendertAm = DateTime.UtcNow; p.GeaendertVon = Ich[..Math.Min(Ich.Length, 120)];
            Hinweis("Gespeichert. Die Website zeigt die Änderung in etwa einer halben Minute.");
        }
        await db.SaveChangesAsync();
        return LocalRedirect("/care/fotos");
    }

    [HttpGet("datei/{id:guid}/{groesse:int}")]
    public async Task<IActionResult> Datei(Guid id, int groesse)
    {
        var datei = WebFoto.Groessen.Contains(groesse) && await fotos.GibtEsAsync(id) ? await speicher.OeffnenAsync(WebFoto.Pfad(id, groesse), HttpContext.RequestAborted) : null;
        if (datei is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=86400";
        return File(datei.Inhalt, "image/jpeg");
    }
}

/// <summary>Impressum, Datenschutz und Vertragsbedingungen: feste Seiten, nur bearbeiten.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/rechtstexte")]
public sealed partial class CareRechtstexteController(PcDbContext db, IOptions<CareOptions> care, ILogger<CareRechtstexteController> logger) : CrmController
{
    public static readonly (string Slug, string Name)[] Seiten = [("impressum", "Impressum"), ("datenschutz", "Datenschutzerklärung"), ("vertragsbedingungen", "Vertragsbedingungen")];

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var da = await db.WebRecht.AsNoTracking().ToDictionaryAsync(r => r.Slug);
        return View(Seiten.Where(s => da.ContainsKey(s.Slug)).Select(s => (s.Slug, s.Name, Recht: da[s.Slug])).ToList());
    }

    [HttpGet("{slug}")]
    public async Task<IActionResult> Bearbeiten(string slug)
    {
        var r = await db.WebRecht.AsNoTracking().FirstOrDefaultAsync(x => x.Slug == slug);
        return r is null ? NotFound() : View("Formular", Anzeige(new() { Stand = WebStand.Von(r.Html), Text = CareHtml.FuerEditor(r.Html) }, r));
    }

    [HttpPost("{slug}"), RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Speichern(string slug, WebrechtForm f)
    {
        var r = await db.WebRecht.FirstOrDefaultAsync(x => x.Slug == slug);
        if (r is null) return NotFound();
        // Unverändert abgeschickter Text bleibt Zeichen für Zeichen, wie er ist.
        var html = WebHtml.Gleich(f.Text, CareHtml.FuerEditor(r.Html)) ? r.Html : CareHtml.Saeubern(f.Text) ?? "";
        if (string.IsNullOrWhiteSpace(WebUtility.HtmlDecode(Tag().Replace(html, " ")))) ModelState.AddModelError("", T("Der Text darf nicht leer sein. Die Website verlinkt diese Seite überall."));
        if (f.Stand != WebStand.Von(r.Html)) ModelState.AddModelError("", T("Dieser Rechtstext wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        if (!ModelState.IsValid) return View("Formular", Anzeige(f, r));
        if (html != r.Html)
        {
            r.Html = html; r.GeaendertAm = DateTime.UtcNow; r.GeaendertVon = Ich[..Math.Min(Ich.Length, 120)];
            await db.SaveChangesAsync();
            logger.LogInformation("Rechtstext {Slug} von Property Care gespeichert von {Person}.", slug, Ich);
        }
        Hinweis("Gespeichert. Die Website zeigt die Änderung in etwa einer halben Minute.");
        return LocalRedirect("/care/rechtstexte/" + slug);
    }

    private WebrechtForm Anzeige(WebrechtForm f, WebRecht r)
    {
        f.Slug = r.Slug; f.Titel = Seiten.First(s => s.Slug == r.Slug).Name; f.GeaendertAm = r.GeaendertAm; f.GeaendertVon = r.GeaendertVon;
        f.Seite = care.Value.BaseUrl.TrimEnd('/') + "/" + r.Slug;
        return f;
    }

    [GeneratedRegex("<[^>]*>")] private static partial Regex Tag();
}

/// <summary>Telefon, WhatsApp, E-Mail und Adresse, wie sie überall auf der Website stehen.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/kontaktdaten")]
public sealed partial class CareKontaktdatenController(PcDbContext db, IOptions<CareOptions> care, ILogger<CareKontaktdatenController> logger) : CrmController
{
    // Vorgaben wie in SiteOptions der Website, solange nichts gespeichert ist
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var a = await db.WebAngaben.ToDictionaryAsync(x => x.Schluessel, x => x.Wert);
        string Wert(string k, string sonst) => a.GetValueOrDefault(k, sonst);
        return View(new CareKontaktForm
        {
            Telefon = Wert(WebAngabe.Telefon, care.Value.Telefon), WhatsApp = Wert(WebAngabe.WhatsApp, care.Value.Telefon),
            Email = Wert(WebAngabe.Email, "andrea.krueger@baudorf-propertycare.de"), Strasse = Wert(WebAngabe.Strasse, "Auf der Egge 68"),
            Plz = Wert(WebAngabe.Plz, "42555"), Ort = Wert(WebAngabe.Ort, "Velbert"), ZeitVon = Wert(WebAngabe.ZeitVon, "09:00"), ZeitBis = Wert(WebAngabe.ZeitBis, "18:00"),
        });
    }

    [HttpPost("")]
    public async Task<IActionResult> Speichern(CareKontaktForm f)
    {
        void Falsch(string feld, string text) => ModelState.AddModelError(feld, T(text));
        if (WebAngabe.AlsLink(f.Telefon) is null || f.Telefon!.Length > 40) Falsch(nameof(f.Telefon), "Bitte die ganze Nummer mit Vorwahl eingeben, z. B. 0177 8387898.");
        if (WebAngabe.AlsLink(f.WhatsApp) is null || f.WhatsApp!.Length > 40) Falsch(nameof(f.WhatsApp), "Bitte die ganze Nummer mit Vorwahl eingeben, z. B. 0177 8387898.");
        if (Leer(f.Email) is not { Length: <= 120 } mail || !new EmailAddressAttribute().IsValid(mail) || !mail[(mail.IndexOf('@') + 1)..].Contains('.')) Falsch(nameof(f.Email), "Bitte eine gültige E-Mail-Adresse eingeben.");
        if (Leer(f.Strasse) is not { Length: <= 80 }) Falsch(nameof(f.Strasse), "Bitte Straße und Hausnummer eingeben.");
        if (!Plz().IsMatch(f.Plz?.Trim() ?? "")) Falsch(nameof(f.Plz), "Bitte eine Postleitzahl mit fünf Ziffern eingeben.");
        if (Leer(f.Ort) is not { Length: <= 60 }) Falsch(nameof(f.Ort), "Bitte den Ort eingeben.");
        if (!TimeOnly.TryParseExact(f.ZeitVon, "HH:mm", out var von) || !TimeOnly.TryParseExact(f.ZeitBis, "HH:mm", out var bis) || bis <= von) Falsch(nameof(f.ZeitBis), "Das Ende muss nach dem Beginn liegen.");
        if (!ModelState.IsValid) return View("Index", f);

        var da = await db.WebAngaben.ToDictionaryAsync(x => x.Schluessel);
        foreach (var (k, wert) in new[] { (WebAngabe.Telefon, f.Telefon), (WebAngabe.WhatsApp, f.WhatsApp), (WebAngabe.Email, f.Email), (WebAngabe.Strasse, f.Strasse),
            (WebAngabe.Plz, f.Plz), (WebAngabe.Ort, f.Ort), (WebAngabe.ZeitVon, f.ZeitVon), (WebAngabe.ZeitBis, f.ZeitBis) })
        {
            var w = wert!.Trim();
            if (!da.TryGetValue(k, out var a)) db.WebAngaben.Add(a = new WebAngabe { Schluessel = k });
            if (a.Wert == w) continue;
            a.Wert = w; a.GeaendertAm = DateTime.UtcNow; a.GeaendertVon = Ich[..Math.Min(Ich.Length, 120)];
        }
        await db.SaveChangesAsync();
        logger.LogInformation("Kontaktdaten von Property Care gespeichert von {Person}.", Ich);
        Hinweis("Gespeichert. Die Website zeigt die Änderung in etwa einer halben Minute.");
        return LocalRedirect("/care/kontaktdaten");
    }

    [GeneratedRegex(@"^\d{5}$")] private static partial Regex Plz();
}
