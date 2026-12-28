using Baudorf.PropertyCare.Data;
using Baudorf.PropertyCare.Services;
using Baudorf.Shared.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.PropertyCare.Controllers;

/// <summary>Auslieferung geschützter Dateien, nur mit Freigabe für das jeweilige Objekt.</summary>
[Authorize(Policy = Rollen.PolicyKunde)]
[Route("dateien")]
public class DateienController(PcDbContext db, Kundenzugang zugang, IDateiSpeicher speicher) : Controller
{
    [HttpGet("foto/{id:int}")]
    public async Task<IActionResult> Foto(int id)
    {
        var f = await db.Fotos.AsNoTracking().Where(x => x.Id == id && x.Bericht.Veroeffentlicht)
            .Select(x => new { Pfad = x.VorschauPfad ?? x.Pfad, x.Bericht.ObjektId }).FirstOrDefaultAsync();
        return f is null || !await zugang.DarfAsync(User, f.ObjektId) ? NotFound() : await SendenAsync(f.Pfad, null);
    }

    [HttpGet("video/{id:int}")]
    public async Task<IActionResult> Video(int id)
    {
        var f = await db.Fotos.AsNoTracking().Where(x => x.Id == id && x.Video && x.Bericht.Veroeffentlicht)
            .Select(x => new { x.Pfad, x.Bericht.ObjektId }).FirstOrDefaultAsync();
        return f is null || !await zugang.DarfAsync(User, f.ObjektId) ? NotFound() : await SendenAsync(f.Pfad, null);
    }

    [HttpGet("titelbild/{objektId:int}")]
    public async Task<IActionResult> Titelbild(int objektId)
    {
        var o = await zugang.Objekte(User).Where(x => x.Id == objektId).Select(x => x.TitelbildPfad).FirstOrDefaultAsync();
        return o is null ? NotFound() : await SendenAsync(o, null);
    }

    [HttpGet("dokument/{id:int}")]
    public async Task<IActionResult> Dokument(int id)
    {
        var d = await db.Dokumente.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Veroeffentlicht);
        if (d is null || !await zugang.DarfAsync(User, d.ObjektId)) return NotFound();
        return await SendenAsync(d.Pfad, d.Titel + Path.GetExtension(d.Pfad));
    }

    private async Task<IActionResult> SendenAsync(string schluessel, string? downloadName)
    {
        var datei = await (schluessel.EndsWith(".mp4") ? speicher.OeffnenSuchbarAsync(schluessel, HttpContext.RequestAborted) : speicher.OeffnenAsync(schluessel, HttpContext.RequestAborted));
        if (datei is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=3600";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        // FileStreamResult schließt den Stream nach dem Senden
        return downloadName is null
            ? File(datei.Inhalt, datei.ContentType, enableRangeProcessing: datei.Inhalt.CanSeek)
            : File(datei.Inhalt, datei.ContentType, downloadName);
    }
}
