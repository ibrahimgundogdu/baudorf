using Baudorf.Crm.Services.Protokollierung;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Eingang;
using Baudorf.Shared.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Kundenbereich von Property Care: Zugangsanfragen prüfen, Personen einladen, Zugänge entfernen. Jede Aktion steht im Protokoll.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/zugaenge")]
public class CareZugaengeController(PcDbContext db, CrmDbContext crm, Einladungsdienst dienst, IOptions<EmailOptions> emailOptions,
    IWebHostEnvironment env, ILogger<CareZugaengeController> logger) : CrmController
{
    private string Von => User.FindFirstValue("email") ?? Ich;
    private bool MailBereit => emailOptions.Value.IsConfigured || env.IsDevelopment();
    private LocalRedirectResult Liste() => LocalRedirect("/care/zugaenge");

    [HttpGet("")]
    public async Task<IActionResult> Index(int? objekt)
    {
        var objekte = await db.Objekte.AsNoTracking().Include(o => o.Zugaenge).OrderBy(o => o.Ort).ThenBy(o => o.Id).ToListAsync();
        return View(new CareZugaengeVm
        {
            Objekt = objekte.Any(o => o.Id == objekt && o.Aktiv) ? objekt : null,
            Objekte = objekte.Where(o => o.Aktiv || o.Zugaenge.Count > 0).ToList(),
            Namen = objekte.ToDictionary(o => o.Id, BerichtService.Name),
            Offen = await db.Zugangsanfragen.AsNoTracking().Where(a => a.Status == ZugangsanfrageStatus.Neu).OrderBy(a => a.ErstelltAm).ToListAsync(),
            Bearbeitet = await db.Zugangsanfragen.AsNoTracking().Where(a => a.Status != ZugangsanfrageStatus.Neu).OrderByDescending(a => a.BearbeitetAm).Take(10).ToListAsync(),
            Einladungen = await db.Einladungen.AsNoTracking().Where(e => e.AngenommenAm == null && e.ZurueckgezogenAm == null).OrderByDescending(e => e.ErstelltAm).ToListAsync(),
            Protokoll = await db.ZugangsProtokolle.AsNoTracking().OrderByDescending(p => p.Zeitpunkt).Take(40).ToListAsync(),
        });
    }

    [HttpPost("einladen")]
    public async Task<IActionResult> Einladen(int objektId, string? email, string? name, ZugangsRolle? rolle, string? sprache)
    {
        if (rolle is not { } r || !Enum.IsDefined(r)) return BadRequest();
        email = Leer(email);
        if (email is null || email.Length > 200 || !new EmailAddressAttribute().IsValid(email)) Fehler("Bitte eine gültige E-Mail-Adresse angeben.");
        else if (!MailBereit) Fehler("Der E-Mail-Versand ist nicht eingerichtet. Die Einladung wurde nicht angelegt.");
        else Melden(await dienst.EinladenAsync(objektId, email, name, r, sprache ?? "de", Von), email);
        return Liste();
    }

    private void Melden(EinladungErgebnis ergebnis, string email)
    {
        switch (ergebnis)
        {
            case EinladungErgebnis.Ok: Hinweis(TF("Einladung an {0} gesendet.", email)); break;
            case EinladungErgebnis.ObjektFehlt: Fehler("Bitte ein aktives Objekt wählen."); break;
            case EinladungErgebnis.SchonZugang: Fehler("Diese Adresse hat für das Objekt schon Zugang."); break;
            default: Fehler("Die Einladung ist gespeichert, aber die E-Mail konnte nicht gesendet werden. Bitte „Erneut senden“ wählen."); break;
        }
    }

    [HttpPost("anfrage/{id:int}/freigeben")]
    public async Task<IActionResult> Freigeben(int id, int objektId, ZugangsRolle? rolle, string? notiz)
    {
        if (rolle is not { } r || !Enum.IsDefined(r)) return BadRequest();
        var a = await db.Zugangsanfragen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return NotFound();
        if (!MailBereit) { Fehler("Der E-Mail-Versand ist nicht eingerichtet. Die Einladung wurde nicht angelegt."); return Liste(); }
        if (!await EntscheidenAsync(a, ZugangsanfrageStatus.Freigegeben, notiz)) return Liste();

        var ergebnis = await dienst.EinladenAsync(objektId, a.Email, a.Name, r, a.Sprache, Von, a.Id);
        if (ergebnis is EinladungErgebnis.ObjektFehlt or EinladungErgebnis.SchonZugang)
        {
            // Nichts verschickt: die Anfrage bleibt offen
            await db.Zugangsanfragen.Where(x => x.Id == id).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, ZugangsanfrageStatus.Neu)
                .SetProperty(x => x.BearbeitetAm, (DateTime?)null).SetProperty(x => x.BearbeitetVon, (string?)null).SetProperty(x => x.Notiz, a.Notiz)));
            Melden(ergebnis, a.Email);
            return Liste();
        }
        dienst.Protokollieren("freigegeben", a.Email, objektId, Von, Leer(notiz));
        await db.SaveChangesAsync();
        await EingangErledigenAsync(a);
        Melden(ergebnis, a.Email);
        return Liste();
    }

    [HttpPost("anfrage/{id:int}/ablehnen")]
    public async Task<IActionResult> Ablehnen(int id, string? notiz, bool mail)
    {
        var a = await db.Zugangsanfragen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return NotFound();
        if (!await EntscheidenAsync(a, ZugangsanfrageStatus.Abgelehnt, notiz)) return Liste();
        dienst.Protokollieren("abgelehnt", a.Email, null, Von, Leer(notiz));
        await db.SaveChangesAsync();
        await EingangErledigenAsync(a);
        if (!mail) { Hinweis("Anfrage abgelehnt. Die Person bekommt keine E-Mail."); return Liste(); }
        try
        {
            if (!MailBereit) throw new InvalidOperationException("E-Mail-Versand nicht eingerichtet.");
            await dienst.AblehnungSendenAsync(a);
            Hinweis("Anfrage abgelehnt. Die Person bekommt eine freundliche Absage per E-Mail.");
        }
        catch (Exception e)
        {
            logger.LogError(e, "Absage zu Zugangsanfrage {Id} nicht versendet.", id);
            Fehler("Die Anfrage ist abgelehnt, aber die E-Mail konnte nicht gesendet werden.");
        }
        return Liste();
    }

    /// <summary>Bedingung im UPDATE: bei Doppelklick zählt nur die erste Entscheidung.</summary>
    private async Task<bool> EntscheidenAsync(Zugangsanfrage a, ZugangsanfrageStatus status, string? notiz)
    {
        var (jetzt, von, text) = (DateTime.UtcNow, Von, CareDokumente.Kuerzen(notiz, 1000));
        var n = await db.Zugangsanfragen.Where(x => x.Id == a.Id && x.Status == ZugangsanfrageStatus.Neu).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status, status).SetProperty(x => x.BearbeitetAm, jetzt).SetProperty(x => x.BearbeitetVon, von).SetProperty(x => x.Notiz, text)));
        if (n == 0) Fehler("Diese Anfrage wurde schon bearbeitet.");
        return n == 1;
    }

    /// <summary>Dieselbe Anfrage steht auch im Posteingang und ist damit erledigt.</summary>
    private async Task EingangErledigenAsync(Zugangsanfrage a)
    {
        var am = Ortszeit.Lokal(a.ErstelltAm);
        var (von, bis) = (am.AddMinutes(-1), am.AddMinutes(1));
        var email = a.Email;
        await crm.Eingaenge.Where(e => e.Quelle == EingangQuellen.Care && e.Art == EingangArten.Zugangsanfrage && e.Status != EingangStatus.Erledigt
                && e.Email != null && e.Email.ToLower() == email && e.ErstelltAm >= von && e.ErstelltAm <= bis)
            .ProtokolliertAsync(crm, q => q.ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, EingangStatus.Erledigt).SetProperty(e => e.ErledigtAm, Zeit.Jetzt)
                .SetProperty(e => e.ErledigtVon, Ich).SetProperty(e => e.Zustaendig, e => e.Zustaendig ?? Ich)));
    }

    [HttpPost("einladung/{id:int}/erneut")]
    public async Task<IActionResult> Erneut(int id)
    {
        var e = await db.Einladungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.AngenommenAm == null && x.ZurueckgezogenAm == null);
        if (e is null) Fehler("Diese Einladung ist nicht mehr offen.");
        else if (!MailBereit) Fehler("Der E-Mail-Versand ist nicht eingerichtet. Die Einladung wurde nicht angelegt.");
        else Melden(await dienst.EinladenAsync(e.ObjektId, e.Email, e.Name, e.Rolle, e.Sprache, Von, e.ZugangsanfrageId), e.Email);
        return Liste();
    }

    [HttpPost("einladung/{id:int}/zurueckziehen")]
    public async Task<IActionResult> Zurueckziehen(int id)
    {
        var e = await db.Einladungen.FirstOrDefaultAsync(x => x.Id == id && x.AngenommenAm == null && x.ZurueckgezogenAm == null);
        if (e is null) Fehler("Diese Einladung ist nicht mehr offen.");
        else
        {
            e.ZurueckgezogenAm = DateTime.UtcNow;
            dienst.Protokollieren("zurueckgezogen", e.Email, e.ObjektId, Von);
            await db.SaveChangesAsync();
            Hinweis(TF("Einladung an {0} zurückgezogen. Der Link funktioniert nicht mehr.", e.Email));
        }
        return Liste();
    }

    [HttpPost("{id:int}/entfernen")]
    public async Task<IActionResult> Entfernen(int id)
    {
        var z = await db.Zugaenge.FirstOrDefaultAsync(x => x.Id == id);
        if (z is null) return NotFound();
        db.Zugaenge.Remove(z);
        dienst.Protokollieren("entfernt", z.Email, z.ObjektId, Von);
        await db.SaveChangesAsync();
        Hinweis(TF("Zugang für {0} entfernt.", z.Email));
        return Liste();
    }
}
