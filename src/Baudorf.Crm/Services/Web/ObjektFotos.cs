using Baudorf.Crm.Data;
using Baudorf.Web.Data;
using Baudorf.Web.Models;
using Baudorf.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services.Web;

/// <summary>Inserat auf baudorf.de zu einem Objekt des CRM. Das Titelbild steht vorn.</summary>
public sealed record ObjektInserat(int Id, string? Seite, List<string> Fotos, Property Daten);

/// <summary>
/// Fotos der Objekte. Sie liegen nur auf baudorf.de und werden hier gezeigt, nicht kopiert:
/// neue Fotos im Inserat erscheinen sofort auch am Objekt. Ist die Website nicht erreichbar, bleibt der Platzhalter.
/// </summary>
public sealed class ObjektFotos(IServiceProvider dienste, WebStatus web, ILogger<ObjektFotos> logger)
{
    /// <summary>Titelbild je Objekt, nur für Objekte mit Foto.</summary>
    public Task<Dictionary<int, string>> TitelbilderAsync(IReadOnlyCollection<Objekt> objekte) => LesenAsync(async db =>
    {
        var ids = objekte.Where(o => o.InseratId != null).Select(o => o.InseratId!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        var fotos = await db.Properties.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new
            {
                p.Id,
                Url = p.Medien.Where(m => m.Typ == MediaType.Image).OrderByDescending(m => m.IstCover).ThenBy(m => m.Reihenfolge).ThenBy(m => m.Id)
                    .Select(m => m.ThumbnailUrl ?? m.Url).FirstOrDefault()
            }).Where(x => x.Url != null).ToDictionaryAsync(x => x.Id, x => web.Bild(x.Url!));
        return objekte.Where(o => o.InseratId is int i && fotos.ContainsKey(i)).ToDictionary(o => o.Id, o => fotos[o.InseratId!.Value]);
    }, new Dictionary<int, string>());

    public Task<ObjektInserat?> LadenAsync(int? inseratId) => LesenAsync(async db =>
    {
        if (inseratId is null) return null;
        var p = await db.Properties.AsNoTracking().Include(x => x.Medien).FirstOrDefaultAsync(x => x.Id == inseratId);
        return p is null ? null : new ObjektInserat(p.Id, p.IstVeroeffentlicht ? web.Seite(p) : null,
            p.Medien.Where(m => m.Typ == MediaType.Image).OrderByDescending(m => m.IstCover).ThenBy(m => m.Reihenfolge).ThenBy(m => m.Id).Select(m => web.Bild(m.Url)).ToList(), p);
    }, null);

    /// <summary>Alle Inserate für das Auswahlfeld.</summary>
    public Task<List<(int Id, string Text)>> AuswahlAsync() => LesenAsync(async db =>
        (await db.Properties.AsNoTracking().OrderBy(p => p.Titel).Select(p => new { p.Id, p.Titel, Lage = p.AdresseIntern ?? p.Region }).ToListAsync())
            .Select(p => (p.Id, string.IsNullOrWhiteSpace(p.Lage) ? p.Titel : $"{p.Titel} · {p.Lage.Trim()}")).ToList(), []);

    private async Task<T> LesenAsync<T>(Func<ApplicationDbContext, Task<T>> lesen, T sonst)
    {
        if (!web.Aktiv) return sonst;
        try { return await lesen(dienste.GetRequiredService<ApplicationDbContext>()); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Fotos von baudorf.de nicht erreichbar.");
            return sonst;
        }
    }
}
