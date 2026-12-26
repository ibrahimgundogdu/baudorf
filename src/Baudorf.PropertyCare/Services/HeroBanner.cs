using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Baudorf.PropertyCare.Services;

/// <summary>
/// Banner der Startseite aus der Datenbank (gepflegt im CRM). Kurz zwischengespeichert;
/// ist nichts aktiv oder die Datenbank nicht erreichbar, erscheint das Standardbanner.
/// </summary>
public sealed class HeroBanner(PcDbContext db, IDateiSpeicher speicher, IMemoryCache cache, ILogger<HeroBanner> logger)
{
    public static Banner Standard => new()
    {
        Aktiv = true, Standardbild = "hero", ReiterDe = "Wohnen", ReiterEn = "Residential",
        OberzeileDe = "Ihre persönliche Immobilienrepräsentanz · Ruhrgebiet", OberzeileEn = "Your personal property representation · Ruhr region",
        TitelDe = "Ihr Eigentum.\nUnsere Verantwortung.", TitelEn = "Your property.\nOur responsibility.",
        TextDe = "Wir sind vor Ort, wenn Sie es nicht sein können. Persönlich, diskret und mit dem geschulten Blick einer Architektin.",
        TextEn = "We are there when you cannot be. Personal, discreet and with the trained eye of an architect.",
        KnopfDe = "Leistungen entdecken", KnopfEn = "Discover our services", KnopfZusatzDe = "Fünf Bereiche, ein Ansprechpartner", KnopfZusatzEn = "Five areas, one contact",
        KnopfZiel = "#leistungen",
    };

    public async Task<IReadOnlyList<Banner>> AktiveAsync()
    {
        if (cache.TryGetValue("hero", out IReadOnlyList<Banner>? da)) return da!;
        List<Banner> liste = [];
        try
        {
            liste = await db.Banner.AsNoTracking().Where(b => b.Aktiv && (b.BildId != null || b.Standardbild != null))
                .OrderBy(b => b.Reihenfolge).ThenBy(b => b.Id).Take(Banner.MaxAnzahl).ToListAsync();
        }
        catch (Exception e) { logger.LogError(e, "Banner konnten nicht geladen werden, Standardbanner wird gezeigt."); }
        if (liste.Count == 0) liste.Add(Standard);
        return cache.Set<IReadOnlyList<Banner>>("hero", liste, TimeSpan.FromSeconds(30));
    }

    /// <summary>Bilddatei eines aktiven Banners; null, wenn sie nicht öffentlich ist.</summary>
    public async Task<byte[]?> BildAsync(Guid bild, int groesse, CancellationToken ct)
    {
        if (!Banner.Groessen.Contains(groesse) || !await db.Banner.AnyAsync(b => b.BildId == bild && b.Aktiv, ct)) return null;
        var key = Banner.BildPfad(bild, groesse);
        if (cache.TryGetValue(key, out byte[]? da)) return da;
        await using var datei = await speicher.OeffnenAsync(key, ct);
        if (datei is null) return null;
        using var ms = new MemoryStream();
        await datei.Inhalt.CopyToAsync(ms, ct);
        return cache.Set(key, ms.ToArray(), new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(6) });
    }

    // ---- Ausgabe
    public static string Src(Banner b) => b.BildId is Guid g ? $"/img/banner/{g:N}/2000.jpg" : Bilder.Src(b.Standardbild!);

    public static string Srcset(Banner b) => b.BildId is Guid g
        ? string.Join(", ", Banner.Groessen.Select(w => $"/img/banner/{g:N}/{w}.jpg {(w == 2000 ? b.BildBreite : w)}w"))
        : Bilder.Srcset(b.Standardbild!);

    /// <summary>Sprache wählen; fehlt die Übersetzung, gilt der deutsche Text.</summary>
    public static string T(string? de, string? en) => (Sprache.IstEn && !string.IsNullOrWhiteSpace(en) ? en : de) ?? "";

    /// <summary>Titel in Zeilen, das letzte Wort der letzten Zeile getrennt (Gold).</summary>
    public static (string[] Zeilen, string Anfang, string Gold) Titel(Banner b)
    {
        var z = T(b.TitelDe, b.TitelEn).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (z.Length == 0) return ([], "", "");
        var i = z[^1].LastIndexOf(' ');
        return (z[..^1], i < 0 ? "" : z[^1][..i], z[^1][(i + 1)..]);
    }
}
