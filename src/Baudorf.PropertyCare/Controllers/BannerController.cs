using Baudorf.PropertyCare.Services;
using Microsoft.AspNetCore.Mvc;

namespace Baudorf.PropertyCare.Controllers;

/// <summary>Öffentliche Fotos der Website (Banner, Leistungen, Ratgeber, feste Plätze) aus dem privaten Speicher.</summary>
public class BannerController(HeroBanner banner, Inhaltsdienst inhalte, Baudorf.Shared.Storage.IDateiSpeicher speicher) : Controller
{
    [HttpGet("/img/banner/{bild:guid}/{groesse:int}.jpg")]
    public async Task<IActionResult> Bild(Guid bild, int groesse) => Ausliefern(await banner.BildAsync(bild, groesse, HttpContext.RequestAborted));

    [HttpGet("/img/foto/{foto:guid}/{groesse:int}.jpg")]
    public async Task<IActionResult> Foto(Guid foto, int groesse) => Ausliefern(await inhalte.FotoAsync(speicher, foto, groesse, HttpContext.RequestAborted));

    private IActionResult Ausliefern(byte[]? datei)
    {
        if (datei is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable"; // neue Fotos bekommen eine neue Id
        return File(datei, "image/jpeg");
    }
}
