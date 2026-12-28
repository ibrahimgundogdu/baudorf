using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services.Protokollierung;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.App;

/// <summary>Suchprofile in der App. Prüfen, Speichern und Vergleichen übernimmt derselbe Dienst wie im CRM.</summary>
public static partial class AppApi
{
    private const int MaxTreffer = 20;
    private static readonly string[] Vorgeschlagen = ["Ruhrgebiet", "Bergisches Land", "Rheinland", "Nordrhein-Westfalen", "Bundesweit"];

    private static void MapSuchprofile(RouteGroupBuilder g)
    {
        g.MapGet("/suchprofile", SuchprofileAsync);
        g.MapGet("/suchprofile/neu", SuchprofilNeuAsync).RequireAuthorization(CrmRollen.PolicyBearbeiten);
        g.MapGet("/suchprofile/{id:int}", SuchprofilAsync).RequireAuthorization(CrmRollen.PolicyBearbeiten);
        g.MapPost("/suchprofile", SuchprofilSpeichernAsync).RequireAuthorization(CrmRollen.PolicyBearbeiten);
        g.MapPost("/suchprofile/vorschau", SuchprofilVorschauAsync).RequireAuthorization(CrmRollen.PolicyBearbeiten);
        g.MapPost("/suchprofile/{id:int}/loeschen", SuchprofilLoeschenAsync).RequireAuthorization(CrmRollen.PolicyAdmin);
        g.MapGet("/orte", OrteAsync);
    }

    private static async Task<AppSuchprofile> SuchprofileAsync(SuchprofilService profile, string tab = "alle", string? q = null, int? preis = null, int? merkmal = null, int seite = 1)
    {
        seite = Math.Clamp(seite, 1, 10_000);
        var vm = await profile.ListeAsync(tab, Kurz(q, 100), preis, merkmal, seite, ProSeite);
        return new(vm.Gesamt, seite < vm.Seiten,
            [.. SuchprofilService.Preisstufen.Select((p, i) => new AppAuswahl(i + 1, SuchprofilService.Spanne(p.Von, p.Bis, Fmt.EuroKurz)!, 0))],
            [.. vm.Merkmale.Select(m => new AppAuswahl(m.Id, T(m.Name), 0))],
            [.. vm.Zeilen.Select(z =>
            {
                var s = z.Profil;
                var name = Leer(Glatt(s.Kontakt.Anzeigename)) ?? T("Ohne Namen");
                var preisText = SuchprofilService.Spanne(s.KaufpreisVon, s.KaufpreisBis, Fmt.EuroKurz);
                var faktor = SuchprofilService.Spanne(s.FaktorVon, s.FaktorBis, v => Fmt.Zahl(v));
                var zweite = Leer(string.Join(", ", new[] { preisText, faktor is null ? null : $"{T("Faktor")} {faktor}" }.Where(x => x is not null)))
                    ?? Leer(string.Join(", ", s.Merkmale.Where(m => m.Merkmal.Gruppe == "Assetklasse").Take(2).Select(m => T(m.Merkmal.Name))));
                var marke = !s.Aktiv ? new AppMarke(T("Pausiert"), "amber") : z.Treffer > 0 ? new(SuchprofilService.Objekte(z.Treffer), "green") : new(T("Keine Treffer"), "gray");
                return new AppSuchprofil(s.Id, s.KontaktId, name, Fmt.Initialen(name), SuchprofilService.Lage(s) ?? T("Ort offen"), zweite, marke);
            })]);
    }

    private static async Task<IResult> SuchprofilNeuAsync(CrmDbContext db, SuchprofilService profile, ClaimsPrincipal ich) =>
        Results.Ok(await FormularAsync(new() { Vermarktungsart = "Kauf", UmkreisKm = "20" }, null, db, profile, ich));

    private static async Task<IResult> SuchprofilAsync(int id, CrmDbContext db, SuchprofilService profile, ClaimsPrincipal ich, CancellationToken ct)
    {
        if (await profile.LadenAsync(id) is not { } s) return Results.NotFound();
        var nr = id.ToString();
        var angelegt = await db.Protokoll.AsNoTracking().Where(p => p.Bereich == Bereiche.Crm && p.Entitaet == "Suchprofil" && p.EntitaetId == nr && p.Vorgang == Vorgaenge.Angelegt)
            .OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        var text = angelegt is not null ? $"{TF("Angelegt von {0}, {1}", angelegt.Benutzer, Wann(angelegt.Zeitpunkt))}, {T(angelegt.Quelle)}"
            : s.ErstelltAm is { Year: > 1950 } ? TF("Angelegt am {0}", Fmt.Datum(s.ErstelltAm)) : null;
        return Results.Ok(await FormularAsync(SuchprofilService.Form(s), text, db, profile, ich));
    }

    private static async Task<AppSuchprofilFormular> FormularAsync(SuchprofilForm f, string? angelegt, CrmDbContext db, SuchprofilService profile, ClaimsPrincipal ich)
    {
        // Die Vorschau holt die App selbst, sobald das Formular steht.
        await profile.ListenAsync(f, false);
        static AppAuswahl Wahl(Merkmal m) => new(m.Id, T(m.Name), 0);
        static string? Roh(string? zahl) => zahl?.Replace(".", "");
        return new(new(f.Id == 0 ? null : f.Id, f.KontaktId, f.Aktiv, f.Vermarktungsart, SuchprofilService.Teile(f.Orte), int.TryParse(f.UmkreisKm, out var km) ? km : null,
                Roh(f.KaufpreisVon), Roh(f.KaufpreisBis), Roh(f.FlaecheVon), Roh(f.FlaecheBis), Roh(f.FaktorVon), Roh(f.FaktorBis), f.MerkmalIds, f.ObjektartIds, f.Bezeichnung, f.Notiz),
            f.KontaktName is null ? null : Glatt(f.KontaktName), [.. SuchprofilService.Umkreise],
            [.. f.Merkmale.Where(m => m.Gruppe == "Assetklasse").Select(Wahl)], [.. f.Merkmale.Where(m => m.Gruppe != "Assetklasse").Select(Wahl)],
            [.. f.Objektarten.Select(o => new AppAuswahl(o.Id, T(o.Name), 0))], f.Id != 0 && ich.IsInRole(CrmRollen.Admin), angelegt);
    }

    private static SuchprofilForm Form(AppSuchprofilEingabe d) => new()
    {
        Id = d.Id ?? 0, KontaktId = d.KontaktId, Aktiv = d.Aktiv, Vermarktungsart = d.Vermarktungsart, Bezeichnung = Kurz(d.Bezeichnung, 200), Notiz = Kurz(d.Notiz, 4000),
        Orte = Leer(string.Join(", ", d.Orte ?? [])), Umkreis = d.Umkreis is null ? "" : "x", UmkreisKm = d.Umkreis?.ToString(),
        KaufpreisVon = d.KaufpreisVon, KaufpreisBis = d.KaufpreisBis, FlaecheVon = d.FlaecheVon, FlaecheBis = d.FlaecheBis, FaktorVon = d.FaktorVon, FaktorBis = d.FaktorBis,
        MerkmalIds = d.MerkmalIds ?? [], ObjektartIds = d.ObjektartIds ?? [],
    };

    private static async Task<IResult> SuchprofilSpeichernAsync([FromBody] AppSuchprofilEingabe d, CrmDbContext db, SuchprofilService profile, CancellationToken ct)
    {
        var f = Form(d);
        if (f.KontaktId is null) return Grund("Bitte einen Kontakt wählen.");
        if (f.Orte?.Length > 2000) return Grund("Das sind zu viele Orte.");
        Suchprofil? s = new() { ErstelltAm = Zeit.Jetzt };
        if (f.Id != 0 && (s = await profile.LadenAsync(f.Id)) is null) return Results.NotFound();
        var fehler = new ModelStateDictionary();
        await profile.PruefenAsync(f, fehler);
        if (fehler.Values.SelectMany(v => v.Errors).FirstOrDefault() is { } erster) return Results.BadRequest(new { grund = erster.ErrorMessage });
        SuchprofilService.Uebernehmen(f, s);
        await profile.ZuordnenAsync(f, s);
        if (f.Id == 0) db.Suchprofile.Add(s);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { s.Id });
    }

    private static async Task<IResult> SuchprofilLoeschenAsync(int id, CrmDbContext db, SuchprofilService profile, CancellationToken ct)
    {
        if (await profile.LadenAsync(id) is not { } s) return Results.NotFound();
        db.Suchprofile.Remove(s);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Passende Objekte zum gerade ausgefüllten Formular. Speichert nichts.</summary>
    private static async Task<AppVorschau> SuchprofilVorschauAsync([FromBody] AppSuchprofilEingabe d, SuchprofilService profile)
    {
        var v = await profile.VorschauAsync(Form(d));
        var n = v.Passend.Count;
        static AppTreffer Zeile(VorschauZeile z) => new(z.Objekt.Id, z.Objekt.Anzeigename,
            Fmt.Preis(z.Objekt) + (z.Objekt.FaktorIst is { } f ? $", {T("Faktor")} {Fmt.Zahl(f, "0.0")}" : ""), new($"{z.Score} %", z.Score >= MatchingService.MindestScore ? "green" : "gray"), z.Passt, z.Grund);
        return new(!v.Vergleichbar ? T("Noch Nichts zu Vergleichen") : n == 0 ? T("Kein Objekt Passt") : n == 1 ? T("1 Objekt Passt") : TF("{0} Objekte Passen", n),
            !v.Vergleichbar ? T("Noch nichts zu vergleichen") : n == 0 ? T("Kein Objekt passt") : n == 1 ? T("1 Objekt passt") : TF("{0} Objekte passen", n),
            n > 0, !v.Vergleichbar ? T("Sobald ein Ort und ein weiteres Kriterium eingetragen sind, stehen hier die passenden Objekte.") : n > MaxTreffer ? TF("und {0} weitere", n - MaxTreffer) : null,
            [.. v.Passend.Take(MaxTreffer).Select(Zeile)], [.. v.Daneben.Select(Zeile)], v.Unbekannt);
    }

    private static async Task<AppOrte> OrteAsync(OrtsIndex orte, string? q = null)
    {
        var regionen = new List<AppOrt>();
        foreach (var r in Vorgeschlagen)
            if ((await orte.VorschlaegeAsync(r, 1)).FirstOrDefault() is { Name: not null } v) regionen.Add(new(v.Name, v.Zusatz));
        if (await orte.KenntAsync("Kreis Mettmann")) regionen.Insert(1, new("Kreis Mettmann", T("Kreis")));
        return new([.. (await orte.VorschlaegeAsync(Kurz(q, 100) ?? "")).Select(v => new AppOrt(v.Name, v.Zusatz))], regionen);
    }
}
