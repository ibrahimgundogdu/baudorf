using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Protokollierung;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Notizen, Aufgaben und Termine. Anlegen dürfen alle CRM-Rollen. Dazu die Liste aller Aktivitäten nach Tagen.</summary>
public class AktivitaetenController(CrmDbContext db, KalenderService kalender, ChronikService chronik) : CrmController
{
    private bool Teil => Request.Headers.XRequestedWith == "fetch";

    [HttpGet("/aktivitaeten")]
    public async Task<IActionResult> Liste(string? art, string? person, string? zeitraum, DateOnly? von, DateOnly? bis, string? q, int seite = 1)
    {
        art = ChronikArten.Reiter.Any(r => r.Wert == art) ? art! : "";
        q = Leer(q) is { } s ? s.Length > 100 ? s[..100] : s : null;
        person = Leer(person);
        seite = Math.Clamp(seite, 1, 1000);
        var heute = Zeit.Heute;
        zeitraum = zeitraum is "heute" or "gestern" or "woche" or "monat" ? zeitraum : "";
        if (zeitraum != "")
            (von, bis) = zeitraum switch
            {
                "heute" => (heute, heute),
                "gestern" => (heute.AddDays(-1), heute.AddDays(-1)),
                "woche" => (heute.AddDays(-6), heute),
                _ => (new DateOnly(heute.Year, heute.Month, 1), heute),
            };
        if (von > bis) (von, bis) = (bis, von);

        var (zeilen, mehr) = await chronik.LadenAsync(new(art, person, von, bis, q), seite, User);
        return View(new ChronikVm
        {
            Art = art, Person = person, Zeitraum = zeitraum, Von = von, Bis = bis, Q = q, Seite = seite, Mehr = mehr, Heute = heute,
            Zeilen = zeilen, Personen = await chronik.PersonenAsync(Ich, person),
        });
    }

    /// <summary>Ein Eintrag: neben der Liste (Skript) oder als eigene Seite (Handy, Link).</summary>
    [HttpGet("/aktivitaeten/eintrag/{schluessel}")]
    public async Task<IActionResult> Eintrag(string schluessel, string? returnUrl)
    {
        if (await chronik.EinerAsync(schluessel, User) is not { } z) return NotFound();
        var zurueck = !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/aktivitaeten";
        var vm = new ChronikEintragVm { Z = z, ReturnUrl = zurueck };

        if (z.Herkunft == "a")
        {
            vm.Aktivitaet = await db.Aktivitaeten.AsNoTracking().Include(a => a.Kategorie).Include(a => a.Objekt).ThenInclude(o => o!.Objektart)
                .Include(a => a.Kontakt).ThenInclude(k => k!.Kommunikation).FirstOrDefaultAsync(a => a.Id == z.Id);
            if (vm.Aktivitaet is null) return NotFound();
            vm.Telefon = TerminErinnerung.Telefon(vm.Aktivitaet.Kontakt);
            vm.DarfAendern = TerminService.DarfLoeschen(vm.Aktivitaet, User);
            if (z.KontaktId is { } kontaktId)
                vm.Zuletzt = (await chronik.LadenAsync(new("", null, null, null, null), 1, User, kontaktId, 4)).Zeilen.Where(x => x.Schluessel != z.Schluessel).Take(3).ToList();
        }
        else
        {
            var nr = z.EntitaetId!;
            var alle = await db.Protokoll.AsNoTracking().Where(p => p.Bereich == z.Bereich && p.Entitaet == z.Entitaet && p.EntitaetId == nr)
                .OrderByDescending(p => p.Id).Take(1000).ToListAsync();
            vm.Angelegt = alle.LastOrDefault(p => p.Vorgang == Vorgaenge.Angelegt);
            vm.Geloescht = alle.FirstOrDefault(p => p.Vorgang == Vorgaenge.Geloescht);
            if (z.Herkunft == "p")
            {
                vm.Protokoll = HerkunftViewComponent.Zusammenfassen(alle, z.Entitaet == "Bericht").FirstOrDefault(p => p.Id == z.Id)
                    ?? await db.Protokoll.AsNoTracking().FirstOrDefaultAsync(p => p.Id == z.Id);
                z.Aenderungen = vm.Protokoll?.Aenderungen ?? z.Aenderungen;
            }
            vm.Felder = ChronikService.Felder(z);
            if (vm.Geloescht is null) vm.Link = Datensaetze.Link(z.Bereich!, z.Entitaet!, nr);
        }
        return Teil ? PartialView("_Eintrag", vm) : View("Eintrag", vm);
    }

    // ------------------------------------------------ Notiz oder Telefonat festhalten

    [HttpGet("/aktivitaeten/notiz")]
    public async Task<IActionResult> Notiz(string? art, int? kontaktId, int? objektId, string? returnUrl) =>
        await NotizFormular(new() { Telefonat = art == ChronikArten.Telefonat, KontaktId = kontaktId, ObjektId = objektId, ReturnUrl = returnUrl });

    [HttpGet("/aktivitaeten/notiz/{id:int}")]
    public async Task<IActionResult> NotizBearbeiten(int id, string? returnUrl)
    {
        var a = await db.Aktivitaeten.AsNoTracking().Include(x => x.Kategorie).FirstOrDefaultAsync(x => x.Id == id && x.Typ == AktivitaetTypen.Notiz);
        if (a is null) return NotFound();
        if (!TerminService.DarfLoeschen(a, User)) return Forbid();
        return await NotizFormular(new() { Id = id, Telefonat = a.Kategorie?.Name == NotizForm.KategorieTelefonat, Text = ChronikService.NotizText(new() { Titel = a.Titel, Text = a.Beschreibung }), KontaktId = a.KontaktId, ObjektId = a.ObjektId, ReturnUrl = returnUrl });
    }

    [HttpPost("/aktivitaeten/notiz")]
    public async Task<IActionResult> NotizSpeichern(NotizForm f)
    {
        var text = Leer(f.Text);
        if (text is null) ModelState.AddModelError(nameof(f.Text), Sprache.T("Bitte einen Text eingeben."));
        else if (text.Length > 8000) ModelState.AddModelError(nameof(f.Text), Sprache.T("Der Text ist zu lang (höchstens 8.000 Zeichen)."));
        // Getippter Name ohne Auswahl aus der Liste: sonst ginge die Zuordnung still verloren
        if (Leer(f.KontaktName) is null) f.KontaktId = null;
        else if (f.KontaktId is null || !await db.Kontakte.AnyAsync(k => k.Id == f.KontaktId)) ModelState.AddModelError(nameof(f.KontaktId), Sprache.T("Bitte einen Kontakt aus der Liste wählen."));
        if (Leer(f.ObjektName) is null) f.ObjektId = null;
        else if (f.ObjektId is null || !await db.Objekte.AnyAsync(o => o.Id == f.ObjektId)) ModelState.AddModelError(nameof(f.ObjektId), Sprache.T("Bitte ein Objekt aus der Liste wählen."));
        var aufgabe = f.Id is null && f.MitAufgabe;
        if (aufgabe && Leer(f.Aufgabe) is null) ModelState.AddModelError(nameof(f.Aufgabe), Sprache.T("Bitte eingeben, was zu tun ist."));
        if (!ModelState.IsValid) return await NotizFormular(f, 422);

        Aktivitaet a;
        if (f.Id is { } id)
        {
            var vorhanden = await db.Aktivitaeten.Include(x => x.Kategorie).FirstOrDefaultAsync(x => x.Id == id && x.Typ == AktivitaetTypen.Notiz);
            if (vorhanden is null) return NotFound();
            if (!TerminService.DarfLoeschen(vorhanden, User)) return Forbid();
            a = vorhanden;
        }
        else db.Aktivitaeten.Add(a = new() { Typ = AktivitaetTypen.Notiz, Erledigt = true, ErstelltVon = Ich, ErstelltAm = Zeit.Jetzt });

        (a.Titel, a.Beschreibung) = f.Telefonat ? (NotizForm.KategorieTelefonat, text) : KalenderService.NotizTitel(text!); // wie in der App
        (a.KontaktId, a.ObjektId) = (f.KontaktId, f.ObjektId);
        // Andere Kategorien (zum Beispiel Mail) bleiben beim Bearbeiten stehen
        if (f.Telefonat) a.KategorieId = await db.Aktivitaetskategorien.Where(k => k.Name == NotizForm.KategorieTelefonat).Select(k => (int?)k.Id).FirstOrDefaultAsync();
        else if (a.Kategorie?.Name == NotizForm.KategorieTelefonat) a.KategorieId = null;

        if (aufgabe)
            db.Aktivitaeten.Add(new()
            {
                Typ = AktivitaetTypen.Aufgabe, Titel = Leer(f.Aufgabe)! is { Length: > 300 } t ? t[..300] : Leer(f.Aufgabe)!, KontaktId = f.KontaktId, ObjektId = f.ObjektId,
                FaelligAm = f.AufgabeAm?.ToDateTime(default), Zustaendig = Ich, ErstelltVon = Ich, ErstelltAm = Zeit.Jetzt,
            });
        if (f.Id is null && f.KontaktId is { } kontaktId && await db.Kontakte.FindAsync(kontaktId) is { } kontakt) kontakt.LetzterKontaktAm = Zeit.Heute;
        await db.SaveChangesAsync();

        Hinweis(f.Telefonat ? "Telefonat gespeichert." : "Notiz gespeichert.");
        var url = !string.IsNullOrEmpty(f.ReturnUrl) && Url.IsLocalUrl(f.ReturnUrl) ? f.ReturnUrl : "/aktivitaeten";
        return Teil ? Json(new { url }) : LocalRedirect(url);
    }

    private async Task<IActionResult> NotizFormular(NotizForm f, int status = 200)
    {
        if (f.KontaktId is { } k) f.KontaktName = await db.Kontakte.Where(x => x.Id == k).Select(x => x.Anzeigename).FirstOrDefaultAsync();
        if (f.ObjektId is { } o) f.ObjektName = (await db.Objekte.FindAsync(o))?.Anzeigename;
        Response.StatusCode = status;
        return Teil ? PartialView("_Notiz", f) : View("Notiz", f);
    }

    [HttpGet("/aufgaben")]
    public async Task<IActionResult> Index(string filter = "meine")
    {
        var ich = Ich;
        var heute = Zeit.Jetzt.Date;
        var basis = db.Aktivitaeten.AsNoTracking().Where(a => a.Typ == AktivitaetTypen.Aufgabe);
        var q = filter switch
        {
            "alle" => basis.Where(a => !a.Erledigt),
            "erledigt" => basis.Where(a => a.Erledigt),
            _ => basis.Where(a => !a.Erledigt && (a.Zustaendig == ich || a.Zustaendig == null))
        };
        var liste = await q.Include(a => a.Kontakt).Include(a => a.Objekt).Include(a => a.Kategorie)
            .OrderBy(a => a.FaelligAm == null).ThenBy(a => a.FaelligAm).ThenByDescending(a => a.ErstelltAm)
            .Take(filter == "erledigt" ? 100 : 500).ToListAsync();

        var gruppen = new List<(string, List<Aktivitaet>)>();
        if (filter == "erledigt")
        {
            gruppen.Add(("Erledigt", liste.OrderByDescending(a => a.FaelligAm ?? a.ErstelltAm).ToList()));
        }
        else
        {
            var ende = heute.AddDays(7);
            gruppen.Add(("Überfällig", liste.Where(a => a.FaelligAm < heute).ToList()));
            gruppen.Add(("Heute", liste.Where(a => a.FaelligAm >= heute && a.FaelligAm < heute.AddDays(1)).ToList()));
            gruppen.Add(("Nächste 7 Tage", liste.Where(a => a.FaelligAm >= heute.AddDays(1) && a.FaelligAm < ende).ToList()));
            gruppen.Add(("Später", liste.Where(a => a.FaelligAm >= ende).ToList()));
            gruppen.Add(("Ohne Termin", liste.Where(a => a.FaelligAm is null).ToList()));
        }

        return View(new AufgabenVm
        {
            Filter = filter,
            Gruppen = gruppen.Where(g => g.Item2.Count > 0).ToList(),
            Meine = await basis.CountAsync(a => !a.Erledigt && (a.Zustaendig == ich || a.Zustaendig == null)),
            Alle = await basis.CountAsync(a => !a.Erledigt),
            Kategorien = await db.Aktivitaetskategorien.Where(k => k.Aktiv).OrderBy(k => k.Sortierung).ToListAsync()
        });
    }

    [HttpPost("/aktivitaeten/neu")]
    public async Task<IActionResult> Neu(string typ, string? titel, string? beschreibung, int? kontaktId, int? objektId, int? dealId,
        DateOnly? faelligAm, TimeOnly? uhrzeit, int? kategorieId, string? zustaendig, TimeOnly? uhrzeitBis, int? erinnerung, string? returnUrl)
    {
        typ = typ is AktivitaetTypen.Aufgabe or AktivitaetTypen.Termin ? typ : AktivitaetTypen.Notiz;
        titel = Leer(titel);
        beschreibung = Leer(beschreibung);
        if (titel is null && beschreibung is null)
        {
            Fehler(typ == AktivitaetTypen.Notiz ? "Die Notiz ist leer." : "Bitte einen Titel eingeben.");
            return Zurueck(returnUrl, "/aufgaben");
        }
        if (typ == AktivitaetTypen.Termin && (faelligAm is null || (uhrzeitBis is not null && (uhrzeit is null || uhrzeitBis <= uhrzeit))))
        {
            Fehler(faelligAm is null ? "Bitte ein Datum wählen." : "Das Ende muss nach dem Beginn liegen.");
            return Zurueck(returnUrl, "/kalender");
        }
        if (titel is null) (titel, beschreibung) = KalenderService.NotizTitel(beschreibung!);
        if (kontaktId is not null && !await db.Kontakte.AnyAsync(k => k.Id == kontaktId)) kontaktId = null;
        if (objektId is not null && !await db.Objekte.AnyAsync(o => o.Id == objektId)) objektId = null;
        if (dealId is not null && !await db.Deals.AnyAsync(d => d.Id == dealId)) dealId = null;

        DateTime? faellig = faelligAm?.ToDateTime(uhrzeit ?? TimeOnly.MinValue);
        var a = new Aktivitaet
        {
            Typ = typ,
            Titel = titel.Length > 300 ? titel[..300] : titel,
            Beschreibung = beschreibung,
            KontaktId = kontaktId,
            ObjektId = objektId,
            DealId = dealId,
            KategorieId = kategorieId,
            FaelligAm = typ == AktivitaetTypen.Aufgabe ? faellig : null,
            Beginn = typ == AktivitaetTypen.Termin ? faellig : null,
            Ende = typ == AktivitaetTypen.Termin && uhrzeitBis is { } ende ? faelligAm!.Value.ToDateTime(ende) : null,
            Erledigt = typ == AktivitaetTypen.Notiz,
            Zustaendig = typ == AktivitaetTypen.Notiz ? null : Leer(zustaendig) ?? Ich,
            ErstelltVon = Ich,
            ErstelltAm = Zeit.Jetzt
        };
        if (typ == AktivitaetTypen.Termin && erinnerung is { } vorher) KalenderService.Erinnern(a, [vorher]);
        db.Aktivitaeten.Add(a);

        if (typ == AktivitaetTypen.Notiz && kontaktId is not null)
        {
            var k = await db.Kontakte.FindAsync(kontaktId);
            if (k is not null) k.LetzterKontaktAm = Zeit.Heute;
        }
        await db.SaveChangesAsync();
        if (a.Erinnerungen.Count > 0) await kalender.MerkenAsync(User);
        Hinweis(typ switch { AktivitaetTypen.Aufgabe => "Aufgabe angelegt.", AktivitaetTypen.Termin => "Termin angelegt.", _ => "Notiz gespeichert." });
        return Zurueck(returnUrl, "/aufgaben");
    }

    [HttpPost("/aktivitaeten/{id:int}/erledigt")]
    public async Task<IActionResult> Erledigt(int id, bool erledigt, string? returnUrl)
    {
        var a = await db.Aktivitaeten.FindAsync(id);
        if (a is null) return NotFound();
        a.Erledigt = erledigt;
        await db.SaveChangesAsync();
        if (Request.Headers.Accept.ToString().Contains("application/json")) return Json(new { ok = true, erledigt });
        return Zurueck(returnUrl, "/aufgaben");
    }

    /// <summary>Löschen: eigene Einträge, Admins alle.</summary>
    [HttpPost("/aktivitaeten/{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id, string? returnUrl)
    {
        var a = await db.Aktivitaeten.FindAsync(id);
        if (a is null) return NotFound();
        if (a.ErstelltVon != Ich && !User.IsInRole(CrmRollen.Admin)) return Forbid();
        db.Aktivitaeten.Remove(a);
        await db.SaveChangesAsync();
        Hinweis("Eintrag gelöscht.");
        return Zurueck(returnUrl, "/aufgaben");
    }
}
