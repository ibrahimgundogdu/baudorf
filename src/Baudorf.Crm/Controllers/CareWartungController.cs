using Baudorf.Crm.Services.Protokollierung;
using System.Globalization;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Wartung: Anlagen mit Intervall und einzelne Termine. An Fälliges erinnert <see cref="CareErinnerung"/> per E-Mail.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/wartung")]
public class CareWartungController(PcDbContext db, CareDokumente dokumente) : CrmController
{
    public static readonly string[] Arten = ["heizung", "wasser", "rauch", "kamin", "garten", "haus"];
    public static readonly int[] Monate = [1, 3, 6, 12, 24, 36, 60];

    [HttpGet("")]
    public async Task<IActionResult> Index(int? objekt)
    {
        var objekte = await db.WahlAsync();
        if (!objekte.Any(o => o.Id == objekt)) objekt = null;
        var termine = db.Wartungen.AsNoTracking().Include(w => w.Objekt).Include(w => w.Dokument).Where(w => objekt == null ? w.Objekt.Aktiv : w.ObjektId == objekt);
        return View(new CareWartungVm
        {
            Objekte = objekte, Objekt = objekt,
            Anstehend = await termine.Where(w => w.Status != WartungsStatus.Erledigt).OrderBy(w => w.Datum).ToListAsync(),
            Erledigt = await termine.Where(w => w.Status == WartungsStatus.Erledigt).OrderByDescending(w => w.Datum).Take(20).ToListAsync(),
            Anlagen = await db.Anlagen.AsNoTracking().Include(a => a.Objekt).Where(a => objekt == null ? a.Objekt.Aktiv : a.ObjektId == objekt)
                .OrderBy(a => a.Objekt.Ort).ThenBy(a => a.ObjektId).ThenBy(a => a.Reihenfolge).ThenBy(a => a.Id).ToListAsync(),
        });
    }

    // ------------------------------------------------------------------ Termine

    private async Task<IActionResult> TerminFormular(CareTerminForm f)
    {
        f.Objekte = await db.WahlAsync();
        f.Anlagen = await db.Anlagen.AsNoTracking().Where(a => f.Id == 0 || a.ObjektId == f.ObjektId).OrderBy(a => a.ObjektId).ThenBy(a => a.Reihenfolge).ToListAsync();
        if (f.Id != 0) f.Termin = await db.Wartungen.AsNoTracking().Include(w => w.Objekt).Include(w => w.Dokument).FirstOrDefaultAsync(w => w.Id == f.Id);
        return View("Termin", f);
    }

    [HttpGet("termin/neu")]
    public async Task<IActionResult> TerminNeu(int? objekt, int? anlage)
    {
        var a = anlage is null ? null : await db.Anlagen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == anlage);
        return await TerminFormular(new CareTerminForm
        {
            ObjektId = a?.ObjektId ?? objekt ?? 0, AnlageId = a?.Id, Titel = a is null ? "" : $"{a.Name}: Wartung", Uhrzeit = "09:00",
            Datum = a?.NaechsteAm is { } d && d >= DateOnly.FromDateTime(Zeit.Jetzt) ? d.ToString("yyyy-MM-dd") : null,
        });
    }

    [HttpGet("termin/{id:int}")]
    public async Task<IActionResult> Termin(int id)
    {
        var w = await db.Wartungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (w is null) return NotFound();
        var am = Ortszeit.Lokal(w.Datum);
        return await TerminFormular(new CareTerminForm
        {
            Id = id, ObjektId = w.ObjektId, AnlageId = w.AnlageId, Titel = w.Titel, Status = w.Status, Text = w.Text, Notiz = w.Notiz,
            Datum = am.ToString("yyyy-MM-dd"), Uhrzeit = am.ToString("HH:mm"),
        });
    }

    [HttpPost("termin/neu"), HttpPost("termin/{id:int}")]
    public async Task<IActionResult> TerminSpeichern(int? id, CareTerminForm f)
    {
        f.Id = id ?? 0;
        var w = id is null ? null : await db.Wartungen.FirstOrDefaultAsync(x => x.Id == id);
        if (id is not null && w is null) return NotFound();
        if (w is not null) f.ObjektId = w.ObjektId;
        else if (!await db.Objekte.AnyAsync(o => o.Id == f.ObjektId && o.Aktiv)) ModelState.AddModelError(nameof(f.ObjektId), T("Bitte ein aktives Objekt wählen."));
        if (Tag(f.Datum, f.Uhrzeit) is not { } am) ModelState.AddModelError(nameof(f.Datum), T("Bitte Datum und Uhrzeit angeben."));
        else if (f.AnlageId is int a && !await db.Anlagen.AnyAsync(x => x.Id == a && x.ObjektId == f.ObjektId)) ModelState.AddModelError(nameof(f.AnlageId), T("Diese Anlage gehört zu einem anderen Objekt."));
        else if (ModelState.IsValid)
        {
            var erledigt = w?.Status == WartungsStatus.Erledigt;
            if (!erledigt && f.Status is not (WartungsStatus.Geplant or WartungsStatus.Bestaetigt or WartungsStatus.InPlanung)) return BadRequest();
            if (w is null) db.Wartungen.Add(w = new WartungsTermin { ObjektId = f.ObjektId });
            var alteAnlage = w.AnlageId;
            (w.Titel, w.Text, w.Notiz, w.Datum, w.AnlageId) = (f.Titel.Trim(), Leer(f.Text) ?? "", Leer(f.Notiz), Ortszeit.Utc(am), f.AnlageId);
            if (!erledigt) w.Status = f.Status;
            await db.SaveChangesAsync();
            if (!erledigt)
            {
                if (alteAnlage != w.AnlageId) await AnlageFreiAsync(alteAnlage);
                await db.Anlagen.Where(x => x.Id == w.AnlageId).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, AnlagenStatus.InPlanung)));
            }
            Hinweis("Termin gespeichert. Der Kunde sieht ihn im Kundenbereich.");
            return LocalRedirect($"/care/wartung?objekt={w.ObjektId}");
        }
        return await TerminFormular(f);
    }

    /// <summary>Erledigt: optional mit Nachweis. Hat die Anlage ein festes Intervall, rückt ihr nächster Termin weiter.</summary>
    [HttpPost("termin/{id:int}/erledigt"), RequestSizeLimit(CareDokumente.MaxBytes + 1024 * 1024)]
    public async Task<IActionResult> TerminErledigt(int id, DateOnly? am, IFormFile? datei, CancellationToken ct)
    {
        var w = await db.Wartungen.Include(x => x.Anlage).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (w is null) return NotFound();
        var heute = DateOnly.FromDateTime(Zeit.Jetzt);
        if (w.Status == WartungsStatus.Erledigt) Fehler("Der Termin ist schon erledigt.");
        else if (am is not { } tag || tag > heute || tag.Year < 2000) Fehler("Bitte angeben, wann die Arbeit erledigt wurde (nicht in der Zukunft).");
        else
        {
            try
            {
                if (datei is not null)
                    w.Dokument = await dokumente.AblegenAsync(w.ObjektId, datei, $"{w.Titel} {tag:dd.MM.yyyy}", DokumentKategorien.Wartungsnachweise, true, ct);
            }
            catch (CareEingabeException e)
            {
                Fehler(e.Message);
                return LocalRedirect($"/care/wartung/termin/{id}");
            }
            w.Status = WartungsStatus.Erledigt;
            w.Datum = Ortszeit.Utc(tag.ToDateTime(TimeOnly.FromDateTime(Ortszeit.Lokal(w.Datum))));
            if (w.Anlage is { } a && (a.ZuletztAm is null || tag >= a.ZuletztAm))
            {
                a.ZuletztAm = tag;
                a.Status = AnlagenStatus.Planmaessig;
                a.NaechsteAm = a.IntervallMonate is int m ? tag.AddMonths(m) : null;
            }
            await db.SaveChangesAsync(ct);
            Hinweis(w.Anlage?.NaechsteAm is { } n ? TF("Als erledigt eingetragen. Nächster Termin: {0}.", CareFmt.Kurz(n.ToDateTime(default))) : T("Als erledigt eingetragen."));
        }
        return LocalRedirect($"/care/wartung?objekt={w.ObjektId}");
    }

    [HttpPost("termin/{id:int}/loeschen")]
    public async Task<IActionResult> TerminLoeschen(int id)
    {
        var w = await db.Wartungen.FirstOrDefaultAsync(x => x.Id == id);
        if (w is null) return NotFound();
        db.Wartungen.Remove(w);
        await db.SaveChangesAsync();
        if (w.Status != WartungsStatus.Erledigt) await AnlageFreiAsync(w.AnlageId);
        Hinweis("Termin gelöscht. Ein Nachweis bleibt in den Dokumenten.");
        return LocalRedirect($"/care/wartung?objekt={w.ObjektId}");
    }

    /// <summary>„In Planung“ gilt nur, solange die Anlage einen offenen Termin hat.</summary>
    private Task AnlageFreiAsync(int? anlageId) => db.Anlagen
        .Where(a => a.Id == anlageId && a.Status == AnlagenStatus.InPlanung && !db.Wartungen.Any(w => w.AnlageId == a.Id && w.Status != WartungsStatus.Erledigt))
        .ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AnlagenStatus.Planmaessig)));

    private static DateTime? Tag(string? datum, string? uhrzeit) =>
        DateTime.TryParseExact($"{datum} {(string.IsNullOrWhiteSpace(uhrzeit) ? "09:00" : uhrzeit)}", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            && d.Year is >= 2000 and < 2100 ? d : null;

    // ------------------------------------------------------------------ Anlagen

    [HttpGet("anlage/neu")]
    public async Task<IActionResult> AnlageNeu(int? objekt) => View("Anlage", new CareAnlageForm { ObjektId = objekt ?? 0, IntervallMonate = 12, Objekte = await db.WahlAsync() });

    [HttpGet("anlage/{id:int}")]
    public async Task<IActionResult> Anlage(int id)
    {
        var a = await db.Anlagen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return a is null ? NotFound() : View(new CareAnlageForm
        {
            Id = id, ObjektId = a.ObjektId, Name = a.Name, Art = a.Art, IntervallMonate = a.IntervallMonate, Intervall = a.Intervall,
            ZuletztAm = a.ZuletztAm, NaechsteAm = a.NaechsteAm, Status = a.Status, Objekte = await db.WahlAsync(),
        });
    }

    [HttpPost("anlage/neu"), HttpPost("anlage/{id:int}")]
    public async Task<IActionResult> AnlageSpeichern(int? id, CareAnlageForm f)
    {
        f.Id = id ?? 0;
        var a = id is null ? null : await db.Anlagen.FirstOrDefaultAsync(x => x.Id == id);
        if (id is not null && a is null) return NotFound();
        if (a is not null) f.ObjektId = a.ObjektId;
        else if (!await db.Objekte.AnyAsync(o => o.Id == f.ObjektId && o.Aktiv)) ModelState.AddModelError(nameof(f.ObjektId), T("Bitte ein aktives Objekt wählen."));
        if (!Arten.Contains(f.Art) || !Enum.IsDefined(f.Status) || (f.IntervallMonate is int m && !Monate.Contains(m) && m != a?.IntervallMonate)) return BadRequest();
        if (f.ZuletztAm > DateOnly.FromDateTime(Zeit.Jetzt)) ModelState.AddModelError(nameof(f.ZuletztAm), T("Die letzte Wartung liegt in der Zukunft."));
        if (!ModelState.IsValid) { f.Objekte = await db.WahlAsync(); return View("Anlage", f); }

        if (a is null)
        {
            a = new Anlage { ObjektId = f.ObjektId, Reihenfolge = 1 + (await db.Anlagen.Where(x => x.ObjektId == f.ObjektId).MaxAsync(x => (int?)x.Reihenfolge) ?? -1) };
            db.Anlagen.Add(a);
        }
        // Freie Texte aus der Zeit vor den Datumsfeldern gelten nur noch, solange kein Datum eingetragen ist
        (a.Name, a.Art, a.IntervallMonate, a.Intervall, a.ZuletztAm, a.Status) = (f.Name.Trim(), f.Art, f.IntervallMonate, Leer(f.Intervall) ?? "", f.ZuletztAm, f.Status);
        a.NaechsteAm = f.NaechsteAm ?? (f.ZuletztAm is { } z && f.IntervallMonate is int n ? z.AddMonths(n) : null);
        await db.SaveChangesAsync();
        Hinweis("Anlage gespeichert. Der Kunde sieht sie im Kundenbereich.");
        return LocalRedirect($"/care/wartung?objekt={a.ObjektId}");
    }

    [HttpPost("anlage/{id:int}/loeschen")]
    public async Task<IActionResult> AnlageLoeschen(int id)
    {
        var a = await db.Anlagen.FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return NotFound();
        db.Anlagen.Remove(a);
        await db.SaveChangesAsync();
        Hinweis("Anlage gelöscht. Ihre Termine bleiben erhalten.");
        return LocalRedirect($"/care/wartung?objekt={a.ObjektId}");
    }
}
