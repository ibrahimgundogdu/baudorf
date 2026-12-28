using System.Security.Claims;
using System.Text.Json;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Push;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.App;

/// <summary>Liste der Benachrichtigungen einer Person mit gelesen und ungelesen.</summary>
public static partial class AppApi
{
    private static void MapHinweise(RouteGroupBuilder g)
    {
        g.MapGet("/hinweise", HinweiseAsync);
        g.MapPost("/hinweise/gelesen", HinweisGelesenAsync);
        g.MapPost("/hinweise/alle-gelesen", HinweiseAlleGelesenAsync);
    }

    private static IQueryable<AppHinweis> Eigene(CrmDbContext db, ClaimsPrincipal ich)
    {
        var email = ich.FindFirstValue("email")?.ToLowerInvariant() ?? "";
        return db.AppHinweise.Where(h => h.Email == email);
    }

    private static Task<int> UngelesenAsync(CrmDbContext db, ClaimsPrincipal ich, CancellationToken ct) => Eigene(db, ich).CountAsync(h => h.GelesenAm == null, ct);

    private static async Task<AppHinweisListe> HinweiseAsync(ClaimsPrincipal ich, CrmDbContext db, EingangService eingang, CancellationToken ct, bool ungelesen = false, int seite = 1)
    {
        var q = Eigene(db, ich).AsNoTracking();
        if (ungelesen) q = q.Where(h => h.GelesenAm == null);
        var zeilen = await q.OrderByDescending(h => h.Id).Skip(Ab(seite)).Take(ProSeite + 1).ToListAsync(ct);
        var mehr = zeilen.Count > ProSeite;
        if (mehr) zeilen.RemoveAt(ProSeite);

        // Namen erst hier nachlesen: so sieht jeder nur, was er im CRM auch sehen darf.
        List<int> Ziele(params string[] typen) => [.. zeilen.Where(h => h.ZielId != null && typen.Contains(h.Typ)).Select(h => h.ZielId!.Value).Distinct()];
        var (anfrageIds, terminIds) = (Ziele(PushTypen.Anfrage, PushTypen.Widerruf), Ziele(PushTypen.Termin));
        var anfragen = await eingang.Sichtbar(ich).AsNoTracking().Where(e => anfrageIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name, ct);
        var termine = await db.Aktivitaeten.AsNoTracking().Include(a => a.Kategorie).Include(a => a.Kontakt).Include(a => a.Objekt)
            .Where(a => terminIds.Contains(a.Id) && a.Typ != AktivitaetTypen.Notiz).ToDictionaryAsync(a => a.Id, ct);

        return new(await UngelesenAsync(db, ich, ct), mehr, [.. zeilen.Select(Zeile)]);

        AppHinweisZeile Zeile(AppHinweis h)
        {
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(h.Daten) ?? [];
            var (tag, uhr, gelesen) = (Tagestitel(DateOnly.FromDateTime(h.ErstelltAm)), CareFmt.Uhr(h.ErstelltAm), h.GelesenAm is not null);
            string? titel = null, text = null;
            var da = true;
            switch (h.Typ)
            {
                case PushTypen.Anfrage or PushTypen.Widerruf:
                    var art = TF(h.Typ == PushTypen.Widerruf ? "Neuer Widerruf über {0}" : "Neue Anfrage über {0}", d.GetValueOrDefault("quelle", ""));
                    da = anfragen.TryGetValue(h.ZielId ?? 0, out var name);
                    (titel, text) = da ? (Glatt(name), art) : (art, T("Nicht mehr verfügbar"));
                    break;
                case PushTypen.Termin:
                    da = termine.TryGetValue(h.ZielId ?? 0, out var a);
                    var wann = DateOnly.TryParse(d.GetValueOrDefault("tag"), Fmt.De, out var t) ? CareFmt.Tag(t.ToDateTime(TimeOnly.MinValue)) : null;
                    if (wann is not null && d.TryGetValue("uhr", out var u)) wann += ", " + TF("{0} Uhr", u);
                    (titel, text) = da ? (Glatt(KalenderService.Titel(a!)), wann) : (T("Erinnerung"), T("Nicht mehr verfügbar"));
                    break;
            }
            return new(h.Id, h.Typ, da ? h.ZielId : null, tag, uhr, titel, text, gelesen, h.Typ == PushTypen.Morgen ? d : null);
        }
    }

    /// <summary>Ein Hinweis über seine Nummer, oder alle zu einer Anfrage oder einem Termin, sobald die Seite dazu geöffnet wird.</summary>
    private static async Task<IResult> HinweisGelesenAsync([FromBody] AppGelesenEingabe d, ClaimsPrincipal ich, CrmDbContext db, CancellationToken ct)
    {
        var q = Eigene(db, ich).Where(h => h.GelesenAm == null);
        string[] typen = d.Ziel == PushTypen.Termin ? [PushTypen.Termin] : [PushTypen.Anfrage, PushTypen.Widerruf];
        if (d.Id is { } id) q = q.Where(h => h.Id == id);
        else if (d.ZielId is { } ziel && d.Ziel is PushTypen.Termin or PushTypen.Anfrage) q = q.Where(h => h.ZielId == ziel && typen.Contains(h.Typ));
        else return Results.BadRequest();
        await GelesenSetzenAsync(q, ct);
        return Results.Ok(new AppAnzahl(await UngelesenAsync(db, ich, ct)));
    }

    private static async Task<IResult> HinweiseAlleGelesenAsync(ClaimsPrincipal ich, CrmDbContext db, CancellationToken ct)
    {
        await GelesenSetzenAsync(Eigene(db, ich).Where(h => h.GelesenAm == null), ct);
        return Results.Ok(new AppAnzahl(0));
    }

    private static Task<int> GelesenSetzenAsync(IQueryable<AppHinweis> q, CancellationToken ct)
    {
        var jetzt = Zeit.Jetzt;
        return q.ExecuteUpdateAsync(s => s.SetProperty(h => h.GelesenAm, jetzt), ct);
    }
}
