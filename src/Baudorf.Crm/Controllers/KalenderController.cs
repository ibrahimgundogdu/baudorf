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
public class KalenderController(CrmDbContext db, KalenderService kalender, CareStatus care) : CrmController
{
    private const int MaxSerie = 105;   // zwei Jahre wöchentlich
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
        var vm = new TerminVm(a, TerminErinnerung.Telefon(a.Kontakt), Ziel(returnUrl, a), DarfLoeschen(a), await Folgende(a).CountAsync());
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
        var a = f.Id is { } id ? await db.Aktivitaeten.Include(x => x.Erinnerungen).FirstOrDefaultAsync(x => x.Id == id && x.Typ != AktivitaetTypen.Notiz) : null;
        if (f.Id is not null && a is null) return NotFound();
        f.Typ = a?.Typ ?? (f.Typ == AktivitaetTypen.Aufgabe ? AktivitaetTypen.Aufgabe : AktivitaetTypen.Termin);
        var termin = f.Typ == AktivitaetTypen.Termin;

        var kategorie = f.KategorieId is { } kid ? await db.Aktivitaetskategorien.FindAsync(kid) : null;
        var kontakt = f.KontaktId is { } k ? await db.Kontakte.AsNoTracking().Include(x => x.Firma).FirstOrDefaultAsync(x => x.Id == k) : null;
        var objekt = f.ObjektId is { } o ? await db.Objekte.AsNoTracking().FirstOrDefaultAsync(x => x.Id == o) : null;
        if (f.DealId is { } deal && !await db.Deals.AnyAsync(x => x.Id == deal)) f.DealId = null;

        void Falsch(string feld, string text) => ModelState.AddModelError(feld, Sprache.T(text));
        if (f.Datum is null && termin && ModelState.GetFieldValidationState(nameof(f.Datum)) != Microsoft.AspNetCore.Mvc.ModelBinding.ModelValidationState.Invalid)
            Falsch(nameof(f.Datum), "Bitte ein Datum wählen.");
        if (f.Datum is { Year: < 2000 or > 2100 }) Falsch(nameof(f.Datum), "Bitte das Datum prüfen.");
        if (f.Datum is null && f.Von is not null) Falsch(nameof(f.Datum), "Zur Uhrzeit fehlt das Datum.");
        if (!termin) f.Bis = null;
        if (f.Bis is not null && f.Von is null) Falsch(nameof(f.Von), "Zum Ende fehlt der Beginn.");
        else if (f.Bis <= f.Von) Falsch(nameof(f.Bis), "Das Ende muss nach dem Beginn liegen.");
        if (kontakt is null && Leer(f.KontaktName) is not null) Falsch(nameof(f.KontaktId), "Bitte den Kontakt aus der Liste wählen.");
        if (objekt is null && Leer(f.ObjektName) is not null) Falsch(nameof(f.ObjektId), "Bitte das Objekt aus der Liste wählen.");

        var titel = Leer(f.Titel);
        if (titel is null && termin && kategorie is not null) titel = kategorie.Name + ((objekt?.Anzeigename ?? kontakt?.Anzeigename) is { } bezug ? ": " + bezug : "");
        if (titel is null) Falsch(nameof(f.Titel), "Bitte einen Titel eingeben.");

        var minuten = f.Erinnerungen.ToHashSet();
        if (f.EigeneZahl is { } zahl)
        {
            var gesamt = zahl * (long)(f.EigeneEinheit is 1 or 60 ? f.EigeneEinheit : 1440);
            if (gesamt is < 0 or > KalenderService.MaxMinuten) Falsch(nameof(f.EigeneZahl), "Eine Erinnerung ist höchstens 90 Tage vorher möglich.");
            else minuten.Add((int)gesamt);
        }
        if (minuten.Count > 0 && f.Datum is null) Falsch(nameof(f.Erinnerungen), "Für eine Erinnerung fehlt das Datum.");

        var tage = new List<DateOnly>();
        if (f.Datum is { } start)
        {
            tage.Add(start);
            if (a is null && Leer(f.Wiederholung) is { } art)
            {
                Func<int, DateOnly>? schritt = art switch
                {
                    "woche" => i => start.AddDays(7 * i), "woche2" => i => start.AddDays(14 * i),
                    "monat" => start.AddMonths, "jahr" => start.AddYears, _ => null
                };
                if (schritt is null) Falsch(nameof(f.Wiederholung), "Bitte die Wiederholung wählen.");
                else if (f.WiederholungBis is not { } ende || ende <= start) Falsch(nameof(f.WiederholungBis), "Bitte angeben, bis wann wiederholt wird.");
                else if (ende > start.AddYears(art == "jahr" ? 10 : 2)) Falsch(nameof(f.WiederholungBis), art == "jahr" ? "Jährliche Termine sind höchstens 10 Jahre im Voraus möglich." : "Wiederholungen sind höchstens 2 Jahre im Voraus möglich.");
                else for (var i = 1; i < MaxSerie && schritt(i) <= ende; i++) tage.Add(schritt(i));
            }
        }
        if (!ModelState.IsValid) { f.Erinnerungen = [.. minuten]; return await Formular(f, 422); }

        var ort = Leer(f.Ort);
        var neu = a is null;
        Guid? serie = tage.Count > 1 ? Guid.NewGuid() : null;
        foreach (var tag in tage.Count > 0 ? tage.Select(t => (DateOnly?)t) : [null])
        {
            var ziel = a ?? new Aktivitaet { Typ = f.Typ, ErstelltVon = Ich, ErstelltAm = Zeit.Jetzt, SerieId = serie };
            ziel.Titel = Kurz(titel!, 300)!;
            ziel.KategorieId = kategorie?.Id;
            ziel.Beschreibung = Leer(f.Beschreibung);
            ziel.KontaktId = kontakt?.Id;
            ziel.ObjektId = objekt?.Id;
            ziel.DealId = f.DealId;
            ziel.Ort = Kurz(ort, 200);
            ziel.Zustaendig = Kurz(Leer(f.Zustaendig), 100);
            var beginn = tag?.ToDateTime(f.Von ?? default);
            if (termin) (ziel.Beginn, ziel.Ende) = (beginn, f.Bis is { } b ? tag!.Value.ToDateTime(b) : null);
            else ziel.FaelligAm = beginn;
            KalenderService.Erinnern(ziel, minuten);
            if (neu) db.Aktivitaeten.Add(ziel);
        }
        await db.SaveChangesAsync();
        await kalender.MerkenAsync(User);
        TempData["Hinweis"] = serie is not null ? Sprache.TF("{0} Termine angelegt.", tage.Count)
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
        if (a.Typ == AktivitaetTypen.Termin)
        {
            a.Ende = zeit is not null && a.Ende is { } ende && a.Beginn is { } beginn && ende > beginn ? neu + (ende - beginn) : null;
            a.Beginn = neu;
        }
        else a.FaelligAm = neu;
        KalenderService.Erinnern(a);
        await db.SaveChangesAsync();
        TempData["Hinweis"] = Sprache.TF("Verschoben: {0}", CareFmt.Tag(neu) + (zeit is null ? "" : ", " + CareFmt.UhrText(neu)));
        return Json(new { ok = true });
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id, bool folgende, string? returnUrl)
    {
        var a = await db.Aktivitaeten.FirstOrDefaultAsync(x => x.Id == id && x.Typ != AktivitaetTypen.Notiz);
        if (a is null) return NotFound();
        if (!DarfLoeschen(a)) return Forbid();
        var zeit = KalenderService.Zeitpunkt(a);
        if (folgende && a.SerieId is not null) db.Aktivitaeten.RemoveRange(await Folgende(a).ToListAsync());
        db.Aktivitaeten.Remove(a);
        await db.SaveChangesAsync();
        Hinweis(folgende ? "Termine gelöscht." : a.Typ == AktivitaetTypen.Termin ? "Termin gelöscht." : "Aufgabe gelöscht.");
        return Weiter(returnUrl, zeit is { } z ? DateOnly.FromDateTime(z) : null);
    }

    private bool DarfLoeschen(Aktivitaet a) => a.ErstelltVon == Ich || User.IsInRole(CrmRollen.Admin);

    /// <summary>Spätere Einträge derselben Serie, ohne den Eintrag selbst.</summary>
    private IQueryable<Aktivitaet> Folgende(Aktivitaet a)
    {
        var (serie, zeit, id) = (a.SerieId, KalenderService.Zeitpunkt(a), a.Id);
        return db.Aktivitaeten.Where(x => serie != null && x.SerieId == serie && x.Id != id && (x.Beginn ?? x.FaelligAm) > zeit);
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

    private static string? Kurz(string? s, int max) => s is { } t && t.Length > max ? t[..max] : s;
}
