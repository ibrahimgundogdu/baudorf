using Baudorf.Crm.Models;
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

/// <summary>
/// Immobilien auf baudorf.de (Texte, Kennzahlen, Fotos, Sichtbarkeit). Das sind die Inserate der Website,
/// nicht die internen Objekte des CRM unter /objekte. Schreibt direkt in die Datenbank der Website.
/// </summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web/immobilien")]
public class InserateController(ApplicationDbContext db, IStorageService speicher, WebStatus web, ILogger<InserateController> logger) : CrmController
{
    private const int MaxFotos = 60;

    [HttpGet("")]
    public async Task<IActionResult> Index(string filter = "alle", string? q = null)
    {
        if (filter is not ("sichtbar" or "entwurf" or "geschuetzt" or "papierkorb")) filter = "alle";
        q = Leer(q);
        var alle = db.Properties.IgnoreQueryFilters().AsNoTracking();
        var aktiv = alle.Where(p => !p.IstGeloescht);
        var zeilen = filter switch
        {
            "sichtbar" => aktiv.Where(p => p.IstVeroeffentlicht),
            "entwurf" => aktiv.Where(p => !p.IstVeroeffentlicht),
            "geschuetzt" => aktiv.Where(p => p.IstOffMarket),
            "papierkorb" => alle.Where(p => p.IstGeloescht),
            _ => aktiv,
        };
        if (q is not null)
        {
            var m = SearchPattern.Contains(q);
            zeilen = zeilen.Where(p => EF.Functions.ILike(p.Titel, m) || (p.Region != null && EF.Functions.ILike(p.Region, m)) || (p.AdresseIntern != null && EF.Functions.ILike(p.AdresseIntern, m)));
        }
        return View(new InserateVm
        {
            Filter = filter, Q = q,
            Zeilen = await zeilen.Include(p => p.Medien).OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).ToListAsync(),
            Arten = (await ArtenAsync()).ToDictionary(a => a.Wert, a => a.Label, StringComparer.OrdinalIgnoreCase),
            Alle = await aktiv.CountAsync(), Sichtbar = await aktiv.CountAsync(p => p.IstVeroeffentlicht), Entwuerfe = await aktiv.CountAsync(p => !p.IstVeroeffentlicht),
            Geschuetzt = await aktiv.CountAsync(p => p.IstOffMarket), Papierkorb = await alle.CountAsync(p => p.IstGeloescht),
        });
    }

    [HttpGet("neu")]
    public async Task<IActionResult> Neu() => await FormularAsync(new InseratForm());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var p = await db.Properties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        return await FormularAsync(new InseratForm
        {
            Id = p.Id, Stand = Stand(p), Titel = p.Titel, Slug = p.Slug, ArtKey = p.ArtKey, Status = p.Status,
            Region = p.Region, Land = p.Land, AdresseIntern = p.AdresseIntern, AdresseOeffentlich = p.AdresseOeffentlich,
            Lat = WebFmt.Koordinate(p.Lat), Lng = WebFmt.Koordinate(p.Lng),
            Kaufpreis = WebFmt.Feld(p.Kaufpreis), Wohnflaeche = WebFmt.Feld(p.Wohnflaeche), Gewerbeflaeche = WebFmt.Feld(p.Gewerbeflaeche),
            Grundstuecksflaeche = WebFmt.Feld(p.Grundstuecksflaeche), Einheiten = p.Einheiten?.ToString(), Baujahr = p.Baujahr?.ToString(),
            Faktor = WebFmt.Feld(p.Faktor), RenditeProzent = WebFmt.Feld(p.RenditeProzent), Zustand = p.Zustand, Energieklasse = p.Energieklasse,
            Beschreibung = p.Beschreibung, VideoUrl = p.VideoUrl, MetaTitle = p.MetaTitle, MetaDescription = p.MetaDescription,
            IstVeroeffentlicht = p.IstVeroeffentlicht, IstOffMarket = p.IstOffMarket, IstFeatured = p.IstFeatured,
        });
    }

    private async Task<IActionResult> FormularAsync(InseratForm f)
    {
        f.Arten = (await ArtenAsync()).Where(a => a.IstAktiv || a.Wert == f.ArtKey).ToList();
        if (f.Id != 0)
        {
            f.Medien = await MedienAsync(f.Id);
            var p = await db.Properties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == f.Id);
            f.Seite = p is { IstVeroeffentlicht: true } ? web.Seite(p) : null;
        }
        return View("Formular", f);
    }

    [HttpPost("neu"), HttpPost("{id:int}"), RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Speichern(int id, InseratForm f)
    {
        f.Id = id;
        var p = id == 0 ? new Property() : await db.Properties.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();

        decimal? Zahl(string? s, string feld, decimal min, decimal max)
        {
            if (Leer(s) is null) return null;
            var z = WebFmt.Zahl(s);
            if (z is null || z < min || z > max) ModelState.AddModelError(feld, T("Bitte eine gültige Zahl eingeben."));
            return z;
        }
        int? Ganz(string? s, string feld, int min, int max)
        {
            var z = Zahl(s, feld, min, max);
            if (z is not null && z != Math.Truncate(z.Value)) ModelState.AddModelError(feld, T("Bitte eine gültige Zahl eingeben."));
            return ModelState[feld]?.Errors.Count > 0 ? null : (int?)z;
        }
        double? Grad(string? s, string feld, double grenze)
        {
            if (Leer(s) is null) return null;
            var g = WebFmt.Koordinate(s);
            if (g is null || Math.Abs(g.Value) > grenze) ModelState.AddModelError(feld, T("Bitte eine gültige Koordinate eingeben, zum Beispiel 51,3340."));
            return g;
        }
        var preis = Zahl(f.Kaufpreis, nameof(f.Kaufpreis), 0, 100_000_000_000);
        var wohnen = Zahl(f.Wohnflaeche, nameof(f.Wohnflaeche), 0, 100_000_000);
        var gewerbe = Zahl(f.Gewerbeflaeche, nameof(f.Gewerbeflaeche), 0, 100_000_000);
        var grund = Zahl(f.Grundstuecksflaeche, nameof(f.Grundstuecksflaeche), 0, 1_000_000_000);
        var faktor = Zahl(f.Faktor, nameof(f.Faktor), 0, 1000);
        var rendite = Zahl(f.RenditeProzent, nameof(f.RenditeProzent), 0, 100);
        var einheiten = Ganz(f.Einheiten, nameof(f.Einheiten), 0, 100_000);
        var baujahr = Ganz(f.Baujahr, nameof(f.Baujahr), 1000, 2100);
        double? lat = Grad(f.Lat, nameof(f.Lat), 90), lng = Grad(f.Lng, nameof(f.Lng), 180);
        if (!Enum.IsDefined(f.Status)) ModelState.AddModelError(nameof(f.Status), T("Bitte einen Status wählen."));
        if (!await db.LookupOptions.AnyAsync(l => l.Kategorie == "objektart" && l.Wert == f.ArtKey)) ModelState.AddModelError(nameof(f.ArtKey), T("Bitte eine Objektart wählen."));
        var video = Leer(f.VideoUrl);
        if (video is not null && !video.StartsWith("/uploads/") && !(Uri.TryCreate(video, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps))
            ModelState.AddModelError(nameof(f.VideoUrl), T("Bitte einen vollständigen Link eingeben, der mit https:// beginnt."));
        if (id != 0 && f.Stand != Stand(p))
            ModelState.AddModelError("", T("Dieses Objekt wurde inzwischen an anderer Stelle geändert. Bitte die Seite neu laden und die Änderung noch einmal eingeben."));
        if (!ModelState.IsValid) return await FormularAsync(f);

        p.Titel = f.Titel!.Trim();
        p.Slug = await FreierSlugAsync(Leer(f.Slug) ?? p.Titel, id);
        p.ArtKey = f.ArtKey!; p.Status = f.Status;
        p.Region = Leer(f.Region); p.Land = Leer(f.Land) ?? "Deutschland"; p.AdresseIntern = Leer(f.AdresseIntern); p.AdresseOeffentlich = f.AdresseOeffentlich;
        p.Lat = lat; p.Lng = lng;
        p.Kaufpreis = preis; p.Wohnflaeche = (double?)wohnen; p.Gewerbeflaeche = (double?)gewerbe; p.Grundstuecksflaeche = (double?)grund;
        p.Einheiten = einheiten; p.Baujahr = baujahr; p.Faktor = faktor; p.RenditeProzent = rendite;
        p.Zustand = Leer(f.Zustand); p.Energieklasse = Leer(f.Energieklasse); p.VideoUrl = video;
        // Unverändert abgeschickter Text bleibt Zeichen für Zeichen, wie er ist.
        if (Zeilen(f.Beschreibung) != Zeilen(p.Beschreibung)) p.Beschreibung = WebHtml.Saeubern(f.Beschreibung);
        p.MetaTitle = Leer(f.MetaTitle); p.MetaDescription = Leer(f.MetaDescription);
        p.IstVeroeffentlicht = f.IstVeroeffentlicht; p.IstOffMarket = f.IstOffMarket; p.IstFeatured = f.IstFeatured;
        if (id == 0) { p.CreatedAt = DateTimeOffset.UtcNow; db.Properties.Add(p); }
        else p.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        logger.LogInformation("Inserat {Id} gespeichert von {Person}.", p.Id, Ich);
        Hinweis(id == 0 ? "Angelegt. Jetzt Fotos hinzufügen." : p.IstVeroeffentlicht ? "Gespeichert. Die Änderung ist auf der Website." : "Gespeichert. Das Objekt ist noch nicht auf der Website.");
        return LocalRedirect($"/web/immobilien/{p.Id}{(id == 0 ? "#fotos" : "")}");
    }

    // ---------- Papierkorb

    [HttpPost("{id:int}/loeschen")]
    public Task<IActionResult> Loeschen(int id) => PapierkorbAsync(id, true, "In den Papierkorb verschoben. Es ist nicht mehr auf der Website.", "/web/immobilien");

    [HttpPost("{id:int}/wiederherstellen")]
    public Task<IActionResult> Wiederherstellen(int id) => PapierkorbAsync(id, false, "Wiederhergestellt.", $"/web/immobilien/{id}");

    private async Task<IActionResult> PapierkorbAsync(int id, bool weg, string text, string ziel)
    {
        var p = await db.Properties.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.IstGeloescht != weg);
        if (p is null) return NotFound();
        p.IstGeloescht = weg;
        p.GeloeschtAm = weg ? DateTimeOffset.UtcNow : null;
        await db.SaveChangesAsync();
        Hinweis(text);
        return LocalRedirect(ziel);
    }

    /// <summary>Endgültig löschen, nur aus dem Papierkorb. Die Dateien bleiben in der Mediathek, sie können woanders verwendet sein.</summary>
    [HttpPost("{id:int}/endgueltig")]
    public async Task<IActionResult> Endgueltig(int id)
    {
        var p = await db.Properties.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.IstGeloescht);
        if (p is null) return NotFound();
        db.Properties.Remove(p);
        await db.SaveChangesAsync();
        logger.LogInformation("Inserat {Id} endgültig gelöscht von {Person}.", id, Ich);
        Hinweis("Endgültig gelöscht. Die Fotos bleiben in der Mediathek.");
        return LocalRedirect("/web/immobilien?filter=papierkorb");
    }

    // ---------- Fotos (Antwort ist immer die neu gezeichnete Galerie)

    private Task<List<PropertyMedia>> MedienAsync(int id) =>
        db.PropertyMedia.Where(m => m.PropertyId == id).OrderBy(m => m.Reihenfolge).ThenBy(m => m.Id).ToListAsync();

    private async Task<IActionResult> GalerieAsync(int id) => PartialView("_Fotos", new InseratFotosVm(id, await MedienAsync(id)));

    [HttpPost("{id:int}/fotos"), RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> FotoHochladen(int id, IFormFile? foto, CancellationToken ct)
    {
        var p = await db.Properties.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return NotFound();
        if (!await IstJpegAsync(foto, ct)) return BadRequest(T("Das Foto konnte nicht gelesen werden. Bitte ein anderes Bild wählen."));
        var medien = await MedienAsync(id);
        if (medien.Count >= MaxFotos) return BadRequest(TF("Mehr als {0} Fotos sind nicht möglich.", MaxFotos));

        string url;
        await using (var s = foto!.OpenReadStream()) url = await speicher.SaveAsync(s, "foto.jpg", "image/jpeg", ct);
        try
        {
            db.MediaAssets.Add(new MediaAsset { Url = url, FileName = Path.GetFileName(foto.FileName) is { Length: > 0 } n ? n[^Math.Min(n.Length, 260)..] : null, ContentType = "image/jpeg", SizeBytes = foto.Length, Alt = p.Titel });
            Anhaengen(p, medien, url, MediaType.Image);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await speicher.DeleteAsync(url);
            throw;
        }
        return await GalerieAsync(id);
    }

    /// <summary>Bilder und Videos, die schon in der Mediathek der Website liegen.</summary>
    [HttpGet("mediathek")]
    public async Task<IActionResult> Mediathek(string? q, int ab = 0)
    {
        var m = db.MediaAssets.AsNoTracking();
        if (Leer(q) is { } s) { var muster = SearchPattern.Contains(s); m = m.Where(x => (x.FileName != null && EF.Functions.ILike(x.FileName, muster)) || (x.Alt != null && EF.Functions.ILike(x.Alt, muster)) || (x.Titel != null && EF.Functions.ILike(x.Titel, muster))); }
        var liste = await m.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip(Math.Max(0, ab)).Take(49).ToListAsync();
        return Json(new { mehr = liste.Count > 48, medien = liste.Take(48).Select(x => new { id = x.Id, bild = web.Bild(x.Url), name = x.FileName ?? x.Alt ?? "", video = UploadValidation.IsVideoExtension(x.Url.Split('?')[0]) }) });
    }

    [HttpPost("{id:int}/fotos/mediathek")]
    public async Task<IActionResult> AusMediathek(int id, int[] medium)
    {
        var p = await db.Properties.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        var medien = await MedienAsync(id);
        var auswahl = await db.MediaAssets.AsNoTracking().Where(x => medium.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        foreach (var x in medium.Distinct().Where(auswahl.ContainsKey).Select(i => auswahl[i]))
        {
            if (medien.Any(m => m.Url == x.Url)) continue;
            if (medien.Count >= MaxFotos) return BadRequest(TF("Mehr als {0} Fotos sind nicht möglich.", MaxFotos));
            Anhaengen(p, medien, x.Url, UploadValidation.IsVideoExtension(x.Url.Split('?')[0]) ? MediaType.Video : MediaType.Image);
        }
        await db.SaveChangesAsync();
        return await GalerieAsync(id);
    }

    private void Anhaengen(Property p, List<PropertyMedia> medien, string url, MediaType typ)
    {
        var m = new PropertyMedia
        {
            PropertyId = p.Id, Typ = typ, Url = url, Alt = p.Titel,
            Reihenfolge = medien.Count == 0 ? 1 : medien.Max(x => x.Reihenfolge) + 1,
            IstCover = typ == MediaType.Image && !medien.Any(x => x.IstCover),
        };
        medien.Add(m);
        db.PropertyMedia.Add(m);
    }

    [HttpPost("{id:int}/fotos/{medium:int}/titelbild")]
    public async Task<IActionResult> Titelbild(int id, int medium)
    {
        var medien = await MedienAsync(id);
        if (!medien.Any(m => m.Id == medium && m.Typ == MediaType.Image)) return NotFound();
        foreach (var m in medien) m.IstCover = m.Id == medium;
        await db.SaveChangesAsync();
        return await GalerieAsync(id);
    }

    /// <summary>Nimmt das Foto aus diesem Objekt. Die Datei bleibt in der Mediathek.</summary>
    [HttpPost("{id:int}/fotos/{medium:int}/entfernen")]
    public async Task<IActionResult> FotoEntfernen(int id, int medium)
    {
        var medien = await MedienAsync(id);
        var weg = medien.FirstOrDefault(m => m.Id == medium);
        if (weg is null) return NotFound();
        db.PropertyMedia.Remove(weg);
        if (weg.IstCover && medien.FirstOrDefault(m => m != weg && m.Typ == MediaType.Image) is { } neu) neu.IstCover = true;
        await db.SaveChangesAsync();
        return await GalerieAsync(id);
    }

    [HttpPost("{id:int}/fotos/reihenfolge")]
    public async Task<IActionResult> Reihenfolge(int id, int[] medium)
    {
        var medien = await MedienAsync(id);
        // Unbekannte Ids ignorieren; Fotos, die inzwischen dazugekommen sind, bleiben am Ende.
        var sortiert = medien.OrderBy(m => Array.IndexOf(medium, m.Id) is var i && i < 0 ? int.MaxValue : i).ThenBy(m => m.Reihenfolge).ToList();
        for (var n = 0; n < sortiert.Count; n++) sortiert[n].Reihenfolge = n + 1;
        await db.SaveChangesAsync();
        return await GalerieAsync(id);
    }

    // ---------- Helfer

    private Task<List<LookupOption>> ArtenAsync() =>
        db.LookupOptions.AsNoTracking().Where(l => l.Kategorie == "objektart").OrderBy(l => l.Reihenfolge).ThenBy(l => l.Label).ToListAsync();

    private static long Stand(Property p) => (p.UpdatedAt ?? p.CreatedAt).UtcTicks;

    private static string Zeilen(string? s) => (s ?? "").Replace("\r\n", "\n").Trim();

    private async Task<string> FreierSlugAsync(string aus, int id)
    {
        var basis = SlugHelper.Generate(aus) is { Length: > 0 } s ? s : "objekt";
        var slug = basis;
        // Auch Objekte im Papierkorb belegen ihre Adresse.
        for (var i = 2; await db.Properties.IgnoreQueryFilters().AnyAsync(p => p.Slug == slug && p.Id != id); i++) slug = $"{basis}-{i}";
        return slug;
    }

    /// <summary>Der Browser verkleinert jedes Foto und schickt JPEG, damit gehen auch GPS-Daten verloren. Anderes wird abgelehnt.</summary>
    private static async Task<bool> IstJpegAsync(IFormFile? f, CancellationToken ct)
    {
        if (f is null || f.Length is < 1000 or > 10 * 1024 * 1024) return false;
        var k = new byte[3];
        await using var s = f.OpenReadStream();
        return await s.ReadAtLeastAsync(k, 3, false, ct) == 3 && k[0] == 0xFF && k[1] == 0xD8 && k[2] == 0xFF;
    }
}
