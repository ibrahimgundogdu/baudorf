using System.Globalization;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>Schlüssel der Objekte: wo sie sind und wer wann Zutritt hatte. Beides sieht der Kunde im Kundenbereich.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/schluessel")]
public class CareSchluesselController(PcDbContext db) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int? objekt)
    {
        var objekte = await db.WahlAsync();
        if (!objekte.Any(o => o.Id == objekt)) objekt = null;
        return View(new CareSchluesselVm
        {
            Objekte = objekte, Objekt = objekt,
            Saetze = await db.SchluesselSaetze.AsNoTracking().Include(s => s.Objekt).Where(s => objekt == null || s.ObjektId == objekt)
                .OrderBy(s => s.Objekt.Ort).ThenBy(s => s.ObjektId).ThenBy(s => s.Reihenfolge).ThenBy(s => s.Id).ToListAsync(),
            Protokoll = await db.Schluessel.AsNoTracking().Include(s => s.Objekt).Where(s => objekt == null || s.ObjektId == objekt)
                .OrderByDescending(s => s.Zeitpunkt).ThenByDescending(s => s.Id).Take(100).ToListAsync(),
        });
    }

    [HttpGet("neu")]
    public async Task<IActionResult> Neu(int? objekt) => View("Formular", new CareSchluesselForm { ObjektId = objekt ?? 0, Objekte = await db.WahlAsync() });

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var s = await db.SchluesselSaetze.AsNoTracking().Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        return s is null ? NotFound() : View("Formular", new CareSchluesselForm { Id = id, ObjektId = s.ObjektId, Bezeichnung = s.Bezeichnung, Anzahl = s.Anzahl, Ort = s.Ort, Satz = s });
    }

    [HttpPost("neu"), HttpPost("{id:int}")]
    public async Task<IActionResult> Speichern(int? id, CareSchluesselForm f)
    {
        var s = id is null ? null : await db.SchluesselSaetze.Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        if (id is not null && s is null) return NotFound();
        if (id is null && !await db.Objekte.AnyAsync(o => o.Id == f.ObjektId)) ModelState.AddModelError(nameof(f.ObjektId), Sprache.T("Bitte ein Objekt wählen."));
        if (!ModelState.IsValid)
        {
            f.Id = id ?? 0; f.Satz = s; f.Objekte = await db.WahlAsync();
            return View("Formular", f);
        }
        if (s is null)
        {
            s = new SchluesselSatz { ObjektId = f.ObjektId, Reihenfolge = 1 + (await db.SchluesselSaetze.Where(x => x.ObjektId == f.ObjektId).MaxAsync(x => (int?)x.Reihenfolge) ?? -1) };
            db.SchluesselSaetze.Add(s);
        }
        (s.Bezeichnung, s.Anzahl, s.Ort) = (f.Bezeichnung.Trim(), f.Anzahl.Trim(), f.Ort.Trim());
        await db.SaveChangesAsync();
        Hinweis("Schlüssel gespeichert.");
        return LocalRedirect($"/care/schluessel?objekt={s.ObjektId}");
    }

    /// <summary>Schlüssel wechselt die Hand: Bestand und Zutrittsprotokoll ändern sich zusammen.</summary>
    [HttpPost("{id:int}/bewegung")]
    public async Task<IActionResult> Bewegung(int id, string art, string? person, string? anlass, string? ort, DateOnly? bis, string? datum, string? uhrzeit)
    {
        var s = await db.SchluesselSaetze.FirstOrDefaultAsync(x => x.Id == id);
        if (s is null) return NotFound();
        (person, anlass, ort) = (CareDokumente.Kuerzen(person, 120), CareDokumente.Kuerzen(anlass, 160), CareDokumente.Kuerzen(ort, 200));
        if (Zeitpunkt(datum, uhrzeit) is not { } am) { Fehler("Bitte Datum und Uhrzeit angeben (nicht in der Zukunft)."); return LocalRedirect($"/care/schluessel/{id}"); }
        var war = s.Status;
        string standard;
        switch (art)
        {
            case "ausgeben" when war == SchluesselStatus.Verwahrt:
                if (person is null) { Fehler("Bitte angeben, wer den Schlüssel bekommt."); return LocalRedirect($"/care/schluessel/{id}"); }
                if (bis < DateOnly.FromDateTime(am)) { Fehler("Die Rückgabe liegt vor der Ausgabe."); return LocalRedirect($"/care/schluessel/{id}"); }
                (s.Status, s.RueckgabeBis, standard) = (SchluesselStatus.Ausgegeben, bis, "Ausgabe");
                var zusatz = bis is { } b ? $", Rückgabe bis {b:dd.MM.yyyy}" : "";
                s.Ort = $"Ausgegeben an {person}{zusatz}";
                break;
            case "zurueck" when war != SchluesselStatus.Verwahrt:
                if (ort is null) { Fehler("Bitte angeben, wo der Schlüssel jetzt liegt."); return LocalRedirect($"/care/schluessel/{id}"); }
                (s.Status, s.RueckgabeBis, s.Ort, standard) = (SchluesselStatus.Verwahrt, null, ort, war == SchluesselStatus.BeimEigentuemer ? "Übernahme" : "Rückgabe");
                break;
            case "kunde" when war != SchluesselStatus.BeimEigentuemer:
                if (person is null) { Fehler("Bitte angeben, wer den Schlüssel bekommt."); return LocalRedirect($"/care/schluessel/{id}"); }
                (s.Status, s.RueckgabeBis, s.Ort, standard) = (SchluesselStatus.BeimEigentuemer, null, $"Übergeben an {person}", "Übergabe");
                break;
            default:
                Fehler("Der Schlüssel wurde inzwischen schon geändert.");
                return LocalRedirect($"/care/schluessel/{id}");
        }
        s.ErinnertFuer = null;
        Eintragen(s.ObjektId, am, person, anlass is null ? standard : CareDokumente.Kuerzen($"{standard}: {anlass}", 160)!, s.Bezeichnung);
        await db.SaveChangesAsync();
        Hinweis("Eingetragen. Der Kunde sieht es im Kundenbereich.");
        return LocalRedirect($"/care/schluessel?objekt={s.ObjektId}");
    }

    /// <summary>Zutritt ohne Schlüsselübergabe, zum Beispiel ein begleiteter Handwerkertermin.</summary>
    [HttpPost("zutritt")]
    public async Task<IActionResult> Zutritt(int objektId, string? person, string? anlass, string? datum, string? uhrzeit)
    {
        (person, anlass) = (CareDokumente.Kuerzen(person, 120), CareDokumente.Kuerzen(anlass, 160));
        if (!await db.Objekte.AnyAsync(o => o.Id == objektId)) Fehler("Bitte ein Objekt wählen.");
        else if (person is null || anlass is null) Fehler("Bitte Person und Anlass angeben.");
        else if (Zeitpunkt(datum, uhrzeit) is not { } am) Fehler("Bitte Datum und Uhrzeit angeben (nicht in der Zukunft).");
        else
        {
            Eintragen(objektId, am, person, anlass, null);
            await db.SaveChangesAsync();
            Hinweis("Eingetragen. Der Kunde sieht es im Kundenbereich.");
        }
        return LocalRedirect($"/care/schluessel?objekt={objektId}");
    }

    [HttpPost("protokoll/{id:int}/loeschen")]
    public async Task<IActionResult> EintragLoeschen(int id)
    {
        var e = await db.Schluessel.FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        db.Schluessel.Remove(e);
        await db.SaveChangesAsync();
        Hinweis("Eintrag gelöscht.");
        return LocalRedirect($"/care/schluessel?objekt={e.ObjektId}");
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        var s = await db.SchluesselSaetze.FirstOrDefaultAsync(x => x.Id == id);
        if (s is null) return NotFound();
        db.SchluesselSaetze.Remove(s);
        await db.SaveChangesAsync();
        Hinweis("Schlüssel gelöscht. Das Zutrittsprotokoll bleibt erhalten.");
        return LocalRedirect($"/care/schluessel?objekt={s.ObjektId}");
    }

    private void Eintragen(int objektId, DateTime lokal, string? person, string anlass, string? schluessel) =>
        db.Schluessel.Add(new SchluesselEintrag
        {
            ObjektId = objektId, Zeitpunkt = Ortszeit.Utc(lokal), Person = person, Anlass = anlass, SchluesselName = schluessel,
            Text = CareDokumente.Kuerzen(person is null ? anlass : $"{anlass}: {person}", 300)!,
        });

    private static DateTime? Zeitpunkt(string? datum, string? uhrzeit) =>
        DateTime.TryParseExact($"{datum} {uhrzeit}", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var am)
            && am <= Zeit.Jetzt.AddMinutes(5) && am.Year >= 2000 ? am : null;
}
