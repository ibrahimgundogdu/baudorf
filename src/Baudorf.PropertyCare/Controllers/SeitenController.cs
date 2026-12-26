using Baudorf.PropertyCare.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Baudorf.PropertyCare.Controllers;

/// <summary>Öffentliche Seiten. Inhalte kommen aus <see cref="Inhalte"/>, die Banner der Startseite aus der Datenbank.</summary>
public class SeitenController(IOptions<SiteOptions> site, IOptions<Baudorf.Shared.Security.TurnstileOptions> turnstile, HeroBanner banner) : Controller
{
    [HttpGet("/")]
    public async Task<IActionResult> Start()
    {
        ViewData["TurnstileSiteKey"] = turnstile.Value.Enabled ? turnstile.Value.SiteKey : null;
        return View(await banner.AktiveAsync());
    }

    [HttpGet("/leistungen")] public IActionResult Leistungen() => View();

    [HttpGet("/leistungen/{slug}")]
    public IActionResult Leistung(string slug)
    {
        var l = Inhalte.Leistung(slug);
        return l is null ? NotFound() : View(l);
    }

    [HttpGet("/mandate")] public IActionResult Mandate() => View();
    [HttpGet("/ablauf")] public IActionResult Ablauf() => View();
    [HttpGet("/ueber-uns")] public IActionResult UeberUns() => View();
    [HttpGet("/faq")] public IActionResult Faq() => View();

    [HttpGet("/ratgeber")] public IActionResult Ratgeber() => View();

    [HttpGet("/ratgeber/{slug}")]
    public IActionResult Artikel(string slug)
    {
        var a = Inhalte.Artikel(slug);
        return a is null ? NotFound() : View(a);
    }

    [HttpGet("/impressum")] public IActionResult Impressum() => View();
    [HttpGet("/datenschutz")] public IActionResult Datenschutz() => View();
    [HttpGet("/vertragsbedingungen")] public IActionResult Vertragsbedingungen() => View();

    [HttpGet("/fehler")]
    public IActionResult Fehler(int? code)
    {
        if (HttpContext.Features.Get<IExceptionHandlerPathFeature>() is { } ex)
            HttpContext.RequestServices.GetRequiredService<ILogger<SeitenController>>().LogError(ex.Error, "Fehler bei {Pfad}", ex.Path);
        Response.StatusCode = code ?? 500;
        return View(code ?? 500);
    }

    [HttpGet("/robots.txt")]
    public ContentResult Robots() => Content(
        $"User-agent: *\nDisallow: /kundenbereich\nDisallow: /konto\nDisallow: /dateien\nSitemap: {site.Value.BaseUrl.TrimEnd('/')}/sitemap.xml\n", "text/plain");

    [HttpGet("/sitemap.xml")]
    public ContentResult Sitemap()
    {
        var b = site.Value.BaseUrl.TrimEnd('/');
        var pfade = new List<string> { "/", "/leistungen", "/mandate", "/ablauf", "/ueber-uns", "/ratgeber", "/faq", "/kontakt", "/impressum", "/datenschutz" };
        pfade.AddRange(Inhalte.Leistungen.Select(l => "/leistungen/" + l.Slug));
        pfade.AddRange(Inhalte.Ratgeber.Select(a => "/ratgeber/" + a.Slug));
        var sb = new System.Text.StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\" xmlns:xhtml=\"http://www.w3.org/1999/xhtml\">\n");
        foreach (var p in pfade)
        {
            var de = b + p;
            var en = b + "/en" + (p == "/" ? "" : p);
            foreach (var loc in new[] { de, en })
                sb.Append($"<url><loc>{loc}</loc><xhtml:link rel=\"alternate\" hreflang=\"de\" href=\"{de}\"/><xhtml:link rel=\"alternate\" hreflang=\"en\" href=\"{en}\"/></url>\n");
        }
        sb.Append("</urlset>");
        return Content(sb.ToString(), "application/xml");
    }
}
