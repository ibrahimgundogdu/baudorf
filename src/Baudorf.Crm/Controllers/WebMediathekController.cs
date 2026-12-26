using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Data;
using Baudorf.Web.Models;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Mediathek der Website: Auswahl für alle Formulare, einzelne Fotos und Videos hochladen.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/mediathek")]
public class WebMediathekController(ApplicationDbContext db, WebAblage ablage, WebStatus web) : CrmController
{
    private const int Seite = 48;
    public const long MaxAnfrage = UploadValidation.MaxVideoBytes + 1024 * 1024;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int ab = 0, bool bilder = false)
    {
        var m = db.MediaAssets.AsNoTracking();
        if (Leer(q) is { } s) { var muster = SearchPattern.Contains(s); m = m.Where(x => (x.FileName != null && EF.Functions.ILike(x.FileName, muster)) || (x.Alt != null && EF.Functions.ILike(x.Alt, muster)) || (x.Titel != null && EF.Functions.ILike(x.Titel, muster))); }
        if (bilder) m = m.Where(x => x.ContentType == null || !x.ContentType.StartsWith("video/"));
        var liste = await m.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip(Math.Max(0, ab)).Take(Seite + 1).ToListAsync();
        return Json(new { mehr = liste.Count > Seite, medien = liste.Take(Seite).Select(Daten) });
    }

    [HttpPost(""), RequestSizeLimit(MaxAnfrage)]
    public async Task<IActionResult> Hochladen(IFormFile? foto, CancellationToken ct)
    {
        if (await WebAblage.ErkennenAsync(foto, ct) is not { } art) return BadRequest(T("Diese Datei kann nicht verwendet werden. Möglich sind Fotos sowie Videos als MP4, MOV oder WebM bis 80 MB."));
        try { return Json(Daten(await ablage.HochladenAsync(foto!, art, null, ct))); }
        catch (VideoFehler e) { return BadRequest(T(e.Message)); }
    }

    private object Daten(MediaAsset x) =>
        new { id = x.Id, url = x.Url, bild = web.Bild(x.Url), name = x.FileName ?? x.Alt ?? "", video = UploadValidation.IsVideoExtension(x.Url.Split('?')[0]) };
}
