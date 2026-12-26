using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Fotos und Videos von baudorf.de verwalten. Hochgeladen wird über <see cref="WebMediathekController"/>.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/medien")]
public class MedienController(ApplicationDbContext db, WebMedien medien, WebAblage ablage, IStorageService speicher, ILogger<MedienController> logger) : CrmController
{
    private const int JeSeite = 24;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string? filter, int seite = 1, CancellationToken ct = default)
    {
        var (alle, ohne) = await medien.AlleAsync(ct);
        IEnumerable<Medium> m = filter switch
        {
            "fotos" => alle.Where(x => !x.Video),
            "videos" => alle.Where(x => x.Video),
            "unbenutzt" => alle.Where(x => x.Orte.Count == 0),
            "fehlt" => alle.Where(x => x.Fehlt),
            _ => alle,
        };
        if (Leer(q) is { } s)
            m = m.Where(x => new[] { x.Name, x.Datei.Alt }.Concat(x.Orte.Select(o => o.Titel)).Any(t => t?.Contains(s, StringComparison.CurrentCultureIgnoreCase) == true));
        var treffer = m.ToList();
        var seiten = Math.Max(1, (treffer.Count + JeSeite - 1) / JeSeite);
        seite = Math.Clamp(seite, 1, seiten);
        return View(new MedienVm(treffer.Skip((seite - 1) * JeSeite).Take(JeSeite).ToList(), filter is "fotos" or "videos" or "unbenutzt" or "fehlt" ? filter : "alle", Leer(q), seite, seiten,
            alle.Count, alle.Count(x => !x.Video), alle.Count(x => x.Video), alle.Count(x => x.Orte.Count == 0), alle.Count(x => x.Fehlt), ohne.Count));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct) => await medien.FindeAsync(id, ct) is { } m ? View(m) : NotFound();

    [HttpPost("{id:int}/beschreibung")]
    public async Task<IActionResult> Beschreibung(int id, string? text)
    {
        if (await db.MediaAssets.FindAsync(id) is not { } m) return NotFound();
        if (Leer(text) is { Length: > 200 }) Fehler("Die Beschreibung darf höchstens 200 Zeichen lang sein.");
        else
        {
            m.Alt = Leer(text);
            await db.SaveChangesAsync();
            Hinweis("Gespeichert.");
        }
        return LocalRedirect($"/web/medien/{id}");
    }

    [HttpPost("{id:int}/ersetzen"), RequestSizeLimit(WebMediathekController.MaxAnfrage)]
    public async Task<IActionResult> Ersetzen(int id, IFormFile? foto, CancellationToken ct)
    {
        if (await db.MediaAssets.FindAsync([id], ct) is not { } m) return NotFound();
        var art = await WebAblage.ErkennenAsync(foto, ct);
        if (art is null || art != Dateiart.VonUrl(m.Url)) return BadRequest(T("Die neue Datei muss dasselbe Format haben wie die alte."));
        try { await ablage.ErsetzenAsync(m, foto!, art, ct); }
        catch (VideoFehler e) { return BadRequest(T(e.Message)); }
        logger.LogInformation("Medium {Url} ersetzt von {Person}.", m.Url, Ich);
        Hinweis("Ersetzt. Wer die Website gerade erst besucht hat, sieht bis zu einer Stunde lang noch die alte Datei.");
        return NoContent();
    }

    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id, CancellationToken ct)
    {
        if (await medien.FindeAsync(id, ct) is not { } m) return NotFound();
        if (m.Orte.Count > 0)
        {
            Fehler("Diese Datei wird auf der Website verwendet. Bitte sie zuerst dort entfernen.");
            return LocalRedirect($"/web/medien/{id}");
        }
        // Erst der Eintrag, dann die Datei: bricht es dazwischen ab, bleibt nur eine Datei ohne Eintrag, die sich wieder aufnehmen lässt.
        db.MediaAssets.Remove(m.Datei);
        await db.SaveChangesAsync(ct);
        await speicher.DeleteAsync(m.Datei.Url, CancellationToken.None);
        logger.LogInformation("Medium {Url} gelöscht von {Person}.", m.Datei.Url, Ich);
        Hinweis("Gelöscht.");
        return LocalRedirect("/web/medien");
    }

    /// <summary>Dateien, die im Speicher liegen, aber keinen Eintrag haben (z. B. die ersten Videos der Startseite).</summary>
    [HttpPost("aufnehmen")]
    public async Task<IActionResult> Aufnehmen(CancellationToken ct)
    {
        var typen = new FileExtensionContentTypeProvider();
        var (_, ohne) = await medien.AlleAsync(ct);
        db.MediaAssets.AddRange(ohne.Select(d => new MediaAsset
        {
            Url = d.Url, FileName = Path.GetFileName(d.Url), SizeBytes = d.SizeBytes, CreatedAt = d.Modified.ToUniversalTime(),
            ContentType = typen.TryGetContentType(d.Url, out var t) ? t : null,
        }));
        await db.SaveChangesAsync(ct);
        TempData["Hinweis"] = TF("{0} Dateien aufgenommen.", ohne.Count);
        return LocalRedirect("/web/medien");
    }
}
