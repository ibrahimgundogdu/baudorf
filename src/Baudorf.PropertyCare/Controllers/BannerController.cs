using Baudorf.PropertyCare.Services;
using Microsoft.AspNetCore.Mvc;

namespace Baudorf.PropertyCare.Controllers;

/// <summary>Öffentliche Fotos der aktiven Startseiten-Banner (aus dem privaten Speicher).</summary>
public class BannerController(HeroBanner banner) : Controller
{
    [HttpGet("/img/banner/{bild:guid}/{groesse:int}.jpg")]
    public async Task<IActionResult> Bild(Guid bild, int groesse)
    {
        var datei = await banner.BildAsync(bild, groesse, HttpContext.RequestAborted);
        if (datei is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable"; // neue Fotos bekommen eine neue Id
        return File(datei, "image/jpeg");
    }
}
