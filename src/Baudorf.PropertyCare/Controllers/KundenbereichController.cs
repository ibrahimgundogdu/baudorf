using System.Net;
using Baudorf.PropertyCare.Data;
using Baudorf.PropertyCare.Services;
using Baudorf.Shared.Eingang;
using Baudorf.Shared.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.PropertyCare.Controllers;

public record Aktivitaet(DateTime Zeit, string Icon, string Titel, string Text, string? Link);

public class UebersichtVm
{
    public List<Objekt> Objekte { get; set; } = [];
    public Dictionary<int, Bericht?> LetzterBericht { get; set; } = [];
    public List<Hinweis> OffeneHinweise { get; set; } = [];
    public Besuch? NaechsterBesuch { get; set; }
    public List<Aktivitaet> Aktivitaeten { get; set; } = [];
}

public record BerichtZeile(int Id, int Nummer, DateTime Beginn, DateTime Ende, int ObjektId, string Objekt, string Ort,
    BerichtStatus Status, int Fotos, int? FotoId, int PunkteOk, int Punkte, int Hinweise);

public record Berechtigter(string Name, string Rolle);

public class BerichteVm
{
    public List<Objekt> Objekte { get; set; } = [];
    public int? Filter { get; set; }
    public List<int> Jahre { get; set; } = [];
    public int? Jahr { get; set; }
    public List<BerichtZeile> Berichte { get; set; } = [];
    public List<Berechtigter> Berechtigte { get; set; } = [];
}

public record VerlaufPunkt(string Titel, string Text, bool Erledigt);

public class HinweiseVm
{
    public string Tab { get; set; } = "offen";
    public int AnzahlOffen { get; set; }
    public int AnzahlErledigt { get; set; }
    public List<Hinweis> Liste { get; set; } = [];
    public Hinweis? Auswahl { get; set; }
    public List<int> FotoIds { get; set; } = [];
    public Dokument? Angebot { get; set; }
    public List<VerlaufPunkt> Verlauf { get; set; } = [];
}

public record AgendaPunkt(DateTime Datum, bool NurMonat, string Titel, string Text, string Status, string Klasse, string? Link, Besuch? Besuch);

public class WartungVm
{
    public List<Objekt> Objekte { get; set; } = [];
    public Objekt Objekt { get; set; } = null!;
    public List<AgendaPunkt> Anstehend { get; set; } = [];
    public List<WartungsTermin> Erledigt { get; set; } = [];
    public List<Anlage> Anlagen { get; set; } = [];
}

public class DokumenteVm
{
    public List<Objekt> Objekte { get; set; } = [];
    public int? Filter { get; set; }
    public string? Kategorie { get; set; }
    public string? Suche { get; set; }
    public List<(string Name, int Anzahl)> Kategorien { get; set; } = [];
    public int Gesamt { get; set; }
    public List<Dokument> Liste { get; set; } = [];
}

public class SchluesselVm
{
    public List<SchluesselSatz> Saetze { get; set; } = [];
    public List<SchluesselEintrag> Protokoll { get; set; } = [];
}

[Authorize(Policy = Rollen.PolicyKunde)]
[Route("kundenbereich")]
public class KundenbereichController(
    PcDbContext db, Kundenzugang zugang, IEmailService mail, IOptions<EmailOptions> emailOptions, IOptions<EingangOptions> crm,
    ILogger<KundenbereichController> logger) : Controller
{
    // Entwürfe (noch nicht veröffentlichte Berichte) gehen den Kunden nichts an
    private IQueryable<Hinweis> Hinweisliste => db.Hinweise.Where(h => h.Veroeffentlicht);
    private IQueryable<Dokument> Dokumentliste => db.Dokumente.Where(d => d.Veroeffentlicht);

    private string Name => User.FindFirst("name")?.Value ?? User.FindFirst("email")?.Value ?? "";

    public override async Task OnActionExecutionAsync(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context,
        Microsoft.AspNetCore.Mvc.Filters.ActionExecutionDelegate next)
    {
        ViewData["Kunde"] = Name;
        // Badge in der Navigation: Hinweise, die auf eine Entscheidung warten
        var sichtbar = zugang.Objekte(User).Select(o => o.Id);
        ViewData["OffeneFreigaben"] = await Hinweisliste.CountAsync(h => sichtbar.Contains(h.ObjektId)
            && h.Status == HinweisStatus.Offen && h.Art == HinweisArt.Empfehlung);
        await next();
    }

    private Task<List<Objekt>> ObjekteAsync() => zugang.Objekte(User).AsNoTracking().OrderBy(o => o.Id).ToListAsync();

    [HttpGet("")]
    public async Task<IActionResult> Index(int? objekt)
    {
        var objekte = await zugang.Objekte(User).OrderBy(o => o.Id).ToListAsync();
        ViewData["Nav"] = "uebersicht";
        if (objekte.Count == 0) return View("Leer");

        var ids = objekte.Select(o => o.Id).ToList();
        if (objekt is int f && ids.Contains(f)) ids = [f];
        ViewData["Filter"] = objekt;

        var vm = new UebersichtVm { Objekte = objekte };
        var berichte = await db.Berichte.AsNoTracking().Where(b => ids.Contains(b.ObjektId) && b.Veroeffentlicht)
            .OrderByDescending(b => b.Beginn).Take(30).Select(b => new { b.Id, b.ObjektId, b.Nummer, b.Beginn, b.Status, b.VeroeffentlichtAm, Fotos = b.Fotos.Count })
            .ToListAsync();
        foreach (var o in objekte)
        {
            var b = berichte.FirstOrDefault(x => x.ObjektId == o.Id);
            vm.LetzterBericht[o.Id] = b is null ? null : new Bericht { Id = b.Id, Nummer = b.Nummer, Beginn = b.Beginn, Status = b.Status };
        }
        vm.OffeneHinweise = await Hinweisliste.AsNoTracking().Include(h => h.Objekt)
            .Where(h => ids.Contains(h.ObjektId) && h.Status == HinweisStatus.Offen).OrderByDescending(h => h.ErstelltAm).ToListAsync();
        vm.NaechsterBesuch = await db.Besuche.AsNoTracking().Include(b => b.Objekt)
            .Where(b => ids.Contains(b.ObjektId) && b.GeplantAm >= DateTime.UtcNow.Date
                && !db.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht)).OrderBy(b => b.GeplantAm).FirstOrDefaultAsync();

        var name = objekte.ToDictionary(o => o.Id, o => $"{o.Bezeichnung} {o.Ort}");
        foreach (var b in berichte.Take(6))
            vm.Aktivitaeten.Add(new(b.VeroeffentlichtAm ?? b.Beginn, "file", Sprache.T("Kontrollbericht veröffentlicht", "Inspection report published"),
                $"{name[b.ObjektId]} · {b.Fotos} {(b.Fotos == 1 ? Sprache.T("Foto", "photo") : Sprache.T("Fotos", "photos"))}", $"/kundenbereich/bericht/{b.Id}"));
        foreach (var h in await Hinweisliste.AsNoTracking().Where(h => ids.Contains(h.ObjektId)).OrderByDescending(h => h.ErstelltAm).Take(4).ToListAsync())
            vm.Aktivitaeten.Add(new(h.ErstelltAm, "alert", Sprache.T("Neuer Hinweis: ", "New note: ") + h.Titel, name[h.ObjektId], "/kundenbereich/hinweise"));
        foreach (var d in await Dokumentliste.AsNoTracking().Where(d => ids.Contains(d.ObjektId)).OrderByDescending(d => d.ErstelltAm).Take(4).ToListAsync())
            vm.Aktivitaeten.Add(new(d.ErstelltAm, "doc", Sprache.T("Dokument hinzugefügt: ", "Document added: ") + d.Titel, name[d.ObjektId], "/kundenbereich/dokumente"));
        foreach (var s in await db.Schluessel.AsNoTracking().Where(s => ids.Contains(s.ObjektId)).OrderByDescending(s => s.Zeitpunkt).Take(4).ToListAsync())
            vm.Aktivitaeten.Add(new(s.Zeitpunkt, "key", s.Text, name[s.ObjektId], "/kundenbereich/schluessel"));
        vm.Aktivitaeten = vm.Aktivitaeten.OrderByDescending(a => a.Zeit).Take(8).ToList();
        return View(vm);
    }

    [HttpGet("berichte")]
    public async Task<IActionResult> Berichte(int? objekt, int? jahr)
    {
        ViewData["Nav"] = "berichte";
        var vm = new BerichteVm { Objekte = await ObjekteAsync() };
        var ids = vm.Objekte.Select(o => o.Id).ToList();
        if (objekt is int f && ids.Contains(f)) { ids = [f]; vm.Filter = f; }
        var basis = db.Berichte.AsNoTracking().Where(b => ids.Contains(b.ObjektId) && b.Veroeffentlicht);
        vm.Jahre = (await basis.Select(b => b.Beginn.Year).Distinct().ToListAsync()).OrderDescending().ToList();
        if (jahr is int j && vm.Jahre.Contains(j)) { vm.Jahr = j; basis = basis.Where(b => b.Beginn.Year == j); }
        vm.Berichte = await basis.OrderByDescending(b => b.Beginn).Take(200)
            .Select(b => new BerichtZeile(b.Id, b.Nummer, b.Beginn, b.Ende, b.ObjektId, b.Objekt.Bezeichnung, b.Objekt.Ort, b.Status,
                b.Fotos.Count, b.Fotos.OrderBy(x => x.Reihenfolge).Select(x => (int?)x.Id).FirstOrDefault(),
                b.PruefPunkte.Count(x => x.Geprueft && x.Ok), b.PruefPunkte.Count(x => x.Geprueft), db.Hinweise.Count(h => h.BerichtId == b.Id && h.Veroeffentlicht)))
            .ToListAsync();
        vm.Berechtigte = (await db.Zugaenge.AsNoTracking().Where(z => ids.Contains(z.ObjektId))
                .Select(z => new { z.Name, z.Email, z.Rolle, z.Objekt.Bezeichnung }).ToListAsync())
            .GroupBy(z => z.Email)
            .Select(g =>
            {
                var alle = g.Count() >= ids.Count;
                return new Berechtigter(g.First().Name ?? g.Key, alle
                    ? (ids.Count == 1 ? Sprache.T("Zugang zum Objekt", "Access to the property") : Sprache.T("Zugang zu allen Objekten", "Access to all properties"))
                    : Sprache.T("nur ", "only ") + string.Join(", ", g.Select(x => x.Bezeichnung)));
            }).ToList();
        return View(vm);
    }

    [HttpGet("bericht/{id:int}")]
    public async Task<IActionResult> Bericht(int id)
    {
        ViewData["Nav"] = "berichte";
        var b = await db.Berichte.AsNoTracking()
            .Include(x => x.Objekt).Include(x => x.Fotos).Include(x => x.PruefPunkte.Where(p => p.Geprueft)).Include(x => x.Zaehlerstaende)
            .FirstOrDefaultAsync(x => x.Id == id && x.Veroeffentlicht);
        if (b is null || !await zugang.DarfAsync(User, b.ObjektId)) return NotFound();
        ViewData["Hinweise"] = await Hinweisliste.AsNoTracking().Where(h => h.BerichtId == id || (h.ObjektId == b.ObjektId && h.Status == HinweisStatus.Offen)).ToListAsync();
        return View(b);
    }

    [HttpGet("hinweise")]
    public async Task<IActionResult> Hinweise(int? id, string? tab)
    {
        ViewData["Nav"] = "hinweise";
        var ids = await zugang.Objekte(User).Select(o => o.Id).ToListAsync();
        var alle = await Hinweisliste.AsNoTracking().Include(h => h.Objekt).Where(h => ids.Contains(h.ObjektId))
            .OrderByDescending(h => h.ErstelltAm).Take(300).ToListAsync();
        var vm = new HinweiseVm
        {
            AnzahlOffen = alle.Count(h => h.Status == HinweisStatus.Offen),
            AnzahlErledigt = alle.Count(h => h.Status != HinweisStatus.Offen),
        };
        var auswahl = id is int i ? alle.FirstOrDefault(h => h.Id == i) : null;
        vm.Tab = tab == "erledigt" || (tab is null && auswahl is not null && auswahl.Status != HinweisStatus.Offen) ? "erledigt" : "offen";
        // Entscheidungen zuerst, dann Beobachtungen
        vm.Liste = vm.Tab == "offen"
            ? alle.Where(h => h.Status == HinweisStatus.Offen).OrderBy(h => h.Art == HinweisArt.Empfehlung ? 0 : 1).ThenByDescending(h => h.ErstelltAm).ToList()
            : alle.Where(h => h.Status != HinweisStatus.Offen).OrderByDescending(h => h.EntschiedenAm ?? h.ErstelltAm).ToList();
        vm.Auswahl = auswahl ?? vm.Liste.FirstOrDefault();
        ViewData["DetailOffen"] = auswahl is not null;
        if (vm.Auswahl is { } a)
        {
            if (a.BerichtId is int bid)
                vm.FotoIds = await db.Fotos.AsNoTracking().Where(f => f.BerichtId == bid).OrderBy(f => f.Reihenfolge).Select(f => f.Id).Take(3).ToListAsync();
            if (a.AngebotDokumentId is int did)
                vm.Angebot = await Dokumentliste.AsNoTracking().FirstOrDefaultAsync(d => d.Id == did && d.ObjektId == a.ObjektId);
            vm.Verlauf.Add(new(Sprache.T("Hinweis beim Kontrollgang aufgenommen", "Note recorded during inspection"),
                Anzeige.DatumZeit(a.ErstelltAm) + (a.ErstelltVon is null ? "" : " · " + a.ErstelltVon), true));
            if (a.AngebotBetrag is not null)
                vm.Verlauf.Add(new(Sprache.T("Angebot vom Fachbetrieb eingeholt", "Quote obtained from contractor"),
                    Anzeige.DatumZeit(a.AngebotAm ?? a.ErstelltAm) + (a.ErstelltVon is null ? "" : " · " + a.ErstelltVon), true));
            if (a.Art == HinweisArt.Empfehlung)
                vm.Verlauf.Add(a.Status switch
                {
                    HinweisStatus.Offen => new(Sprache.T("Ihre Entscheidung", "Your decision"), Sprache.T("Ausstehend", "Pending"), false),
                    HinweisStatus.Freigegeben => new(Sprache.T("Von Ihnen freigegeben", "Approved by you"), Anzeige.DatumZeit(a.EntschiedenAm ?? a.ErstelltAm) + " · " + a.EntschiedenVon, true),
                    HinweisStatus.Rueckfrage => new(Sprache.T("Rückfrage gestellt", "Question sent"), Anzeige.DatumZeit(a.EntschiedenAm ?? a.ErstelltAm) + " · " + a.EntschiedenVon, true),
                    HinweisStatus.Abgelehnt => new(Sprache.T("Von Ihnen abgelehnt", "Declined by you"), Anzeige.DatumZeit(a.EntschiedenAm ?? a.ErstelltAm) + " · " + a.EntschiedenVon, true),
                    _ => new(Sprache.T("Erledigt", "Done"), Anzeige.DatumZeit(a.EntschiedenAm ?? a.ErstelltAm), true),
                });
        }
        return View(vm);
    }

    [HttpPost("hinweis/{id:int}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> HinweisEntscheiden(int id, string aktion, string? text)
    {
        var h = await Hinweisliste.Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        if (h is null || !await zugang.DarfAsync(User, h.ObjektId)) return NotFound();
        if (h.Status != HinweisStatus.Offen) return RedirectToAction(nameof(Hinweise), new { id });

        if (h.Art != HinweisArt.Empfehlung) return RedirectToAction(nameof(Hinweise), new { id });
        if (aktion == "freigeben") h.Status = HinweisStatus.Freigegeben;
        else if (aktion == "ablehnen")
        {
            h.Status = HinweisStatus.Abgelehnt;
            if (!string.IsNullOrWhiteSpace(text)) h.Rueckfrage = text.Trim()[..Math.Min(text.Trim().Length, 2000)];
        }
        else if (aktion == "rueckfrage" && !string.IsNullOrWhiteSpace(text))
        {
            h.Status = HinweisStatus.Rueckfrage;
            h.Rueckfrage = text.Trim()[..Math.Min(text.Trim().Length, 2000)];
        }
        else return RedirectToAction(nameof(Hinweise), new { id });
        h.EntschiedenAm = DateTime.UtcNow;
        h.EntschiedenVon = Name;
        await db.SaveChangesAsync();

        var was = h.Status switch { HinweisStatus.Freigegeben => "freigegeben", HinweisStatus.Abgelehnt => "abgelehnt", _ => "Rückfrage gestellt" };
        await BenachrichtigenAsync($"Property Care: Hinweis {was} ({h.Objekt.Bezeichnung} {h.Objekt.Ort})",
            $"<p><strong>{E(Name)}</strong> hat den Hinweis <strong>{E(h.Titel)}</strong> zu {E(h.Objekt.Bezeichnung)} {E(h.Objekt.Ort)} {was}.</p>"
            + (h.Rueckfrage is null ? "" : $"<p style=\"white-space:pre-wrap\">{E(h.Rueckfrage)}</p>")
            + crm.Value.MailKnopf("/care/hinweise?filter=beantwortet")); // steht im CRM schon unter Hinweise, kein eigener Eingang
        TempData["Hinweis"] = h.Status switch
        {
            HinweisStatus.Freigegeben => Sprache.T("Danke, die Freigabe ist bei uns angekommen.", "Thank you, your approval has been received."),
            HinweisStatus.Abgelehnt => Sprache.T("Verstanden, wir beauftragen nichts.", "Understood, we will not commission anything."),
            _ => Sprache.T("Danke, wir melden uns zu Ihrer Rückfrage.", "Thank you, we will get back to you about your question."),
        };
        return RedirectToAction(nameof(Hinweise), new { id, tab = "erledigt" });
    }

    public static readonly string[] DokumentKategorien =
        ["Verträge und Vollmachten", "Protokolle", "Wartungsnachweise", "Angebote", "Schlüsselprotokolle", "Von Ihnen"];

    [HttpGet("dokumente")]
    public async Task<IActionResult> Dokumente(int? objekt, string? kat, string? q)
    {
        ViewData["Nav"] = "dokumente";
        var vm = new DokumenteVm { Objekte = await ObjekteAsync() };
        var ids = vm.Objekte.Select(o => o.Id).ToList();
        if (objekt is int f && ids.Contains(f)) { ids = [f]; vm.Filter = f; }
        var basis = Dokumentliste.AsNoTracking().Include(d => d.Objekt).Where(d => ids.Contains(d.ObjektId));
        var zaehler = await basis.GroupBy(d => d.Kategorie).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        vm.Gesamt = zaehler.Sum(z => z.N);
        vm.Kategorien = DokumentKategorien.Select(k => (k, zaehler.FirstOrDefault(z => z.Key == k)?.N ?? 0))
            .Concat(zaehler.Where(z => !DokumentKategorien.Contains(z.Key)).Select(z => (z.Key, z.N)))
            .Where(k => k.Item2 > 0 || k.Item1 == kat).ToList();
        if (!string.IsNullOrWhiteSpace(kat)) { vm.Kategorie = kat; basis = basis.Where(d => d.Kategorie == kat); }
        if (!string.IsNullOrWhiteSpace(q))
        {
            vm.Suche = q.Trim();
            var muster = "%" + vm.Suche.Replace("\\", "").Replace("%", "").Replace("_", "") + "%";
            basis = basis.Where(d => EF.Functions.ILike(d.Titel, muster));
        }
        vm.Liste = await basis.OrderByDescending(d => d.ErstelltAm).Take(300).ToListAsync();
        return View(vm);
    }

    private static readonly Dictionary<string, string> ErlaubteTypen = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png",
    };

    [HttpPost("dokumente/senden")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> DokumentSenden(int objekt, IFormFile? datei, string? titel, [FromServices] Baudorf.Shared.Storage.IDateiSpeicher speicher)
    {
        if (!await zugang.DarfAsync(User, objekt)) return NotFound();
        var ext = Path.GetExtension(datei?.FileName ?? "");
        if (datei is null || datei.Length == 0 || datei.Length > 15 * 1024 * 1024 || !ErlaubteTypen.TryGetValue(ext, out var typ) || !await SignaturPasstAsync(datei, typ))
        {
            TempData["Hinweis"] = Sprache.T("Bitte eine PDF-, JPG- oder PNG-Datei bis 15 MB wählen.", "Please choose a PDF, JPG or PNG file up to 15 MB.");
            return RedirectToAction(nameof(Dokumente));
        }
        var name = string.IsNullOrWhiteSpace(titel) ? Path.GetFileNameWithoutExtension(datei.FileName) : titel.Trim();
        name = new string(name.Where(c => !char.IsControl(c)).ToArray());
        name = name[..Math.Min(name.Length, 160)];
        var pfad = $"objekte/{objekt}/kunde/{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        await using (var s = datei.OpenReadStream()) await speicher.SpeichernAsync(s, pfad, typ, HttpContext.RequestAborted);
        db.Dokumente.Add(new Dokument { ObjektId = objekt, Titel = name, Kategorie = "Von Ihnen", Pfad = pfad, ContentType = typ, Groesse = datei.Length });
        var knopf = Vormerken(EingangArten.Dokument, await db.Objekte.FindAsync(objekt), name, null);
        await db.SaveChangesAsync();
        await BenachrichtigenAsync("Property Care: Dokument aus dem Kundenbereich",
            $"<p><strong>{E(Name)}</strong> hat das Dokument <strong>{E(name)}</strong> hochgeladen.</p>" + knopf);
        TempData["Hinweis"] = Sprache.T("Danke, das Dokument ist bei uns angekommen.", "Thank you, the document has been received.");
        return RedirectToAction(nameof(Dokumente), new { kat = "Von Ihnen" });
    }

    /// <summary>Dateiinhalt muss zur Endung passen (Magic Bytes), damit nichts anderes als Dokument durchgeht.</summary>
    private static async Task<bool> SignaturPasstAsync(IFormFile f, string typ)
    {
        var kopf = new byte[8];
        await using var s = f.OpenReadStream();
        var n = await s.ReadAtLeastAsync(kopf, kopf.Length, throwOnEndOfStream: false);
        if (n < 4) return false;
        return typ switch
        {
            "application/pdf" => kopf[0] == 0x25 && kopf[1] == 0x50 && kopf[2] == 0x44 && kopf[3] == 0x46,
            "image/jpeg" => kopf[0] == 0xFF && kopf[1] == 0xD8 && kopf[2] == 0xFF,
            "image/png" => kopf[0] == 0x89 && kopf[1] == 0x50 && kopf[2] == 0x4E && kopf[3] == 0x47,
            _ => false,
        };
    }

    [HttpGet("schluessel")]
    public async Task<IActionResult> Schluessel()
    {
        ViewData["Nav"] = "schluessel";
        var ids = await zugang.Objekte(User).Select(o => o.Id).ToListAsync();
        var vm = new SchluesselVm
        {
            Saetze = await db.SchluesselSaetze.AsNoTracking().Include(s => s.Objekt).Where(s => ids.Contains(s.ObjektId))
                .OrderBy(s => s.ObjektId).ThenBy(s => s.Reihenfolge).ToListAsync(),
            Protokoll = await db.Schluessel.AsNoTracking().Include(s => s.Objekt).Where(s => ids.Contains(s.ObjektId))
                .OrderByDescending(s => s.Zeitpunkt).Take(100).ToListAsync(),
        };
        return View(vm);
    }

    [HttpGet("wartung")]
    public async Task<IActionResult> Wartung(int? objekt)
    {
        ViewData["Nav"] = "wartung";
        var objekte = await ObjekteAsync();
        if (objekte.Count == 0) return RedirectToAction(nameof(Index));
        var o = objekte.FirstOrDefault(x => x.Id == objekt) ?? objekte[0];
        var vm = new WartungVm { Objekte = objekte, Objekt = o };
        var heute = DateTime.UtcNow.Date;

        foreach (var b in await db.Besuche.AsNoTracking().Where(b => b.ObjektId == o.Id && b.GeplantAm >= heute && !db.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht)).OrderBy(b => b.GeplantAm).Take(3).ToListAsync())
            vm.Anstehend.Add(new(b.GeplantAm, false, Sprache.T("Kontrollgang nach Plan", "Scheduled inspection"),
                $"{Anzeige.Uhrzeit(b.GeplantAm)} {Sprache.T("Uhr", "")} · {b.Durch}".Replace("  ", " "), Sprache.T("Besuch", "Visit"), "visit", null, b));
        foreach (var h in await Hinweisliste.AsNoTracking().Where(h => h.ObjektId == o.Id && h.Status == HinweisStatus.Offen && h.Art == HinweisArt.Empfehlung).ToListAsync())
            vm.Anstehend.Add(new(h.AngebotAm ?? h.ErstelltAm, false, h.Titel,
                (h.AngebotVon is null ? "" : h.AngebotVon + " · ") + Sprache.T("nach Ihrer Freigabe", "after your approval"),
                Sprache.T("Freigabe erbeten", "Approval requested"), "warn", $"/kundenbereich/hinweise?id={h.Id}", null));
        foreach (var w in await db.Wartungen.AsNoTracking().Where(w => w.ObjektId == o.Id && w.Status != WartungsStatus.Erledigt).ToListAsync())
            vm.Anstehend.Add(new(w.Datum, w.Status == WartungsStatus.InPlanung, w.Titel, w.Text, w.Status switch
            {
                WartungsStatus.Bestaetigt => Sprache.T("Termin bestätigt", "Confirmed"),
                WartungsStatus.InPlanung => Sprache.T("In Planung", "Being planned"),
                _ => Sprache.T("Geplant", "Scheduled"),
            }, w.Status switch { WartungsStatus.Bestaetigt => "ok", WartungsStatus.InPlanung => "plan", _ => "muted" }, null, null));
        vm.Anstehend = vm.Anstehend.OrderBy(a => a.Datum).ToList();
        vm.Erledigt = await db.Wartungen.AsNoTracking().Where(w => w.ObjektId == o.Id && w.Status == WartungsStatus.Erledigt)
            .OrderByDescending(w => w.Datum).Take(5).ToListAsync();
        vm.Anlagen = await db.Anlagen.AsNoTracking().Where(a => a.ObjektId == o.Id).OrderBy(a => a.Reihenfolge).ToListAsync();
        return View(vm);
    }

    [HttpPost("wartung/wunsch")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> WartungWunsch(int objekt, string? text)
    {
        var o = await zugang.Objekte(User).AsNoTracking().FirstOrDefaultAsync(x => x.Id == objekt);
        if (o is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim()[..Math.Min(text.Trim().Length, 2000)];
            var knopf = Vormerken(EingangArten.Wartungswunsch, o, null, t);
            await db.SaveChangesAsync();
            await BenachrichtigenAsync($"Property Care: Wartungswunsch ({o.Bezeichnung} {o.Ort})",
                $"<p><strong>{E(Name)}</strong> ({E(User.FindFirst("email")?.Value)}):</p><p style=\"white-space:pre-wrap\">{E(t)}</p>" + knopf);
            TempData["Hinweis"] = Sprache.T("Danke, wir planen Ihren Wunsch ein und melden uns.", "Thank you, we will plan your request and get back to you.");
        }
        return RedirectToAction(nameof(Wartung), new { objekt });
    }

    [HttpGet("mehr")]
    public async Task<IActionResult> Mehr()
    {
        ViewData["Nav"] = "mehr";
        ViewData["Objekte"] = await ObjekteAsync();
        return View();
    }

    [HttpPost("besuch/{id:int}/wunsch")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> BesuchWunsch(int id, string? text, string? zurueck)
    {
        var b = await db.Besuche.Include(x => x.Objekt).FirstOrDefaultAsync(x => x.Id == id);
        if (b is null || !await zugang.DarfAsync(User, b.ObjektId)) return NotFound();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var neu = text.Trim()[..Math.Min(text.Trim().Length, 500)];
            var alle = string.IsNullOrEmpty(b.KundenWunsch) ? neu : b.KundenWunsch + "\n" + neu;
            b.KundenWunsch = alle.Length > 2000 ? alle[..2000] : alle;
            var knopf = Vormerken(EingangArten.Besuchswunsch, b.Objekt, null, neu, ("Besuch am", b.GeplantAm.ToString("dd.MM.yyyy")));
            await db.SaveChangesAsync();
            await BenachrichtigenAsync($"Property Care: Wunsch zum Besuch am {b.GeplantAm:dd.MM.yyyy}",
                $"<p><strong>{E(Name)}</strong> ({E(b.Objekt.Bezeichnung)} {E(b.Objekt.Ort)}):</p><p style=\"white-space:pre-wrap\">{E(neu)}</p>" + knopf);
            TempData["Hinweis"] = Sprache.T("Ihr Wunsch wurde zum Besuch hinzugefügt.", "Your request has been added to the visit.");
        }
        return LocalRedirect(Url.IsLocalUrl(zurueck) ? zurueck! : "/kundenbereich");
    }

    [HttpPost("anliegen")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("kunde")]
    public async Task<IActionResult> Anliegen(string? text, string? zurueck)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim()[..Math.Min(text.Trim().Length, 3000)];
            var knopf = Vormerken(EingangArten.Anliegen, null, null, t);
            await db.SaveChangesAsync();
            await BenachrichtigenAsync("Property Care: Anliegen aus dem Kundenbereich",
                $"<p><strong>{E(Name)}</strong> ({E(User.FindFirst("email")?.Value)}):</p><p style=\"white-space:pre-wrap\">{E(t)}</p>" + knopf);
            TempData["Hinweis"] = Sprache.T("Danke, Ihr Anliegen ist bei uns angekommen.", "Thank you, your request has been received.");
        }
        return LocalRedirect(Url.IsLocalUrl(zurueck) ? zurueck! : "/kundenbereich");
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    /// <summary>Nachricht der angemeldeten Person fürs CRM vormerken (gespeichert mit dem nächsten SaveChanges). Gibt den Knopf für die E-Mail zurück.</summary>
    private string Vormerken(string art, Objekt? o, string? betreff, string? text, params (string Name, string Wert)[] felder)
    {
        var d = new EingangDaten
        {
            Art = art, Name = Name, Email = User.FindFirst("email")?.Value,
            Betreff = betreff ?? (o is null ? null : $"{o.Bezeichnung}, {o.Ort}"), Nachricht = text, Sprache = Sprache.Code,
        }.Feld("Objekt", o is null ? null : $"{o.Bezeichnung}, {o.Ort}");
        foreach (var (n, w) in felder) d.Feld(n, w);
        db.EingangVormerken(d);
        return crm.Value.MailKnopf(d.Schluessel);
    }

    private async Task BenachrichtigenAsync(string betreff, string html)
    {
        try { await mail.SendAsync(emailOptions.Value.NotifyTo, betreff, html); }
        catch (Exception ex) { logger.LogError(ex, "Benachrichtigung fehlgeschlagen: {Betreff}", betreff); }
    }
}
