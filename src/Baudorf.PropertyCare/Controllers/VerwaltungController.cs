using System.ComponentModel.DataAnnotations;
using Baudorf.PropertyCare.Data;
using Baudorf.PropertyCare.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using static Baudorf.PropertyCare.Services.Sprache;

namespace Baudorf.PropertyCare.Controllers;

public class ZugaengeVm
{
    public List<Zugangsanfrage> Offen { get; set; } = [];
    public List<Zugangsanfrage> Bearbeitet { get; set; } = [];
    public List<Objekt> Objekte { get; set; } = [];
    public List<Einladung> Einladungen { get; set; } = [];
    public List<ZugangsProtokoll> Protokoll { get; set; } = [];
    public Dictionary<int, string> ObjektNamen { get; set; } = [];
}

/// <summary>
/// Übergangslösung bis zur CRM-Anbindung: Andrea gibt Zugänge frei, lädt ein und sieht das Protokoll.
/// Nur Team (Admin/Verwalter) mit Zwei-Faktor-Anmeldung.
/// </summary>
[Authorize(Policy = Rollen.PolicyVerwaltung)]
[Route("verwaltung")]
public class VerwaltungController(PcDbContext db, Zugaenge zugaenge, ILogger<VerwaltungController> logger) : Controller
{
    private string Von => Services.Zugaenge.Wer(User);

    public override void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context)
    {
        ViewData["Kunde"] = User.FindFirst("name")?.Value ?? User.FindFirst("email")?.Value ?? "";
        ViewData["Nav"] = "zugaenge";
        ViewData["Team"] = true;
    }

    [HttpGet("zugaenge")]
    public async Task<IActionResult> Zugaenge(CancellationToken ct)
    {
        var jetzt = DateTime.UtcNow;
        var vm = new ZugaengeVm
        {
            Offen = await db.Zugangsanfragen.Where(a => a.Status == ZugangsanfrageStatus.Neu).OrderBy(a => a.ErstelltAm).ToListAsync(ct),
            Bearbeitet = await db.Zugangsanfragen.Where(a => a.Status != ZugangsanfrageStatus.Neu)
                .OrderByDescending(a => a.BearbeitetAm).Take(10).ToListAsync(ct),
            Objekte = await db.Objekte.Where(o => o.Aktiv).Include(o => o.Zugaenge).OrderBy(o => o.Ort).ThenBy(o => o.Id).AsNoTracking().ToListAsync(ct),
            Einladungen = await db.Einladungen.Where(e => e.AngenommenAm == null && e.ZurueckgezogenAm == null)
                .OrderByDescending(e => e.ErstelltAm).AsNoTracking().ToListAsync(ct),
            Protokoll = await db.ZugangsProtokolle.OrderByDescending(p => p.Zeitpunkt).Take(40).AsNoTracking().ToListAsync(ct),
        };
        vm.ObjektNamen = vm.Objekte.ToDictionary(o => o.Id, o => $"{o.Bezeichnung}, {o.Ort}");
        return View(vm);
    }

    private IActionResult Zurueck(string meldung, bool fehler = false)
    {
        TempData[fehler ? "Fehler" : "Hinweis"] = meldung;
        return RedirectToAction(nameof(Zugaenge));
    }

    [HttpPost("zugaenge/einladen")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> Einladen(int objektId, string? email, string? name, ZugangsRolle rolle, string? sprache, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email) || !new EmailAddressAttribute().IsValid(email.Trim()))
            return Zurueck(T("Bitte eine gültige E-Mail-Adresse angeben.", "Please enter a valid email address."), true);
        var (ok, fehler) = await zugaenge.EinladenAsync(objektId, email, name, rolle, sprache ?? "de", Von, null, ct);
        return ok ? Zurueck(T($"Einladung an {email.Trim()} verschickt.", $"Invitation sent to {email.Trim()}.")) : Zurueck(fehler!, true);
    }

    [HttpPost("zugaenge/anfrage/{id:int}/freigeben")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> Freigeben(int id, int objektId, ZugangsRolle rolle, string? notiz, CancellationToken ct)
    {
        var a = await db.Zugangsanfragen.FirstOrDefaultAsync(x => x.Id == id && x.Status == ZugangsanfrageStatus.Neu, ct);
        if (a is null) return Zurueck(T("Anfrage nicht gefunden oder bereits bearbeitet.", "Request not found or already handled."), true);
        var (ok, fehler) = await zugaenge.EinladenAsync(objektId, a.Email, a.Name, rolle, a.Sprache, Von, a.Id, ct);
        if (!ok && fehler is not null && fehler != Services.Zugaenge.MailFehler) return Zurueck(fehler, true);

        a.Status = ZugangsanfrageStatus.Freigegeben;
        a.BearbeitetAm = DateTime.UtcNow;
        a.BearbeitetVon = Von;
        a.Notiz = Kuerzen(notiz);
        zugaenge.Protokollieren("freigegeben", a.Email, objektId, Von, a.Notiz);
        await db.SaveChangesAsync(ct);
        return ok ? Zurueck(T($"{a.Name} freigegeben, Einladung verschickt.", $"{a.Name} approved, invitation sent.")) : Zurueck(fehler!, true);
    }

    [HttpPost("zugaenge/anfrage/{id:int}/ablehnen")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> Ablehnen(int id, string? notiz, bool mail, CancellationToken ct)
    {
        var a = await db.Zugangsanfragen.FirstOrDefaultAsync(x => x.Id == id && x.Status == ZugangsanfrageStatus.Neu, ct);
        if (a is null) return Zurueck(T("Anfrage nicht gefunden oder bereits bearbeitet.", "Request not found or already handled."), true);
        a.Status = ZugangsanfrageStatus.Abgelehnt;
        a.BearbeitetAm = DateTime.UtcNow;
        a.BearbeitetVon = Von;
        a.Notiz = Kuerzen(notiz);
        zugaenge.Protokollieren("abgelehnt", a.Email, null, Von, a.Notiz);
        await db.SaveChangesAsync(ct);
        if (mail)
        {
            try { await zugaenge.AblehnungSendenAsync(a, ct); }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ablehnung zu Zugangsanfrage {Id} nicht versendet.", a.Id);
                return Zurueck(T("Abgelehnt, aber die E-Mail konnte nicht versendet werden.", "Declined, but the email could not be sent."), true);
            }
        }
        return Zurueck(T($"Anfrage von {a.Name} abgelehnt{(mail ? ", Nachricht verschickt" : "")}.", $"Request from {a.Name} declined{(mail ? ", message sent" : "")}."));
    }

    [HttpPost("zugaenge/einladung/{id:int}/erneut")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> Erneut(int id, CancellationToken ct)
    {
        var e = await db.Einladungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.AngenommenAm == null, ct);
        if (e is null) return Zurueck(T("Einladung nicht gefunden.", "Invitation not found."), true);
        var (ok, fehler) = await zugaenge.EinladenAsync(e.ObjektId, e.Email, e.Name, e.Rolle, e.Sprache, Von, e.ZugangsanfrageId, ct);
        return ok ? Zurueck(T($"Neue Einladung an {e.Email} verschickt, der alte Link ist ungültig.", $"New invitation sent to {e.Email}, the old link no longer works.")) : Zurueck(fehler!, true);
    }

    [HttpPost("zugaenge/einladung/{id:int}/zurueckziehen")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Zurueckziehen(int id, CancellationToken ct)
    {
        var e = await db.Einladungen.FirstOrDefaultAsync(x => x.Id == id && x.AngenommenAm == null && x.ZurueckgezogenAm == null, ct);
        if (e is null) return Zurueck(T("Einladung nicht gefunden.", "Invitation not found."), true);
        e.ZurueckgezogenAm = DateTime.UtcNow;
        zugaenge.Protokollieren("zurueckgezogen", e.Email, e.ObjektId, Von);
        await db.SaveChangesAsync(ct);
        return Zurueck(T($"Einladung an {e.Email} zurückgezogen.", $"Invitation to {e.Email} withdrawn."));
    }

    [HttpPost("zugaenge/zugang/{id:int}/entfernen")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Entfernen(int id, CancellationToken ct)
    {
        var z = await db.Zugaenge.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (z is null) return Zurueck(T("Zugang nicht gefunden.", "Access not found."), true);
        db.Zugaenge.Remove(z);
        zugaenge.Protokollieren("entfernt", z.Email, z.ObjektId, Von);
        await db.SaveChangesAsync(ct);
        return Zurueck(T($"Zugang für {z.Email} entfernt.", $"Access for {z.Email} removed."));
    }

    private static string? Kuerzen(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim() is { Length: > 1000 } t ? t[..1000] : s.Trim();
}
