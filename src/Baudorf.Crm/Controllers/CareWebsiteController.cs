using System.Reflection;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Web;
using Baudorf.PropertyCare.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>
/// Gemeinsame Verwaltung der Listen von baudorf-propertycare.de (Leistungen, Betreuungsmodelle, Fragen, Ratgeber):
/// Liste mit Reihenfolge, ein Formular aus der Feldbeschreibung, mindestens ein Eintrag bleibt sichtbar.
/// </summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
public abstract class CareWebsiteController<T>(PcDbContext db, CareFotos fotos, IOptions<CareOptions> care, ILogger logger) : CrmController where T : WebEintrag, new()
{
    protected PcDbContext Db => db;
    protected abstract Webbereich Bereich { get; }
    protected abstract WebeintragZeile Zeile(T e);
    /// <summary>Seite des Eintrags auf der Website, ohne Domain.</summary>
    protected virtual string? Seite(T e) => null;
    /// <summary>Beim Anlegen: feste Adresse und Ähnliches.</summary>
    protected virtual Task VorbereitenAsync(T e) => Task.CompletedTask;
    /// <summary>Grund, warum der Eintrag gerade nicht ausgeblendet oder gelöscht werden darf.</summary>
    protected virtual Task<string?> HindernisAsync(T e, bool loeschen) => Task.FromResult<string?>(null);

    private Task<List<T>> AlleAsync() => db.Set<T>().OrderBy(x => x.Reihenfolge).ThenBy(x => x.Id).ToListAsync();

    private static PropertyInfo Eigenschaft(string name) => typeof(T).GetProperty(name) ?? throw new InvalidOperationException($"{typeof(T).Name}.{name} fehlt.");
    private static string? Lesen(T e, string name) => Eigenschaft(name).GetValue(e)?.ToString();
    private static Guid? Foto(T e) => typeof(T).GetProperty("FotoId")?.GetValue(e) as Guid?;
    private static bool? Hervorgehoben(T e) => typeof(T).GetProperty("Hervorgehoben")?.GetValue(e) as bool?;

    private string Stand(T e) => WebStand.Von([.. Bereich.Felder.SelectMany(f => f.Namen).Select(n => Lesen(e, n)), e.Aktiv, Hervorgehoben(e), Foto(e)]);

    private WebeintragForm Form(T e, Dictionary<string, string?>? werte = null, Dictionary<string, string>? fehler = null, string? meldung = null, string? stand = null, bool? aktiv = null, bool? hervor = null, Guid? foto = null) => new()
    {
        Bereich = Bereich, Id = e.Id, Titel = e.Id == 0 ? T(Bereich.Neu) : Zeile(e).Titel, Stand = stand ?? Stand(e),
        Werte = werte ?? Bereich.Felder.SelectMany(f => f.Namen).ToDictionary(n => n, n => Lesen(e, n)), Fehler = fehler ?? [], Meldung = meldung,
        Aktiv = aktiv ?? e.Aktiv, Hervorgehoben = Hervorgehoben(e) is bool h ? hervor ?? h : null, FotoId = werte is null ? Foto(e) : foto,
        Standardbild = typeof(T).GetProperty("Standardbild")?.GetValue(e) as string ?? "interior",
        Seite = e.Id != 0 && e.Aktiv && Seite(e) is string s ? care.Value.BaseUrl.TrimEnd('/') + s : null,
    };

    [HttpGet("")]
    public async Task<IActionResult> Index() => View("~/Views/CareWebsite/Liste.cshtml", new WebeintragListe(Bereich, (await AlleAsync()).ConvertAll(Zeile)));

    [HttpGet("neu")]
    public IActionResult Neu() => Formular(Form(new T { Aktiv = true }));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var e = await db.Set<T>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return e is null ? NotFound() : Formular(Form(e));
    }

    private ViewResult Formular(WebeintragForm f) => View("~/Views/CareWebsite/Formular.cshtml", f);

    [HttpPost("neu"), HttpPost("{id:int}"), RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> Speichern(int id, string? stand, bool aktiv, bool hervorgehoben, Guid? fotoId)
    {
        var e = id == 0 ? new T() : await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();

        var werte = Bereich.Felder.SelectMany(f => f.Namen).ToDictionary(n => n, n => (string?)Request.Form["f." + n].ToString());
        var fehler = new Dictionary<string, string>();
        var neu = new Dictionary<string, object?>();
        foreach (var f in Bereich.Felder) Pruefen(f, e, werte, neu, fehler);
        if (fotoId is Guid g && g != Foto(e) && (!Bereich.MitFoto || !await fotos.GibtEsAsync(g))) fehler["Foto"] = T("Das Foto wurde nicht gefunden. Bitte noch einmal hochladen.");

        string? meldung = null;
        if (id != 0 && stand != Stand(e)) meldung = T("Dieser Eintrag wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben.");
        else if (e.Aktiv && !aktiv && id != 0)
            meldung = !await db.Set<T>().AnyAsync(x => x.Aktiv && x.Id != id) ? T("Mindestens ein Eintrag muss auf der Website bleiben.") : await HindernisAsync(e, false);
        if (meldung is not null || fehler.Count > 0)
            return Formular(Form(e, werte, fehler, meldung ?? T("Bitte die markierten Felder prüfen."), stand, aktiv, hervorgehoben, fotoId));

        foreach (var (name, wert) in neu) Eigenschaft(name).SetValue(e, wert);
        typeof(T).GetProperty("Hervorgehoben")?.SetValue(e, hervorgehoben);
        if (Bereich.MitFoto) Eigenschaft("FotoId").SetValue(e, fotoId);
        e.Aktiv = aktiv;
        if (id == 0)
        {
            await VorbereitenAsync(e);
            e.Reihenfolge = (await db.Set<T>().MaxAsync(x => (int?)x.Reihenfolge) ?? 0) + 1;
            db.Set<T>().Add(e);
        }
        if (db.ChangeTracker.HasChanges())
        {
            e.GeaendertAm = DateTime.UtcNow;
            e.GeaendertVon = Ich[..Math.Min(Ich.Length, 120)];
            await db.SaveChangesAsync();
            logger.LogInformation("{Bereich} {Id} gespeichert von {Person}.", Bereich.Titel, e.Id, Ich);
        }
        Hinweis(e.Aktiv ? "Gespeichert. Die Website zeigt die Änderung in etwa einer halben Minute." : "Gespeichert. Der Eintrag ist nicht auf der Website.");
        return LocalRedirect($"{Bereich.Pfad}/{e.Id}");
    }

    private static void Pruefen(Webfeld f, T e, Dictionary<string, string?> werte, Dictionary<string, object?> neu, Dictionary<string, string> fehler)
    {
        var deName = f.Namen.First();
        if (f.Art == FeldArt.Zahl)
        {
            if (int.TryParse(werte[deName], out var z) && z >= 1 && z <= f.Max) neu[deName] = z;
            else fehler[deName] = TF("Bitte eine Zahl von 1 bis {0} eingeben.", f.Max);
            return;
        }
        if (f.Art == FeldArt.Liste)
        {
            // Beide Sprachen gemeinsam, damit Zeile für Zeile zusammenpasst
            string[] Teilen(string? s) => (s ?? "").Replace("\r", "").TrimEnd().Split('\n').Select(x => x.Trim()).ToArray();
            string[] de = Teilen(werte[deName]), en = Teilen(werte[f.Name + "En"]);
            if (en.Skip(de.Length).Any(x => x != "")) fehler[f.Name + "En"] = T("Die englische Liste hat mehr Zeilen als die deutsche.");
            var paare = de.Select((d, i) => (d, e: i < en.Length ? en[i] : "")).ToList();
            if (paare.Any(p => p.d == "" && p.e != "")) fehler[f.Name + "En"] = T("Eine englische Zeile hat kein deutsches Gegenstück.");
            paare.RemoveAll(p => p.d == "");
            werte[deName] = string.Join('\n', paare.Select(p => p.d));
            werte[f.Name + "En"] = string.Join('\n', paare.Select(p => p.e)).TrimEnd('\n');
        }
        foreach (var name in f.Namen)
        {
            var alt = Lesen(e, name);
            var wert = (werte[name] ?? "").Replace("\r", "").Trim();
            if (f.Art == FeldArt.Html) wert = WebHtml.Gleich(wert, CareHtml.FuerEditor(alt)) ? alt ?? "" : CareHtml.Saeubern(wert) ?? "";
            else if (f.Art == FeldArt.Zeile) wert = string.Join(' ', wert.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (wert == "" && f.Pflicht && name == deName) fehler[name] = TF("Bitte „{0}“ ausfüllen.", T(f.Titel));
            else if (wert.Length > f.Max) fehler[name] = TF("Höchstens {0} Zeichen, jetzt sind es {1}.", f.Max, wert.Length);
            neu[name] = wert != "" ? wert : Pflichtspalte(name) ? "" : null;
        }
    }

    private static bool Pflichtspalte(string name) => new NullabilityInfoContext().Create(Eigenschaft(name)).WriteState == NullabilityState.NotNull;

    [HttpPost("{id:int}/verschieben")]
    public async Task<IActionResult> Verschieben(int id, bool hoch)
    {
        if (WebListe.Verschieben(await AlleAsync(), x => x.Id == id, hoch, (x, n) => x.Reihenfolge = n)) await db.SaveChangesAsync();
        return LocalRedirect(Bereich.Pfad);
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        var e = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        var grund = e.Aktiv && !await db.Set<T>().AnyAsync(x => x.Aktiv && x.Id != id) ? T("Mindestens ein Eintrag muss auf der Website bleiben.") : await HindernisAsync(e, true);
        if (grund is not null)
        {
            Fehler(grund);
            return LocalRedirect($"{Bereich.Pfad}/{id}");
        }
        db.Set<T>().Remove(e);
        await db.SaveChangesAsync();
        logger.LogInformation("{Bereich} {Id} gelöscht von {Person}.", Bereich.Titel, id, Ich);
        Hinweis("Eintrag gelöscht.");
        return LocalRedirect(Bereich.Pfad);
    }
}

[Route("care/leistungen")]
public sealed class CareLeistungenController(PcDbContext db, CareFotos fotos, IOptions<CareOptions> care, ILogger<CareLeistungenController> logger)
    : CareWebsiteController<WebLeistung>(db, fotos, care, logger)
{
    protected override Webbereich Bereich { get; } = new("/care/leistungen", "care-leistungen", "Leistungen",
        "Karten auf der Startseite von baudorf-propertycare.de und die Auswahl im Anfrageformular. Jede Leistung hat eine eigene Seite.", "Neue Leistung", "layers",
        "Diese Leistung mit ihrer Seite endgültig löschen? Wenn sie nur nicht mehr sichtbar sein soll, reicht es, „Auf der Website zeigen“ auszuschalten.",
        [
            new("Titel", "Titel", 80), new("Kennung", "Englischer Name über dem Titel", 60, Zweisprachig: false, Pflicht: false),
            new("Tag", "Kurzes Schild, z. B. „Für Erben“", 40), new("Claim", "Leitsatz unter dem Titel", 160),
            new("Kurz", "Kurztext auf der Karte", 300, FeldArt.Text), new("Intro", "Einleitung auf der Seite", 600, FeldArt.Text, Zeilen: 4),
            new("FuerWen", "Für wen", 1000, FeldArt.Liste, Hinweis: "Ein Punkt je Zeile."),
            new("Punkte", "Leistungsumfang", 4000, FeldArt.Liste, Hinweis: "Ein Punkt je Zeile.", Zeilen: 9),
            new("Grenze", "Klare Abgrenzung (was nicht dazugehört)", 600, FeldArt.Text, Pflicht: false),
        ], MitFoto: true) { Entitaet = nameof(WebLeistung) };

    protected override WebeintragZeile Zeile(WebLeistung l) => new(l.Id, l.TitelDe, l.ClaimDe, CareFotos.Url(l.FotoId, l.Standardbild, 480), l.Aktiv);
    protected override string? Seite(WebLeistung l) => "/leistungen/" + l.Slug;

    protected override async Task VorbereitenAsync(WebLeistung l)
    {
        // Platz für "-2", weil Adresse und Schlüssel höchstens 40 Zeichen haben
        var kurz = l.TitelDe.Length > 34 ? l.TitelDe[..34] : l.TitelDe;
        l.Slug = await WebListe.FreierSlugAsync(kurz, "leistung", s => Db.WebLeistungen.AnyAsync(x => x.Slug == s || x.Anliegen == s || s == "mandat" || s == "sonstiges"));
        if (l.Slug.Length > 40) l.Slug = "leistung-" + Guid.NewGuid().ToString("N")[..8];
        l.Anliegen = l.Slug;
    }

    protected override async Task<string?> HindernisAsync(WebLeistung l, bool loeschen)
    {
        if (await Db.Banner.AnyAsync(b => b.Aktiv && b.KnopfZiel == "/leistungen/" + l.Slug)) return T("Ein sichtbares Banner verlinkt auf diese Leistung. Bitte zuerst dort ein anderes Ziel wählen.");
        return loeschen && await Db.Objekte.AnyAsync(o => o.Leistung == l.Slug) ? T("Betreute Objekte verwenden diese Leistung. Sie kann nur ausgeblendet werden.") : null;
    }
}

[Route("care/modelle")]
public sealed class CareModelleController(PcDbContext db, CareFotos fotos, IOptions<CareOptions> care, ILogger<CareModelleController> logger)
    : CareWebsiteController<WebMandat>(db, fotos, care, logger)
{
    protected override Webbereich Bereich { get; } = new("/care/modelle", "care-modelle", "Betreuungsmodelle",
        "Presence, Signature und Private Office auf der Startseite und der Seite Mandate.", "Neues Modell", "star", "Dieses Modell endgültig löschen?",
        [
            new("Name", "Name", 40, Zweisprachig: false), new("Fuer", "Kleine Zeile über dem Namen", 80), new("Text", "Text", 300, FeldArt.Text),
            new("Punkte", "Enthaltene Punkte", 2000, FeldArt.Liste, Hinweis: "Ein Punkt je Zeile.", Zeilen: 6), new("Abschluss", "Zeile über dem Knopf", 80),
        ]) { Entitaet = nameof(WebMandat) };

    protected override WebeintragZeile Zeile(WebMandat m) => new(m.Id, m.Name, m.TextDe, null, m.Aktiv, m.Hervorgehoben ? T("Hervorgehoben") : null);
    protected override string? Seite(WebMandat m) => "/mandate";
}

[Route("care/fragen")]
public sealed class CareFragenController(PcDbContext db, CareFotos fotos, IOptions<CareOptions> care, ILogger<CareFragenController> logger)
    : CareWebsiteController<WebFrage>(db, fotos, care, logger)
{
    protected override Webbereich Bereich { get; } = new("/care/fragen", "care-fragen", "Häufige Fragen",
        "Seite FAQ von baudorf-propertycare.de. Die ersten sechs stehen auch auf der Startseite.", "Neue Frage", "message", "Diese Frage endgültig löschen?",
        [new("Frage", "Frage", 200), new("Antwort", "Antwort", 2000, FeldArt.Text, Zeilen: 6)]) { Entitaet = nameof(WebFrage) };

    protected override WebeintragZeile Zeile(WebFrage f) => new(f.Id, f.FrageDe, f.AntwortDe, null, f.Aktiv);
    protected override string? Seite(WebFrage f) => "/faq";
}

[Route("care/ratgeber")]
public sealed class CareRatgeberController(PcDbContext db, CareFotos fotos, IOptions<CareOptions> care, ILogger<CareRatgeberController> logger)
    : CareWebsiteController<WebArtikel>(db, fotos, care, logger)
{
    protected override Webbereich Bereich { get; } = new("/care/ratgeber", "care-ratgeber", "Ratgeber",
        "Beiträge für Eigentümer. Die ersten drei stehen auch auf der Startseite.", "Neuer Beitrag", "note", "Diesen Beitrag endgültig löschen?",
        [
            new("Titel", "Titel", 160), new("Kategorie", "Thema, z. B. „Winter“", 40), new("Teaser", "Kurztext", 300, FeldArt.Text),
            new("Minuten", "Lesezeit in Minuten", 60, FeldArt.Zahl, Zweisprachig: false), new("Text", "Text", 60000, FeldArt.Html),
            new("Checkliste", "Checkliste am Ende", 2000, FeldArt.Liste, Pflicht: false, Hinweis: "Ein Punkt je Zeile.", Zeilen: 5),
        ], MitFoto: true) { Entitaet = nameof(WebArtikel) };

    protected override WebeintragZeile Zeile(WebArtikel a) => new(a.Id, a.TitelDe, a.TeaserDe, CareFotos.Url(a.FotoId, a.Standardbild, 480), a.Aktiv, a.KategorieDe);
    protected override string? Seite(WebArtikel a) => "/ratgeber/" + a.Slug;

    protected override async Task VorbereitenAsync(WebArtikel a)
    {
        var kurz = a.TitelDe.Length > 90 ? a.TitelDe[..90] : a.TitelDe;
        a.Slug = await WebListe.FreierSlugAsync(kurz, "beitrag", s => Db.WebArtikel.AnyAsync(x => x.Slug == s));
        if (a.Slug.Length > 120) a.Slug = "beitrag-" + Guid.NewGuid().ToString("N")[..8];
    }
}
