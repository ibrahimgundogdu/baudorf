using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Baudorf.Crm.Services.Protokollierung;

/// <summary>Wer und wann, soweit bekannt. Vor Beginn des Protokolls fehlt oft die Person, manchmal beides.</summary>
public sealed record HerkunftPunkt(string? Wer, DateTime? Am, string? Woher);

public sealed record HerkunftVm(HerkunftPunkt? Angelegt, HerkunftPunkt? Geaendert, List<Protokoll> Eintraege, bool MitNamen, bool MitIp, bool Lueckenhaft, bool Karte);

/// <summary>
/// "Herkunft und Änderungen" auf jeder Detailseite. <paramref name="id"/> ist die Nummer oder bei Seiten mit festem Namen
/// der Slug oder Key; ohne id erscheinen alle Datensätze dieser Art (Einstellungen, die auf einer Seite stehen).
/// </summary>
public class HerkunftViewComponent(CrmDbContext db, IServiceProvider dienste) : ViewComponent
{
    private const int Hoechstens = 300;

    public async Task<IViewComponentResult> InvokeAsync(string bereich, string entitaet, object? id = null, IEnumerable<string>? ids = null, DateTime? angelegtAm = null, bool karte = false)
    {
        var schluessel = ids?.ToList() ?? (id is null ? null : [await NummerAsync(entitaet, id.ToString()!)]);
        var q = db.Protokoll.AsNoTracking().Where(p => p.Bereich == bereich && p.Entitaet == entitaet);
        if (schluessel is not null) q = q.Where(p => schluessel.Contains(p.EntitaetId));
        var liste = await q.OrderByDescending(p => p.Id).Take(Hoechstens).ToListAsync();
        var einzeln = schluessel is { Count: 1 } && ids is null;

        HerkunftPunkt? angelegt = null, geaendert = null;
        if (einzeln)
        {
            if (await q.Where(p => p.Vorgang == Vorgaenge.Angelegt).OrderBy(p => p.Id).FirstOrDefaultAsync() is { } a) angelegt = new(a.Benutzer, a.Zeitpunkt, Woher(a));
            else angelegt = await AltAsync(bereich, entitaet, schluessel![0], angelegtAm);
        }
        // Der Bericht speichert bei jedem Tippen: was dieselbe Person in einem Zug ändert, ist ein Eintrag.
        liste = Zusammenfassen(liste, entitaet == nameof(Bericht));
        if (liste.FirstOrDefault(p => p.Vorgang != Vorgaenge.Angelegt) is { } g) geaendert = new(g.Benutzer, g.Zeitpunkt, Woher(g));
        else if (einzeln) geaendert = await AltGeaendertAsync(bereich, entitaet, schluessel![0]);

        return View(new HerkunftVm(angelegt, geaendert, liste, !einzeln, UserClaimsPrincipal.IsInRole(CrmRollen.Admin),
            einzeln && liste.All(p => p.Vorgang != Vorgaenge.Angelegt), karte));
    }

    private static string Woher(Protokoll p) => Sprache.T(p.Quelle) + (p.Geraet is null ? "" : ", " + p.Geraet);

    /// <summary>Rechtstexte und Abschnitte der Startseite werden über ihren Namen aufgerufen, protokolliert wird die Nummer.</summary>
    private async Task<string> NummerAsync(string entitaet, string id) => entitaet switch
    {
        nameof(LegalPage) when !int.TryParse(id, out _) => (await Web.LegalPages.Where(x => x.Slug == id).Select(x => x.Id).FirstOrDefaultAsync()).ToString(),
        nameof(HomeSection) when !int.TryParse(id, out _) => (await Web.HomeSections.Where(x => x.Key == id).Select(x => x.Id).FirstOrDefaultAsync()).ToString(),
        _ => id,
    };

    private ApplicationDbContext Web => dienste.GetRequiredService<ApplicationDbContext>();

    private DbContext Kontext(string bereich) => bereich switch
    {
        Bereiche.Web => Web,
        Bereiche.Care => dienste.GetRequiredService<PcDbContext>(),
        _ => db,
    };

    // ------------------------------------------------ Datensätze von vor dem Protokoll: nur was wirklich gespeichert ist

    private async Task<HerkunftPunkt?> AltAsync(string bereich, string entitaet, string id, DateTime? am)
    {
        var w = await Kontext(bereich).ProtokollZeileAsync(entitaet, id);
        am ??= Zeitpunkt(w, bereich, "ErstelltAm", "CreatedAt");
        var wer = Feld(w, "ErstelltVon") as string;
        if (bereich == Bereiche.Crm && int.TryParse(id, out var nr)
            && await db.Verlauf.AsNoTracking().Where(v => v.Entitaet == entitaet && v.EntitaetId == nr && v.Aktion == entitaet + " angelegt").OrderBy(v => v.Id).FirstOrDefaultAsync() is { } v0)
            (wer, am) = (wer ?? v0.Benutzer, am ?? v0.Zeitpunkt);
        if (entitaet == nameof(Eingang)) wer ??= EingangService.Verfasser;
        return new(wer, am, null);
    }

    private async Task<HerkunftPunkt?> AltGeaendertAsync(string bereich, string entitaet, string id)
    {
        if (bereich == Bereiche.Crm && int.TryParse(id, out var nr)
            && await db.Verlauf.AsNoTracking().Where(v => v.Entitaet == entitaet && v.EntitaetId == nr && v.Aktion != entitaet + " angelegt").OrderByDescending(v => v.Zeitpunkt).FirstOrDefaultAsync() is { } v)
            return new(v.Benutzer, v.Zeitpunkt, null);
        var w = await Kontext(bereich).ProtokollZeileAsync(entitaet, id);
        return Zeitpunkt(w, bereich, "GeaendertAm", "UpdatedAt") is { } am ? new(Feld(w, "GeaendertVon") as string, am, null) : null;
    }

    private static object? Feld(PropertyValues? w, string name) => w?.Properties.FirstOrDefault(p => p.Name == name) is { } p ? w[p] : null;

    private static DateTime? Zeitpunkt(PropertyValues? w, string bereich, params string[] namen) => namen.Select(n => Feld(w, n)).FirstOrDefault(x => x is not null) switch
    {
        DateTimeOffset d when d.Year > 2000 => Ortszeit.Lokal(d.UtcDateTime),
        DateTime d when d.Year > 2000 => bereich == Bereiche.Care ? Ortszeit.Lokal(d) : d,
        _ => null,
    };

    // ------------------------------------------------ Zusammenfassen (neueste zuerst)

    private static List<Protokoll> Zusammenfassen(List<Protokoll> liste, bool inEinemZug)
    {
        var neu = new List<(Protokoll P, List<Feldwechsel> Felder, DateTime Von)>();
        foreach (var p in liste)
        {
            if (neu.Count > 0 && neu[^1] is var (o, felder, von) && o.Vorgang == Vorgaenge.Geaendert && o.EntitaetId == p.EntitaetId
                && o.Benutzer == p.Benutzer && o.Quelle == p.Quelle && o.Ip == p.Ip
                // Anlegen speichert manchmal in zwei Schritten (erst der Kontakt, dann seine Telefonnummern)
                && (p.Vorgang == Vorgaenge.Angelegt ? von - p.Zeitpunkt < TimeSpan.FromSeconds(3) && felder.All(f => f.Alt is null) : inEinemZug && p.Vorgang == Vorgaenge.Geaendert && von - p.Zeitpunkt < TimeSpan.FromMinutes(10)))
            {
                foreach (var f in p.Felder)
                {
                    var i = felder.FindIndex(x => x.Feld == f.Feld && x.Alt == f.Neu && f.Neu is not null);
                    if (i >= 0) felder[i] = felder[i] with { Alt = f.Alt }; else felder.Add(f);
                }
                neu[^1] = (p.Vorgang == Vorgaenge.Angelegt ? p : o, felder, p.Zeitpunkt);
            }
            else neu.Add((p, p.Felder, p.Zeitpunkt));
        }
        foreach (var (p, felder, _) in neu) p.Aenderungen = System.Text.Json.JsonSerializer.Serialize(felder.Where(f => f.Alt != f.Neu));
        return neu.Select(x => x.P).ToList();
    }
}
