using Baudorf.PropertyCare.Data;
using Baudorf.PropertyCare.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.PropertyCare.Controllers;

/// <summary>Auslieferung geschützter Dateien, nur mit Freigabe für das jeweilige Objekt.</summary>
[Authorize(Policy = Rollen.PolicyKunde)]
[Route("dateien")]
public class DateienController(PcDbContext db, Kundenzugang zugang, Dateiablage ablage) : Controller
{
    private static readonly FileExtensionContentTypeProvider Typen = new();

    [HttpGet("foto/{id:int}")]
    public async Task<IActionResult> Foto(int id)
    {
        var f = await db.Fotos.AsNoTracking().Where(x => x.Id == id && x.Bericht.Veroeffentlicht)
            .Select(x => new { x.Pfad, x.Bericht.ObjektId }).FirstOrDefaultAsync();
        return f is null || !await zugang.DarfAsync(User, f.ObjektId) ? NotFound() : Senden(f.Pfad, null);
    }

    [HttpGet("titelbild/{objektId:int}")]
    public async Task<IActionResult> Titelbild(int objektId)
    {
        var o = await zugang.Objekte(User).Where(x => x.Id == objektId).Select(x => x.TitelbildPfad).FirstOrDefaultAsync();
        return o is null ? NotFound() : Senden(o, null);
    }

    [HttpGet("dokument/{id:int}")]
    public async Task<IActionResult> Dokument(int id)
    {
        var d = await db.Dokumente.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (d is null || !await zugang.DarfAsync(User, d.ObjektId)) return NotFound();
        return Senden(d.Pfad, d.Titel + Path.GetExtension(d.Pfad));
    }

    private IActionResult Senden(string relativ, string? downloadName)
    {
        var pfad = ablage.Absolut(relativ);
        if (pfad is null || !System.IO.File.Exists(pfad)) return NotFound();
        if (!Typen.TryGetContentType(pfad, out var typ)) typ = "application/octet-stream";
        Response.Headers.CacheControl = "private, max-age=3600";
        return downloadName is null
            ? PhysicalFile(pfad, typ)
            : PhysicalFile(pfad, typ, downloadName);
    }
}
