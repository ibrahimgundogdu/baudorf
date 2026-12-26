using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

/// <summary>Blog von baudorf.de ("Aktuelles"). Schreibt direkt in die Datenbank der Website.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/blog")]
public class BeitraegeController(ApplicationDbContext db, WebStatus web, ILogger<BeitraegeController> logger) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        View(await db.BlogPosts.AsNoTracking().OrderByDescending(b => b.PublishedAt ?? b.CreatedAt).ThenByDescending(b => b.Id).ToListAsync());

    [HttpGet("neu")]
    public async Task<IActionResult> Neu() => await FormularAsync(new BeitragForm());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var b = await db.BlogPosts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (b is null) return NotFound();
        return await FormularAsync(new BeitragForm
        {
            Id = b.Id, Stand = Stand(b), Titel = b.Titel, Slug = b.Slug, Excerpt = b.Excerpt, Body = b.Body, CoverUrl = b.CoverUrl, Kategorie = b.Kategorie, Tags = b.Tags,
            MetaTitle = b.MetaTitle, MetaDescription = b.MetaDescription, IstVeroeffentlicht = b.IstVeroeffentlicht, Datum = Tag(b)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });
    }

    private async Task<IActionResult> FormularAsync(BeitragForm f)
    {
        f.Kategorien = await db.BlogPosts.Where(b => b.Kategorie != null && b.Kategorie != "").Select(b => b.Kategorie!).Distinct().OrderBy(k => k).ToListAsync();
        if (f.Id != 0)
        {
            var b = await db.BlogPosts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == f.Id);
            f.Seite = b is { IstVeroeffentlicht: true } ? web.Seite(b) : null;
        }
        return View("Formular", f);
    }

    [HttpPost("neu"), HttpPost("{id:int}"), RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Speichern(int id, BeitragForm f)
    {
        f.Id = id;
        var b = id == 0 ? new BlogPost() : await db.BlogPosts.FirstOrDefaultAsync(x => x.Id == id);
        if (b is null) return NotFound();

        DateOnly? datum = null;
        if (Leer(f.Datum) is { } d)
        {
            if (DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) && t.Year >= 1990 && t <= Zeit.Heute) datum = t;
            else ModelState.AddModelError(nameof(f.Datum), T("Bitte ein Datum wählen, das nicht in der Zukunft liegt."));
        }
        // Nur Bilder der eigenen Mediathek; das bisherige Bild darf bleiben.
        var bild = Leer(f.CoverUrl);
        if (bild is not null && bild != b.CoverUrl && !await db.MediaAssets.AnyAsync(m => m.Url == bild))
            ModelState.AddModelError(nameof(f.CoverUrl), T("Bitte ein Bild aus der Mediathek wählen oder hochladen."));
        if (id != 0 && f.Stand != Stand(b))
            ModelState.AddModelError("", T("Dieser Beitrag wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        if (!ModelState.IsValid) return await FormularAsync(f);

        b.Titel = f.Titel!.Trim();
        b.Slug = await FreierSlugAsync(Leer(f.Slug) ?? b.Titel, id);
        b.Excerpt = Leer(f.Excerpt); b.CoverUrl = bild; b.Kategorie = Leer(f.Kategorie); b.Tags = Leer(f.Tags);
        // Unverändert abgeschickter Text bleibt Zeichen für Zeichen, wie er ist.
        if (Zeilen(f.Body) != Zeilen(b.Body)) b.Body = WebHtml.Saeubern(f.Body);
        b.MetaTitle = Leer(f.MetaTitle); b.MetaDescription = Leer(f.MetaDescription);
        b.IstVeroeffentlicht = f.IstVeroeffentlicht;
        // Die Website zeigt das Datum in UTC: Mittag, damit überall derselbe Tag steht.
        if (datum != Tag(b)) b.PublishedAt = datum is null ? null : new DateTimeOffset(datum.Value.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        if (b.IstVeroeffentlicht) b.PublishedAt ??= DateTimeOffset.UtcNow;
        if (id == 0) { b.CreatedAt = DateTimeOffset.UtcNow; db.BlogPosts.Add(b); }
        await db.SaveChangesAsync();
        logger.LogInformation("Blogbeitrag {Id} gespeichert von {Person}.", b.Id, Ich);
        Hinweis(b.IstVeroeffentlicht ? "Gespeichert. Der Beitrag ist auf der Website." : "Gespeichert. Der Beitrag ist noch nicht auf der Website.");
        return LocalRedirect($"/web/blog/{b.Id}");
    }

    /// <summary>Löscht den Beitrag. Das Titelbild bleibt in der Mediathek, es kann woanders verwendet sein.</summary>
    [HttpPost("{id:int}/loeschen")]
    public async Task<IActionResult> Loeschen(int id)
    {
        var b = await db.BlogPosts.FirstOrDefaultAsync(x => x.Id == id);
        if (b is null) return NotFound();
        db.BlogPosts.Remove(b);
        await db.SaveChangesAsync();
        logger.LogInformation("Blogbeitrag {Id} gelöscht von {Person}.", id, Ich);
        Hinweis("Beitrag gelöscht.");
        return LocalRedirect("/web/blog");
    }

    private static DateOnly? Tag(BlogPost b) => b.PublishedAt is { } p ? DateOnly.FromDateTime(p.UtcDateTime) : null;

    /// <summary>Fingerabdruck des gespeicherten Inhalts: Beiträge haben kein Änderungsdatum.</summary>
    private static string Stand(BlogPost b) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
        new object?[] { b.Titel, b.Slug, b.Excerpt, b.Body, b.CoverUrl, b.Kategorie, b.Tags, b.MetaTitle, b.MetaDescription, b.IstVeroeffentlicht, b.PublishedAt?.UtcTicks }))))[..16];

    private static string Zeilen(string? s) => (s ?? "").Replace("\r\n", "\n").Trim();

    private async Task<string> FreierSlugAsync(string aus, int id)
    {
        var basis = SlugHelper.Generate(aus) is { Length: > 0 } s ? s : "beitrag";
        var slug = basis;
        for (var i = 2; await db.BlogPosts.AnyAsync(b => b.Slug == slug && b.Id != id); i++) slug = $"{basis}-{i}";
        return slug;
    }
}
