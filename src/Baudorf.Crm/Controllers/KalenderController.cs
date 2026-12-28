using System.Globalization;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Termine und Aufgaben planen. Dieselben Adressen liefern dem Skript nur den Inhalt des Dialogs, sonst eine ganze Seite.</summary>
[Route("kalender")]
public class KalenderController(CrmDbContext db, KalenderService kalender, TerminService termine, CareStatus care) : CrmController
{
    private bool Dialog => Request.Headers.XRequestedWith == "fetch";

    [HttpGet("")]
    public async Task<IActionResult> Index(string? ansicht, DateOnly? datum, string? person)
    {
        await kalender.MerkenAsync(User);
        ansicht = ansicht is "monat" or "liste" ? ansicht : "woche";
        var heute = Zeit.Heute;
        var tag = datum is { Year: >= 2000 and <= 2100 } d ? d : heute;
        person = Leer(person) is { } p && p != Ich ? p : "";

        static DateOnly Montag(DateOnly t) => t.AddDays(-(((int)t.DayOfWeek + 6) % 7));
        DateOnly von, bis, zurueck, weiter;
        if (ansicht == "monat")
        {
            var erster = new DateOnly(tag.Year, tag.Month, 1);
            von = Montag(erster);
            bis = Montag(erster.AddMonths(1).AddDays(-1)).AddDays(7);
            (zurueck, weiter) = (erster.AddMonths(-1), erster.AddMonths(1));
        }
        else if (ansicht == "liste") (von, bis, zurueck, weiter) = (tag, tag.AddDays(30), tag.AddDays(-30), tag.AddDays(30));
        else (von, bis, zurueck, weiter) = (Montag(tag), Montag(tag).AddDays(7), tag.AddDays(-7), tag.AddDays(7));

        var filter = person switch { "" => Ich, "alle" => null, _ => person };
        // Der Tag nach der Woche gehört zur Tagesliste auf dem Handy ("Morgen" am Sonntag).
        var eintraege = await kalender.LadenAsync(von, ansicht == "woche" ? bis.AddDays(1) : bis, filter, User);
        var plan = ansicht == "woche" ? await kalender.ZuPlanenAsync(filter, 15) : default;
        var tage = Enumerable.Range(0, bis.DayNumber - von.DayNumber).Select(von.AddDays).ToList();

        return View(new KalenderVm
        {
            Ansicht = ansicht, Datum = tag, Heute = heute, Tage = tage,
            ListenTage = ansicht == "woche" ? [tag, tag.AddDays(1)] : tage,
            Eintraege = eintraege.ToLookup(e => e.Tag),
            Zurueck = zurueck, Weiter = weiter, Person = person,
            Personen = await kalender.PersonenAsync(Ich, person is "" or "alle" ? null : person),
            Ueberfaellig = plan.Ueberfaellig ?? [], UeberfaelligGesamt = plan.UeberfaelligGesamt,
            OhneDatum = plan.OhneDatum ?? [], OhneDatumGesamt = plan.OhneDatumGesamt,
            MitCare = care.Aktiv && User.DarfCare(),
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Ansehen(int id, string? returnUrl)
    {
        var a = await db.Aktivitaeten.AsNoTracking().Include(x => x.Kategorie).Include(x => x.Objekt).Include(x => x.Erinnerungen)
            .Include(x => x.Kontakt).ThenInclude(k => k!.Kommunikation).FirstOrDefaultAsync(x => x.Id == id && x.Typ != AktivitaetTypen.Notiz);
        if (a is null) return NotFound();
        var vm = new TerminVm(a, TerminErinnerung.Telefon(a.Kontakt), Ziel(returnUrl, a), TerminService.DarfLoeschen(a, User), await termine.Folgende(a).CountAsync());
        return Dialog ? PartialView("_Termin", vm) : View("Termin", vm);
    }

    [HttpGet("neu")]
    public async Task<IActionResult> Neu(string? typ, DateOnly? datum, TimeOnly? zeit, int? kontaktId, int? objektId, int? dealId, string? returnUrl)
    {
        var aufgabe = string.Equals(typ, AktivitaetTypen.Aufgabe, StringComparison.OrdinalIgnoreCase);
        var f = new TerminForm
        {
            Typ = aufgabe ? AktivitaetTypen.Aufgabe : AktivitaetTypen.Termin,
            Datum = datum ?? (aufgabe ? null : Zeit.Heute), Von = zeit, Bis = aufgabe || zeit is not { Hour: < 23 } z ? null : z.AddHours(1),
            KontaktId = kontaktId, ObjektId = objektId, DealId = dealId, Zustaendig = Ich,
            Erinnerungen = aufgabe ? [] : [1440, 60], ReturnUrl = returnUrl,
        };
        if (objektId is not null && await db.Objekte.FindAsync(objektId) is { } o) f.Ort = KalenderService.Adresse(o);
        return await Formular(f);
    }

    [HttpGet("{id:int}/bearbeiten")]
    public async Task<IActionResult> Bearbeiten(int id, string? returnUrl)
    {
        var a = await db.Aktivitaeten.AsNoTracking().Include(x => x.Erinnerungen).FirstOrDefaultAsync(x => x.Id == id && x.Typ != AktivitaetTypen.Notiz);
        if (a is null) return NotFound();
        var z = KalenderService.Zeitpunkt(a);
        var ganztags = z?.TimeOfDay == TimeSpan.Zero && a.Ende is null;
        return await Formular(new TerminForm
        {
            Id = a.Id, Typ = a.Typ, KategorieId = a.KategorieId, Titel = a.Titel,
            Datum = z is { } t ? DateOnly.FromDateTime(t) : null, Von = z is { } v && !ganztags ? TimeOnly.FromDateTime(v) : null,
            Bis = a.Ende is { } e && e.Date == z?.Date ? TimeOnly.FromDateTime(e) : null,
            KontaktId = a.KontaktId, ObjektId = a.ObjektId, DealId = a.DealId, Ort = a.Ort, Zustaendig = Leer(a.Zustaendig),
            Erinnerungen = [.. a.Erinnerungen.Select(x => x.MinutenVorher)], Beschreibung = a.Beschreibung, ReturnUrl = returnUrl,
        });
    }

    [HttpPost("speichern")]
    public async Task<IActionResult> Speichern(TerminForm f)
    {
        var plan = await termine.PruefenAsync(f);
        if (plan.Fehlt) return NotFound();
        // Ein unlesbares Datum hat schon seine eigene Meldung.
        foreach (var (feld, text) in plan.Fehler)
            if (ModelState.GetFieldValidationState(feld) != Microsoft.AspNetCore.Mvc.ModelBinding.ModelValidationState.Invalid) ModelState.AddModelError(feld, text);
        if (!ModelState.IsValid) { f.Erinnerungen = [.. plan.Minuten]; return await Formular(f, 422); }

        var (neu, termin) = (plan.Vorhanden is null, f.Typ == AktivitaetTypen.Termin);
        await termine.SpeichernAsync(plan, f, Ich);
        await kalender.MerkenAsync(User);
        TempData["Hinweis"] = plan.Tage.Count > 1 ? Sprache.TF("{0} Termine angelegt.", plan.Tage.Count)
            : Sprache.T(neu ? termin ? "Termin angelegt." : "Aufgabe angelegt." : termin ? "Termin gespeichert." : "Aufgabe gespeichert.");
        return Weiter(f.ReturnUrl, f.Datum);
    }

    /// <summary>Ziehen im Kalender. Ohne Uhrzeit wird der Eintrag ganztägig, die Dauer bleibt sonst erhalten.</summary>
    [HttpPost("{id:int}/verschieben")]
    public async Task<IActionResult> Verschieben(int id, DateOnly datum, TimeOnly? zeit)
    {
        var a = await db.Aktivitaeten.Include(x => x.Erinnerungen).FirstOrDefaultAsync(x => x.Id == id && x.Typ != AktivitaetTypen.Notiz);
        if (a is null) return NotFound();
        if (!ModelState.IsValid || datum.Year is < 2000 or > 2100) return BadRequest();
        var neu = datum.ToDateTime(zeit ?? default);
        TerminService.Verschieben(a, datum, zeit);
        await db.SaveChangesAsync();
        TempData["Hinweis"] = Sprache.TF("Verschoben: {0}", CareFmt.Tag(neu) + (zeit is null ? "" : ", " + CareFmt.UhrText(neu)));
        return Json(new { ok = true });
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id, bool folgende, string? returnUrl)
    {
        var a = await db.Aktivitaeten.FirstOrDefaultAsync(x => x.Id == id && x.Typ != AktivitaetTypen.Notiz);
        if (a is null) return NotFound();
        if (!TerminService.DarfLoeschen(a, User)) return Forbid();
        var zeit = KalenderService.Zeitpunkt(a);
        await termine.LoeschenAsync(a, folgende);
        Hinweis(folgende ? "Termine gelöscht." : a.Typ == AktivitaetTypen.Termin ? "Termin gelöscht." : "Aufgabe gelöscht.");
        return Weiter(returnUrl, zeit is { } z ? DateOnly.FromDateTime(z) : null);
    }

    private async Task<IActionResult> Formular(TerminForm f, int status = 200)
    {
        f.Kategorien = await db.Aktivitaetskategorien.AsNoTracking().Where(k => k.Aktiv || k.Id == f.KategorieId).OrderBy(k => k.Sortierung).ThenBy(k => k.Name).ToListAsync();
        f.Personen = await kalender.PersonenAsync(Ich, f.Zustaendig);
        if (f.KontaktId is { } k) f.KontaktName = await db.Kontakte.Where(x => x.Id == k).Select(x => x.Anzeigename).FirstOrDefaultAsync();
        if (f.ObjektId is { } o) f.ObjektName = (await db.Objekte.FindAsync(o))?.Anzeigename;
        Response.StatusCode = status;
        return Dialog ? PartialView("_Formular", f) : View("Formular", f);
    }

    private string Ziel(string? returnUrl, Aktivitaet a) => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : Tag(KalenderService.Zeitpunkt(a) is { } z ? DateOnly.FromDateTime(z) : null);
    private static string Tag(DateOnly? d) => d is { } t ? "/kalender?datum=" + t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "/kalender";

    private IActionResult Weiter(string? returnUrl, DateOnly? datum)
    {
        var url = !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : Tag(datum);
        return Dialog ? Json(new { url }) : LocalRedirect(url);
    }

}
