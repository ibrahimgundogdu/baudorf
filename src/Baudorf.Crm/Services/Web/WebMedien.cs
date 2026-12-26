using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services.Web;

/// <summary>Eine Stelle der Website, die eine Datei zeigt; Link führt zur passenden Seite im CRM.</summary>
public sealed record Verwendung(string Bereich, string? Titel, string Link);

public sealed record Medium(MediaAsset Datei, List<Verwendung> Orte, bool Fehlt)
{
    public bool Video => WebStartseite.IstVideo(Datei.Url);
    public string Name => Datei.FileName ?? Path.GetFileName(Datei.Url);
}

/// <summary>Mediathek mit Verwendung und Abgleich gegen den Medienspeicher.</summary>
public class WebMedien(ApplicationDbContext db, IStorageService speicher, ILogger<WebMedien> logger)
{
    /// <summary>Alle Einträge, neueste zuerst, dazu Dateien im Speicher ohne Eintrag (kommen in der Auswahl sonst nicht vor).</summary>
    public async Task<(List<Medium> Medien, List<StoredMedia> Ohne)> AlleAsync(CancellationToken ct)
    {
        var liste = await db.MediaAssets.AsNoTracking().OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).ToListAsync(ct);
        var stellen = await StellenAsync(ct);
        var dateien = await DateienAsync(ct);
        var da = dateien?.Select(d => Pfad(d.Url)).ToHashSet();
        var erfasst = liste.Select(m => Pfad(m.Url)).ToHashSet();
        return (liste.Select(m => new Medium(m, Orte(m.Url, stellen), da is not null && speicher.IsOwnUrl(m.Url) && !da.Contains(Pfad(m.Url)))).ToList(),
            dateien?.Where(d => !erfasst.Contains(Pfad(d.Url))).ToList() ?? []);
    }

    public async Task<Medium?> FindeAsync(int id, CancellationToken ct)
    {
        var m = await db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null) return null;
        var fehlt = false;
        try { fehlt = speicher.IsOwnUrl(m.Url) && !await speicher.ExistsAsync(m.Url, ct); }
        catch (Exception e) when (e is not OperationCanceledException) { logger.LogWarning(e, "Medienspeicher nicht erreichbar."); }
        return new Medium(m, Orte(m.Url, await StellenAsync(ct)), fehlt);
    }

    /// <summary>null = Speicher nicht erreichbar; die Liste geht dann ohne Abgleich.</summary>
    private async Task<IReadOnlyList<StoredMedia>?> DateienAsync(CancellationToken ct)
    {
        try { return await speicher.ListAllAsync(ct); }
        catch (Exception e) when (e is not OperationCanceledException) { logger.LogWarning(e, "Medienspeicher nicht erreichbar."); return null; }
    }

    private sealed record Stelle(Verwendung Ort, string Inhalt);

    /// <summary>Jeder Text der Website, in dem eine Datei stehen kann, auch im Papierkorb und in formatierten Texten.</summary>
    private async Task<List<Stelle>> StellenAsync(CancellationToken ct)
    {
        var s = new List<Stelle>();
        void Dazu(string bereich, string? titel, string link, params string?[] inhalte)
        {
            var text = string.Join('\n', inhalte.Where(i => !string.IsNullOrEmpty(i)));
            if (text.Contains("/" + StorageRules.UploadsFolder + "/", StringComparison.Ordinal)) s.Add(new(new(bereich, titel, link), text));
        }
        foreach (var p in await db.Properties.IgnoreQueryFilters().AsNoTracking().Select(p => new { p.Id, p.Titel, p.Beschreibung, p.VideoUrl, Medien = p.Medien.Select(m => new { m.Url, m.ThumbnailUrl }).ToList() }).ToListAsync(ct))
            Dazu("Immobilien", p.Titel, $"/web/immobilien/{p.Id}", [p.Beschreibung, p.VideoUrl, .. p.Medien.SelectMany(m => new[] { m.Url, m.ThumbnailUrl })]);
        foreach (var a in await db.HomeSections.AsNoTracking().Include(a => a.Items).ToListAsync(ct))
            Dazu("Startseite", WebStartseite.Finde(a.Key) is { } n ? Sprache.T(n.Name) : a.Key, $"/web/startseite/{a.Key}", [a.BildUrl, a.Text, .. a.Items.SelectMany(i => new[] { i.BildUrl, i.Text })]);
        foreach (var b in await db.BlogPosts.AsNoTracking().ToListAsync(ct)) Dazu("Blog", b.Titel, $"/web/blog/{b.Id}", b.CoverUrl, b.Body);
        foreach (var l in await db.Leistungen.AsNoTracking().ToListAsync(ct)) Dazu("Leistungen", l.Titel, $"/web/leistungen/{l.Id}", l.CoverUrl, l.Body);
        foreach (var t in await db.TeamMembers.AsNoTracking().ToListAsync(ct)) Dazu("Team", t.Name, $"/web/team/{t.Id}", t.FotoUrl, t.Bio);
        foreach (var r in await db.LegalPages.AsNoTracking().ToListAsync(ct)) Dazu("Rechtstexte", r.Titel, $"/web/rechtstexte/{r.Id}", r.BodyHtml);
        return s;
    }

    private static List<Verwendung> Orte(string url, List<Stelle> stellen)
    {
        var pfad = Pfad(url);
        var kodiert = string.Join('/', pfad.Split('/').Select(Uri.EscapeDataString));
        return stellen.Where(s => s.Inhalt.Contains(pfad, StringComparison.Ordinal) || s.Inhalt.Contains(kodiert, StringComparison.Ordinal)).Select(s => s.Ort).ToList();
    }

    /// <summary>"/uploads/…" ohne Domain: dieselbe Datei kann mit oder ohne Mediendomain eingetragen sein.</summary>
    private static string Pfad(string url)
    {
        var u = url.Split('?')[0];
        var i = u.IndexOf("/" + StorageRules.UploadsFolder + "/", StringComparison.Ordinal);
        return Uri.UnescapeDataString(i < 0 ? u : u[i..]);
    }
}
