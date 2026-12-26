using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Notizen, Aufgaben und Termine — dürfen alle CRM-Rollen anlegen.</summary>
public class AktivitaetenController(CrmDbContext db, KalenderService kalender) : CrmController
{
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
        // Notizen ohne Titel: erste Zeile als Titel
        if (titel is null)
        {
            var ersteZeile = beschreibung!.Split('\n')[0].Trim();
            titel = ersteZeile.Length > 120 ? ersteZeile[..117] + "…" : ersteZeile;
            if (ersteZeile == beschreibung.Trim()) beschreibung = null;
        }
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
