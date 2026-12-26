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

/// <summary>Mediathek der Website: Auswahl für Immobilien und Blog, einzelne Fotos hochladen.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/mediathek")]
public class WebMediathekController(ApplicationDbContext db, WebAblage ablage, WebStatus web) : CrmController
{
    private const int Seite = 48;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int ab = 0, bool bilder = false)
    {
        var m = db.MediaAssets.AsNoTracking();
        if (Leer(q) is { } s) { var muster = SearchPattern.Contains(s); m = m.Where(x => (x.FileName != null && EF.Functions.ILike(x.FileName, muster)) || (x.Alt != null && EF.Functions.ILike(x.Alt, muster)) || (x.Titel != null && EF.Functions.ILike(x.Titel, muster))); }
        if (bilder) m = m.Where(x => x.ContentType == null || !x.ContentType.StartsWith("video/"));
        var liste = await m.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip(Math.Max(0, ab)).Take(Seite + 1).ToListAsync();
        return Json(new { mehr = liste.Count > Seite, medien = liste.Take(Seite).Select(Daten) });
    }

    [HttpPost(""), RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> Hochladen(IFormFile? foto, CancellationToken ct) =>
        await WebAblage.IstJpegAsync(foto, ct)
            ? Json(Daten(await ablage.HochladenAsync(foto!, null, ct)))
            : BadRequest(T("Das Foto konnte nicht gelesen werden. Bitte ein anderes Bild wählen."));

    private object Daten(MediaAsset x) =>
        new { id = x.Id, url = x.Url, bild = web.Bild(x.Url), name = x.FileName ?? x.Alt ?? "", video = UploadValidation.IsVideoExtension(x.Url.Split('?')[0]) };
}
