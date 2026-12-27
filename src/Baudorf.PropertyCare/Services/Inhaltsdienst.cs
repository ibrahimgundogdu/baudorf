using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Baudorf.PropertyCare.Services;

/// <summary>
/// Lädt die im CRM gepflegten Inhalte höchstens alle 30 Sekunden neu. Ist die Datenbank nicht erreichbar, bleibt der
/// letzte Stand; direkt nach dem Start gelten dann die ursprünglichen Inhalte.
/// </summary>
public sealed class Inhaltsdienst(IServiceScopeFactory scopes, IOptions<SiteOptions> site, IMemoryCache cache, ILogger<Inhaltsdienst> logger)
{
    private static readonly TimeSpan Dauer = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _einer = new(1, 1);
    private DateTime _naechstes = DateTime.MinValue;
    private bool _geladen;

    public async ValueTask AktuellAsync()
    {
        if (_geladen && DateTime.UtcNow < _naechstes) return;
        // Beim Erneuern lädt nur eine Anfrage, alle anderen bekommen den bisherigen Stand.
        if (!await _einer.WaitAsync(_geladen ? TimeSpan.Zero : Timeout.InfiniteTimeSpan)) return;
        try
        {
            if (_geladen && DateTime.UtcNow < _naechstes) return;
            try { Inhalte.Stand = await LadenAsync(); }
            catch (Exception e)
            {
                logger.LogError(e, "Inhalte der Website konnten nicht geladen werden, der bisherige Stand bleibt.");
                if (!_geladen) Inhalte.Stand = Bauen(Startinhalte.Leistungen(), Startinhalte.Mandate(), Startinhalte.Fragen(), Startinhalte.Artikel(), [], Startinhalte.Recht(), [], []);
            }
            _naechstes = DateTime.UtcNow + Dauer;
            _geladen = true;
        }
        finally { _einer.Release(); }
    }

    private async Task<WebInhalt> LadenAsync()
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PcDbContext>();
        return Bauen(
            await db.WebLeistungen.AsNoTracking().Include(l => l.Foto).OrderBy(l => l.Reihenfolge).ThenBy(l => l.Id).ToListAsync(),
            await db.WebMandate.AsNoTracking().Where(m => m.Aktiv).OrderBy(m => m.Reihenfolge).ThenBy(m => m.Id).ToListAsync(),
            await db.WebFragen.AsNoTracking().Where(f => f.Aktiv).OrderBy(f => f.Reihenfolge).ThenBy(f => f.Id).ToListAsync(),
            await db.WebArtikel.AsNoTracking().Include(a => a.Foto).Where(a => a.Aktiv).OrderBy(a => a.Reihenfolge).ThenBy(a => a.Id).ToListAsync(),
            await db.WebTexte.AsNoTracking().ToListAsync(),
            await db.WebRecht.AsNoTracking().ToListAsync(),
            await db.WebFotoPlaetze.AsNoTracking().Include(p => p.Foto).ToListAsync(),
            await db.WebAngaben.AsNoTracking().ToListAsync());
    }

    private WebInhalt Bauen(IEnumerable<WebLeistung> leistungen, IEnumerable<WebMandat> mandate, IEnumerable<WebFrage> fragen, IEnumerable<WebArtikel> artikel,
        IEnumerable<WebText> texte, IEnumerable<WebRecht> recht, IEnumerable<WebFotoPlatz> plaetze, IEnumerable<WebAngabe> angaben)
    {
        var geaendert = texte.ToDictionary(t => t.Schluessel);
        var fotos = plaetze.ToDictionary(p => p.Schluessel);
        var rechtstexte = Startinhalte.Recht().ToDictionary(r => r.Slug, r => r.Html);
        foreach (var r in recht.Where(r => !string.IsNullOrWhiteSpace(r.Html))) rechtstexte[r.Slug] = r.Html;
        var alle = leistungen.ToList();
        return new WebInhalt(
            alle.Where(l => l.Aktiv).Select((l, i) => new Leistung(l.Slug, (i + 1).ToString("00"), l.Kennung, Txt.Von(l.TitelDe, l.TitelEn), Txt.Von(l.ClaimDe, l.ClaimEn),
                Txt.Von(l.IntroDe, l.IntroEn), Txt.Von(l.KurzDe, l.KurzEn), Txt.Von(l.TagDe, l.TagEn), Txt.Zeilen(l.FuerWenDe, l.FuerWenEn), Txt.Zeilen(l.PunkteDe, l.PunkteEn),
                string.IsNullOrWhiteSpace(l.GrenzeDe) ? null : Txt.Von(l.GrenzeDe, l.GrenzeEn), Bild.Von(l.Standardbild, l.Foto)) { Anliegen = l.Anliegen }).ToArray(),
            mandate.Select(m => new MandatInfo(m.Name, Txt.Von(m.FuerDe, m.FuerEn), Txt.Von(m.TextDe, m.TextEn), Txt.Zeilen(m.PunkteDe, m.PunkteEn),
                Txt.Von(m.AbschlussDe, m.AbschlussEn), m.Hervorgehoben)).ToArray(),
            fragen.Select(f => new Frage(Txt.Von(f.FrageDe, f.FrageEn), Txt.Von(f.AntwortDe, f.AntwortEn))).ToArray(),
            artikel.Select(a => new Artikel(a.Slug, Txt.Von(a.KategorieDe, a.KategorieEn), Txt.Von(a.TitelDe, a.TitelEn), Txt.Von(a.TeaserDe, a.TeaserEn), a.Minuten,
                Bild.Von(a.Standardbild, a.Foto), Txt.Von(a.TextDe, a.TextEn), Txt.Zeilen(a.ChecklisteDe, a.ChecklisteEn))).ToArray(),
            Textkatalog.Felder.Values.ToDictionary(f => f.Schluessel, f => geaendert.TryGetValue(f.Schluessel, out var t) ? Txt.Von(t.De, t.En) : new Txt(f.De, f.En)),
            WebFotoPlatz.Alle.ToDictionary(p => p.Schluessel, p => Bild.Von(p.Standardbild, fotos.GetValueOrDefault(p.Schluessel)?.Foto)),
            rechtstexte,
            alle.ToDictionary(l => l.Slug, l => Txt.Von(l.TitelDe, l.TitelEn)),
            site.Value.Mit(angaben.ToDictionary(a => a.Schluessel, a => a.Wert)));
    }

    /// <summary>Foto, das auf einer öffentlichen Seite steht; sonst null.</summary>
    public async Task<byte[]?> FotoAsync(IDateiSpeicher speicher, Guid id, int groesse, CancellationToken ct)
    {
        await AktuellAsync();
        if (!WebFoto.Groessen.Contains(groesse) || !Inhalte.Stand.Fotos.Contains(id)) return null;
        var pfad = WebFoto.Pfad(id, groesse);
        if (cache.TryGetValue(pfad, out byte[]? da)) return da;
        await using var datei = await speicher.OeffnenAsync(pfad, ct);
        if (datei is null) return null;
        using var ms = new MemoryStream();
        await datei.Inhalt.CopyToAsync(ms, ct);
        return cache.Set(pfad, ms.ToArray(), new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(6) });
    }
}

/// <summary>Kontaktdaten für Views: Konfiguration, überschrieben durch die Angaben aus dem CRM.</summary>
public sealed class SiteAktuell
{
    public SiteOptions Value => Inhalte.Stand.Kontakt;
}
