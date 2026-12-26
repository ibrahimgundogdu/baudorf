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

/// <summary>Banner der Startseite von baudorf-propertycare.de: Foto, Texte, Reihenfolge, an und aus.</summary>
[Authorize(Policy = CrmRollen.PolicyCare)]
[Route("care/banner")]
public class CareBannerController(PcDbContext db, IDateiSpeicher speicher, ILogger<CareBannerController> logger) : CrmController
{
    /// <summary>Erlaubte Ziele des zweiten Knopfs (Seiten der Website Baudorf.PropertyCare).</summary>
    public static readonly (string Pfad, string Name)[] Ziele =
    [
        ("#leistungen", "Startseite, Abschnitt Leistungen"), ("/leistungen", "Alle Leistungen"),
        ("/leistungen/nachlassbetreuung", "Immobilien-Nachlassbetreuung"), ("/leistungen/leerstand-abwesenheit", "Leerstand & Abwesenheit"),
        ("/leistungen/angehoerige", "Immobilienfürsorge für Angehörige"), ("/leistungen/neubau-bautraeger", "Neubauwohnungen & Bauträger"),
        ("/leistungen/auszug-express", "Wohnungsübergabe & Auszug Express"),
        ("/mandate", "Mandate"), ("/ablauf", "Ablauf"), ("/ueber-uns", "Über uns"), ("/kontakt", "Kontakt"),
    ];

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await AlleAsync());

    private Task<List<Banner>> AlleAsync() => db.Banner.OrderBy(b => b.Reihenfolge).ThenBy(b => b.Id).ToListAsync();

    public static string? BildUrl(Banner b, int groesse) => b.BildId is Guid g ? $"/care/banner/{b.Id}/bild/{groesse}?v={g:N}" : b.Standardbild is null ? null : $"/img/care-{b.Standardbild}.webp";

    [HttpGet("neu")]
    public async Task<IActionResult> Neu()
    {
        if (await db.Banner.CountAsync() < Banner.MaxAnzahl) return View("Bearbeiten", new CareBannerForm());
        Fehler(TF("Mehr als {0} Banner sind nicht möglich. Bitte zuerst eines löschen.", Banner.MaxAnzahl));
        return LocalRedirect("/care/banner");
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var b = await db.Banner.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return b is null ? NotFound() : View(new CareBannerForm
        {
            Id = b.Id, ReiterDe = b.ReiterDe, ReiterEn = b.ReiterEn, OberzeileDe = b.OberzeileDe, OberzeileEn = b.OberzeileEn, TitelDe = b.TitelDe, TitelEn = b.TitelEn,
            TextDe = b.TextDe, TextEn = b.TextEn, KnopfDe = b.KnopfDe, KnopfEn = b.KnopfEn, KnopfZusatzDe = b.KnopfZusatzDe, KnopfZusatzEn = b.KnopfZusatzEn, KnopfZiel = b.KnopfZiel,
            FokusX = b.FokusX, FokusY = b.FokusY, Aktiv = b.Aktiv, BildUrl = BildUrl(b, 1280), EigenesBild = b.BildId is not null, HatStandard = b.Standardbild is not null,
        });
    }

    /// <summary>Speichert Texte und, falls gewählt, das im Browser in drei Größen verkleinerte Foto.</summary>
    [HttpPost("speichern"), RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> Speichern(CareBannerForm f, IFormFile? bild800, IFormFile? bild1280, IFormFile? bild2000, int breite, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage);
        string titel = Zeilen(f.TitelDe), titelEn = Zeilen(f.TitelEn);
        if (titel.Count(c => c == '\n') > 1 || titelEn.Count(c => c == '\n') > 1) return BadRequest(T("Der Titel darf höchstens zwei Zeilen haben."));
        var ziel = Leer(f.KnopfZiel);
        if (ziel is not null && Ziele.All(z => z.Pfad != ziel)) return BadRequest(T("Bitte ein Ziel für den Knopf aus der Liste wählen."));
        if (ziel is not null && Leer(f.KnopfDe) is null) return BadRequest(T("Bitte den zweiten Knopf beschriften oder kein Ziel wählen."));

        var b = f.Id == 0 ? new Banner() : await db.Banner.FirstOrDefaultAsync(x => x.Id == f.Id, ct);
        if (b is null) return NotFound();
        if (f.Id == 0)
        {
            if (await db.Banner.CountAsync(ct) >= Banner.MaxAnzahl) return BadRequest(TF("Mehr als {0} Banner sind nicht möglich.", Banner.MaxAnzahl));
            b.Reihenfolge = (await db.Banner.MaxAsync(x => (int?)x.Reihenfolge, ct) ?? 0) + 1;
            db.Banner.Add(b);
        }

        IFormFile?[] dateien = [bild800, bild1280, bild2000];
        var neuesBild = dateien.Any(d => d is not null);
        if (f.Aktiv && !neuesBild && !b.HatBild) return BadRequest(T("Bitte zuerst ein Foto hochladen, dann kann das Banner auf die Website."));
        if (!f.Aktiv && b.Aktiv && !await db.Banner.AnyAsync(x => x.Aktiv && x.Id != b.Id, ct)) return BadRequest(T("Mindestens ein Banner muss sichtbar bleiben."));

        var alt = b.BildId;
        if (neuesBild)
        {
            foreach (var d in dateien) if (!await IstJpegAsync(d, ct)) return BadRequest(T("Das Foto konnte nicht gelesen werden. Bitte ein anderes Bild wählen."));
            if (breite is < 1280 or > 2000) return BadRequest(T("Das Foto ist zu klein. Es muss mindestens 1280 Pixel breit sein."));
            var id = Guid.NewGuid();
            try { for (var i = 0; i < dateien.Length; i++) { await using var s = dateien[i]!.OpenReadStream(); await speicher.SpeichernAsync(s, Banner.BildPfad(id, Banner.Groessen[i]), "image/jpeg", ct); } }
            catch { await BildLoeschenAsync(id); throw; }
            b.BildId = id;
            b.BildBreite = breite;
        }

        b.ReiterDe = f.ReiterDe.Trim(); b.ReiterEn = Leer(f.ReiterEn);
        b.OberzeileDe = f.OberzeileDe.Trim(); b.OberzeileEn = Leer(f.OberzeileEn);
        b.TitelDe = titel; b.TitelEn = Leer(titelEn);
        b.TextDe = f.TextDe.Trim(); b.TextEn = Leer(f.TextEn);
        b.KnopfDe = Leer(f.KnopfDe); b.KnopfEn = Leer(f.KnopfEn);
        b.KnopfZusatzDe = Leer(f.KnopfZusatzDe); b.KnopfZusatzEn = Leer(f.KnopfZusatzEn);
        b.KnopfZiel = ziel;
        b.FokusX = f.FokusX; b.FokusY = f.FokusY;
        b.Aktiv = f.Aktiv;
        Geaendert(b);
        try { await db.SaveChangesAsync(ct); }
        catch
        {
            if (neuesBild) await BildLoeschenAsync(b.BildId);
            throw;
        }
        if (neuesBild) await BildLoeschenAsync(alt);
        Hinweis(b.Aktiv ? "Gespeichert. Die Website zeigt die Änderung in etwa einer halben Minute." : "Gespeichert. Das Banner ist noch nicht auf der Website.");
        return Json(new { url = "/care/banner" });
    }

    [HttpPost("{id:int}/verschieben")]
    public async Task<IActionResult> Verschieben(int id, bool hoch)
    {
        var alle = await AlleAsync();
        var i = alle.FindIndex(b => b.Id == id);
        var j = hoch ? i - 1 : i + 1;
        if (i >= 0 && j >= 0 && j < alle.Count)
        {
            (alle[i], alle[j]) = (alle[j], alle[i]);
            for (var n = 0; n < alle.Count; n++) alle[n].Reihenfolge = n + 1;
            await db.SaveChangesAsync();
        }
        return LocalRedirect("/care/banner");
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        var b = await db.Banner.FirstOrDefaultAsync(x => x.Id == id);
        if (b is null) return NotFound();
        if (b.Standardbild is not null) Fehler("Das ursprüngliche Banner kann nur ausgeblendet, nicht gelöscht werden.");
        else if (b.Aktiv && !await db.Banner.AnyAsync(x => x.Aktiv && x.Id != id)) Fehler("Mindestens ein Banner muss sichtbar bleiben.");
        else
        {
            db.Banner.Remove(b);
            await db.SaveChangesAsync();
            await BildLoeschenAsync(b.BildId);
            Hinweis("Banner gelöscht.");
        }
        return LocalRedirect("/care/banner");
    }

    /// <summary>Eigenes Foto entfernen, das ursprüngliche Bild der Website gilt wieder.</summary>
    [HttpPost("{id:int}/standardbild")]
    public async Task<IActionResult> Standardbild(int id)
    {
        var b = await db.Banner.FirstOrDefaultAsync(x => x.Id == id && x.Standardbild != null);
        if (b is null) return NotFound();
        var alt = b.BildId;
        b.BildId = null; b.BildBreite = 0; b.FokusX = b.FokusY = 50;
        Geaendert(b);
        await db.SaveChangesAsync();
        await BildLoeschenAsync(alt);
        Hinweis("Das ursprüngliche Bild wird wieder gezeigt.");
        return LocalRedirect($"/care/banner/{id}");
    }

    [HttpGet("{id:int}/bild/{groesse:int}")]
    public async Task<IActionResult> Bild(int id, int groesse)
    {
        var bild = await db.Banner.Where(b => b.Id == id).Select(b => b.BildId).FirstOrDefaultAsync();
        var datei = bild is Guid g && Banner.Groessen.Contains(groesse) ? await speicher.OeffnenAsync(Banner.BildPfad(g, groesse), HttpContext.RequestAborted) : null;
        if (datei is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=86400";
        return File(datei.Inhalt, "image/jpeg");
    }

    private void Geaendert(Banner b)
    {
        b.GeaendertAm = DateTime.UtcNow;
        b.GeaendertVon = Ich[..Math.Min(Ich.Length, 120)];
    }

    private static string Zeilen(string? s) =>
        string.Join('\n', (s ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    private static async Task<bool> IstJpegAsync(IFormFile? f, CancellationToken ct)
    {
        if (f is null || f.Length is < 1000 or > 5 * 1024 * 1024) return false;
        var k = new byte[3];
        await using var s = f.OpenReadStream();
        return await s.ReadAtLeastAsync(k, 3, false, ct) == 3 && k[0] == 0xFF && k[1] == 0xD8 && k[2] == 0xFF;
    }

    private async Task BildLoeschenAsync(Guid? bild)
    {
        if (bild is not Guid g) return;
        foreach (var w in Banner.Groessen)
        {
            try { await speicher.LoeschenAsync(Banner.BildPfad(g, w)); }
            catch (Exception e) { logger.LogWarning(e, "Bannerbild {Bild} konnte nicht gelöscht werden.", g); }
        }
    }
}
