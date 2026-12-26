using Baudorf.Crm.Services;
using Baudorf.Crm.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

/// <summary>JSON-Suche für die Befehlspalette (⌘K) und Kontakt-Auswahlfelder.</summary>
public class SucheController(CrmDbContext db) : CrmController
{
    [HttpGet("/suche")]
    public async Task<IActionResult> Index(string? q)
    {
        q = Leer(q);
        if (q is null || q.Length < 2) return Json(new { kontakte = Array.Empty<object>(), objekte = Array.Empty<object>() });
        var muster = "%" + Escape(q) + "%";

        var kontakte = await KontaktSuche(muster, null).Take(7).ToListAsync();
        var objekte = (await db.Objekte.AsNoTracking()
                .Where(o => EF.Functions.ILike(o.Titel ?? "", muster) || EF.Functions.ILike(o.Bezeichnung ?? "", muster)
                         || EF.Functions.ILike(o.Ort ?? "", muster) || EF.Functions.ILike(o.Objektnummer ?? "", muster)
                         || EF.Functions.ILike(o.Strasse ?? "", muster))
                .Include(o => o.Objektstatus)
                .Take(5).ToListAsync())
            .Select(o => new { id = o.Id, name = o.Anzeigename, sub = string.Join(" · ", new[] { o.Ort, Sprache.T(o.Objektstatus?.Name) }.Where(x => x != null)), url = $"/objekte/{o.Id}" });
        return Json(new { kontakte, objekte });
    }

    /// <summary>Für Auswahlfelder (Firma, Deal-Kontakt). art = Person | Unternehmen | leer.</summary>
    [HttpGet("/suche/kontakte")]
    public async Task<IActionResult> Kontakte(string? q, string? art)
    {
        q = Leer(q);
        if (q is null || q.Length < 2) return Json(Array.Empty<object>());
        return Json(await KontaktSuche("%" + Escape(q) + "%", art).Take(10).ToListAsync());
    }

    /// <summary>Für die Objektauswahl im Termin, mit Adresse für das Feld "Ort".</summary>
    [HttpGet("/suche/objekte")]
    public async Task<IActionResult> Objekte(string? q)
    {
        q = Leer(q);
        if (q is null || q.Length < 2) return Json(Array.Empty<object>());
        var muster = "%" + Escape(q) + "%";
        return Json((await db.Objekte.AsNoTracking()
                .Where(o => EF.Functions.ILike(o.Titel ?? "", muster) || EF.Functions.ILike(o.Bezeichnung ?? "", muster)
                         || EF.Functions.ILike(o.Ort ?? "", muster) || EF.Functions.ILike(o.Objektnummer ?? "", muster)
                         || EF.Functions.ILike(o.Strasse ?? "", muster))
                .OrderByDescending(o => o.Id).Take(10).ToListAsync())
            .Select(o => new { id = o.Id, name = o.Anzeigename, sub = o.Ort, adresse = KalenderService.Adresse(o) }));
    }

    private IQueryable<object> KontaktSuche(string muster, string? art)
    {
        var unternehmen = Sprache.T(Kontaktarten.Unternehmen);
        var q = db.Kontakte.AsNoTracking().Where(k => !k.Archiviert);
        if (art is Kontaktarten.Person or Kontaktarten.Unternehmen) q = q.Where(k => k.Kontaktart == art);
        return q.Where(k => EF.Functions.ILike(k.Anzeigename ?? "", muster)
                         || (k.Firma != null && EF.Functions.ILike(k.Firma.Firmenname ?? "", muster))
                         || k.Kommunikation.Any(c => EF.Functions.ILike(c.Wert, muster)))
            .OrderBy(k => k.Anzeigename)
            .Select(k => new
            {
                id = k.Id,
                name = k.Anzeigename,
                sub = k.Kontaktart == Kontaktarten.Unternehmen ? unternehmen : (k.Firma != null ? k.Firma.Firmenname : k.Position),
                firma = k.Kontaktart == Kontaktarten.Unternehmen,
                url = "/kontakte/" + k.Id
            });
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
