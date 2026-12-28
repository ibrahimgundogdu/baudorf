using System.Globalization;
using System.Linq.Expressions;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Arbeitsbereich Property Care: Tagesplan, Objekte, Besuche, Hinweise und geschützte Dateien.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care")]
public class CareController(PcDbContext db, BerichtService berichte, IDateiSpeicher speicher) : CrmController
{
    internal static Expression<Func<Bericht, CareBerichtZeile>> AlsZeile(PcDbContext db) => b => new CareBerichtZeile(
        b.Id, b.Nummer, b.ObjektId, b.Objekt.Bezeichnung, b.Objekt.Ort, b.Beginn, b.Veroeffentlicht,
        b.PruefPunkte.Count(p => p.Geprueft), b.PruefPunkte.Count, b.Fotos.Count,
        b.Fotos.OrderBy(f => f.Reihenfolge).Select(f => (int?)f.Id).FirstOrDefault(),
        db.Hinweise.Count(h => h.BerichtId == b.Id), db.Hinweise.Count(h => h.BerichtId == b.Id && h.Status == HinweisStatus.Freigegeben));

    private async Task<List<CareBesuch>> BesucheAsync(DateTime vonUtc, DateTime bisUtc, int max) =>
        (await db.Besuche.AsNoTracking()
            .Where(b => b.Objekt.Aktiv && b.GeplantAm >= vonUtc && b.GeplantAm < bisUtc && !db.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht))
            .OrderBy(b => b.GeplantAm).Take(max)
            .Select(b => new
            {
                b.Id, b.ObjektId, b.Objekt.Bezeichnung, b.Objekt.Ort, b.Objekt.Adresse, b.GeplantAm, b.Durch, b.Aufgaben, b.KundenWunsch,
                Bild = b.Objekt.TitelbildPfad != null,
                Kunde = b.Objekt.Zugaenge.OrderBy(z => z.Rolle).Select(z => z.Name).FirstOrDefault(),
                Bericht = db.Berichte.Where(r => r.BesuchId == b.Id).Select(r => (int?)r.Id).FirstOrDefault(),
            }).ToListAsync())
        .Select(b => new CareBesuch(b.Id, b.ObjektId, b.Bezeichnung, $"{b.Adresse}, {b.Ort}", Ortszeit.Lokal(b.GeplantAm), b.Durch,
            BerichtService.Zeilen(b.Aufgaben), b.KundenWunsch, b.Kunde, b.Bild ? $"/care/titelbild/{b.ObjektId}" : null, b.Bericht)).ToList();

    [HttpGet("")]
    public async Task<IActionResult> Heute()
    {
        var heute = Zeit.Jetzt.Date;
        DateTime von = Ortszeit.Utc(heute), bis = Ortszeit.Utc(heute.AddDays(1));
        var besuche = await BesucheAsync(von, bis, 20);
        var begonnen = besuche.Where(b => b.BerichtId is not null).Select(b => b.BerichtId!.Value).ToList();
        return View(new CareHeuteVm
        {
            Heute = heute, Besuche = besuche, Demnaechst = await BesucheAsync(bis, Ortszeit.Utc(heute.AddDays(15)), 6),
            Entwuerfe = await db.Berichte.AsNoTracking().Where(b => !b.Veroeffentlicht && !begonnen.Contains(b.Id))
                .OrderByDescending(b => b.Beginn).Take(20).Select(AlsZeile(db)).ToListAsync(),
            Objekte = await db.Objekte.CountAsync(o => o.Aktiv),
        });
    }

    [HttpGet("mehr")]
    public IActionResult Mehr() => View();

    // ------------------------------------------------------------------ Objekte

    [HttpGet("objekte")]
    public async Task<IActionResult> Objekte()
    {
        var jetzt = DateTime.UtcNow.Date;
        var liste = await db.Objekte.AsNoTracking().OrderByDescending(o => o.Aktiv).ThenBy(o => o.Ort).ThenBy(o => o.Id)
            .Select(o => new
            {
                o.Id, o.Bezeichnung, o.Adresse, o.Ort, Bild = o.TitelbildPfad != null, o.Aktiv, Zugaenge = o.Zugaenge.Count,
                Naechster = o.Besuche.Where(b => b.GeplantAm >= jetzt && !db.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht)).Min(b => (DateTime?)b.GeplantAm),
                Letzter = o.Berichte.Where(b => b.Veroeffentlicht).Max(b => (DateTime?)b.Beginn),
            }).ToListAsync();
        return View(liste.Select(o => new CareObjektZeile(o.Id, o.Bezeichnung, o.Adresse, o.Ort, o.Bild ? $"/care/titelbild/{o.Id}" : null, o.Aktiv,
            o.Naechster is DateTime n ? Ortszeit.Lokal(n) : null, o.Letzter is DateTime l ? Ortszeit.Lokal(l) : null, o.Zugaenge)).ToList());
    }

    [HttpGet("objekte/{id:int}")]
    public async Task<IActionResult> Objekt(int id)
    {
        var o = await db.Objekte.AsNoTracking().Include(x => x.Zugaenge).FirstOrDefaultAsync(x => x.Id == id);
        if (o is null) return NotFound();
        var ab = Ortszeit.Utc(Zeit.Jetzt.Date);
        return View(new CareObjektVm
        {
            Objekt = o,
            Dokumente = await db.Dokumente.CountAsync(d => d.ObjektId == id), Schluessel = await db.SchluesselSaetze.CountAsync(s => s.ObjektId == id),
            Wartungen = await db.Wartungen.CountAsync(w => w.ObjektId == id && w.Status != WartungsStatus.Erledigt),
            Besuche = await db.Besuche.AsNoTracking().Where(b => b.ObjektId == id && b.GeplantAm >= ab && !db.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht))
                .OrderBy(b => b.GeplantAm).Take(30).ToListAsync(),
            Berichte = await db.Berichte.AsNoTracking().Where(b => b.ObjektId == id).OrderByDescending(b => b.Nummer).Take(20).Select(AlsZeile(db)).ToListAsync(),
        });
    }

    [HttpGet("objekte/neu")]
    public IActionResult ObjektNeu() => View("ObjektFormular", new CareObjektForm());

    [HttpGet("objekte/{id:int}/bearbeiten")]
    public async Task<IActionResult> ObjektBearbeiten(int id)
    {
        var o = await db.Objekte.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return o is null ? NotFound() : View("ObjektFormular", new CareObjektForm
        {
            Id = o.Id, Bezeichnung = o.Bezeichnung, Adresse = o.Adresse, Ort = o.Ort, Leistung = o.Leistung, Mandat = o.Mandat,
            Kontrollrhythmus = o.Kontrollrhythmus, Aktiv = o.Aktiv,
        });
    }

    [HttpPost("objekte/neu"), HttpPost("objekte/{id:int}/bearbeiten")]
    public async Task<IActionResult> ObjektSpeichern(int? id, CareObjektForm f)
    {
        f.Id = id ?? 0;
        if (!ModelState.IsValid) return View("ObjektFormular", f);
        var o = id is null ? new Objekt() : await db.Objekte.FirstOrDefaultAsync(x => x.Id == id);
        if (o is null) return NotFound();
        if (id is null) db.Objekte.Add(o);
        o.Bezeichnung = f.Bezeichnung.Trim();
        o.Adresse = f.Adresse.Trim();
        o.Ort = f.Ort.Trim();
        o.Leistung = f.Leistung ?? "";
        o.Mandat = f.Mandat;
        o.Kontrollrhythmus = Leer(f.Kontrollrhythmus);
        o.Aktiv = id is null || f.Aktiv;
        await db.SaveChangesAsync();
        Hinweis("Objekt gespeichert.");
        return LocalRedirect($"/care/objekte/{o.Id}");
    }

    [HttpPost("objekte/{id:int}/titelbild"), RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> Titelbild(int id, IFormFile? datei, CancellationToken ct)
    {
        try { await berichte.TitelbildAsync(id, datei, ct); }
        catch (CareEingabeException e) { return BadRequest(e.Message); }
        return Json(new { ok = true });
    }

    // ------------------------------------------------------------------ Besuche

    [HttpPost("objekte/{id:int}/besuche")]
    public async Task<IActionResult> BesuchPlanen(int id, string? datum, string? uhrzeit, string? aufgaben, string? durch)
    {
        if (!await db.Objekte.AnyAsync(o => o.Id == id && o.Aktiv)) return NotFound();
        if (!DateTime.TryParseExact($"{datum} {uhrzeit}", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var am) || am.Date < Zeit.Jetzt.Date)
            Fehler("Bitte Datum und Uhrzeit wählen (ab heute).");
        else
        {
            var text = string.Join('\n', BerichtService.Zeilen(aufgaben));
            var wer = Leer(durch) ?? Ich;
            db.Besuche.Add(new Besuch { ObjektId = id, GeplantAm = Ortszeit.Utc(am), Durch = wer[..Math.Min(wer.Length, 120)], Aufgaben = text[..Math.Min(text.Length, 2000)] });
            await db.SaveChangesAsync();
            Hinweis(TF("Besuch am {0:dd.MM.yyyy} um {0:HH:mm} Uhr geplant.", am));
        }
        return LocalRedirect($"/care/objekte/{id}");
    }

    [HttpPost("besuche/{id:int}/loeschen")]
    public async Task<IActionResult> BesuchLoeschen(int id)
    {
        var b = await db.Besuche.FirstOrDefaultAsync(x => x.Id == id);
        if (b is null) return NotFound();
        if (await db.Berichte.AnyAsync(r => r.BesuchId == id)) Fehler("Zu diesem Besuch gibt es schon einen Bericht.");
        else
        {
            db.Besuche.Remove(b);
            await db.SaveChangesAsync();
            Hinweis("Besuch gelöscht.");
        }
        return LocalRedirect($"/care/objekte/{b.ObjektId}");
    }

    [HttpPost("besuche/{id:int}/starten")]
    public async Task<IActionResult> BesuchStarten(int id) =>
        await berichte.StartenAsync(id, Ich) is int b ? LocalRedirect($"/care/berichte/{b}") : NotFound();

    // ------------------------------------------------------------------ Hinweise (Antworten der Kunden)

    [HttpGet("hinweise")]
    public async Task<IActionResult> Hinweise(string? filter)
    {
        var alle = db.Hinweise.AsNoTracking().Where(h => h.Veroeffentlicht);
        var beantwortet = alle.Where(h => h.Status == HinweisStatus.Freigegeben || h.Status == HinweisStatus.Rueckfrage);
        filter = filter is "beantwortet" or "erledigt" ? filter : "offen";
        var liste = filter switch
        {
            "beantwortet" => beantwortet.OrderByDescending(h => h.EntschiedenAm),
            "erledigt" => alle.Where(h => h.Status == HinweisStatus.Erledigt || h.Status == HinweisStatus.Abgelehnt).OrderByDescending(h => h.EntschiedenAm),
            _ => alle.Where(h => h.Status == HinweisStatus.Offen).OrderByDescending(h => h.ErstelltAm),
        };
        return View(new CareHinweiseVm
        {
            Filter = filter, Offen = await alle.CountAsync(h => h.Status == HinweisStatus.Offen), Beantwortet = await beantwortet.CountAsync(),
            Zeilen = (await liste.Take(200).Select(h => new CareHinweisZeile(h.Id, h.Titel, h.Text, h.Art == HinweisArt.Empfehlung, h.Status,
                h.Objekt.Bezeichnung + ", " + h.Objekt.Ort, h.ErstelltAm, h.AngebotBetrag, h.Rueckfrage, h.EntschiedenVon, h.EntschiedenAm, h.BerichtId)).ToListAsync())
        });
    }

    [HttpPost("hinweise/{id:int}/erledigt")]
    public async Task<IActionResult> HinweisErledigt(int id, string? returnUrl)
    {
        var h = await db.Hinweise.FirstOrDefaultAsync(x => x.Id == id && x.Veroeffentlicht);
        if (h is null) return NotFound();
        h.Status = HinweisStatus.Erledigt;
        h.EntschiedenAm ??= DateTime.UtcNow;
        await db.SaveChangesAsync();
        Hinweis("Hinweis als erledigt markiert.");
        return Zurueck(returnUrl, "/care/hinweise");
    }

    // ------------------------------------------------------------------ Dateien (privater Speicher)

    [HttpGet("foto/{id:int}")]
    public async Task<IActionResult> Foto(int id) => await SendenAsync(await db.Fotos.Where(f => f.Id == id).Select(f => f.VorschauPfad ?? f.Pfad).FirstOrDefaultAsync());

    [HttpGet("video/{id:int}")]
    public async Task<IActionResult> Video(int id) => await SendenAsync(await db.Fotos.Where(f => f.Id == id && f.Video).Select(f => f.Pfad).FirstOrDefaultAsync());

    [HttpGet("titelbild/{id:int}")]
    public async Task<IActionResult> TitelbildAnzeigen(int id) => await SendenAsync(await db.Objekte.Where(o => o.Id == id).Select(o => o.TitelbildPfad).FirstOrDefaultAsync());

    private async Task<IActionResult> SendenAsync(string? pfad)
    {
        var datei = pfad is null ? null : await (pfad.EndsWith(".mp4") ? speicher.OeffnenSuchbarAsync(pfad, HttpContext.RequestAborted) : speicher.OeffnenAsync(pfad, HttpContext.RequestAborted));
        if (datei is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=3600";
        return File(datei.Inhalt, datei.ContentType, enableRangeProcessing: datei.Inhalt.CanSeek);
    }
}
