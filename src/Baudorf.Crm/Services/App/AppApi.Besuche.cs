using System.Security.Claims;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.App;

/// <summary>
/// Besuche und Berichte von Property Care. Die App sammelt Änderungen und Aufnahmen ohne Empfang und sendet sie später,
/// deshalb darf jeder Aufruf mehrmals kommen. Antwort auf eine Änderung ist immer der ganze Bericht.
/// </summary>
public static partial class AppApi
{
    private static void MapBesuche(RouteGroupBuilder g)
    {
        g.MapGet("/besuche", BesucheAsync);
        g.MapGet("/besuche/{id:int}", async (int id, PcDbContext db) => Oder404(await BesuchAsync(db, id, null)));
        g.MapGet("/objekte/{id:int}", async (int id, PcDbContext db) => Oder404(await BesuchAsync(db, null, id)));
        g.MapPost("/besuche/{id:int}/starten", async (int id, ClaimsPrincipal ich, BerichtService berichte) =>
            Oder404(await berichte.StartenAsync(id, ich.Anzeigename()) is int b ? await BerichtAsync(berichte, b) : null));
        g.MapPost("/objekte/{id:int}/starten", async (int id, ClaimsPrincipal ich, BerichtService berichte) =>
            Oder404(await berichte.OhneTerminAsync(id, ich.Anzeigename()) is int b ? await BerichtAsync(berichte, b) : null));

        g.MapGet("/berichte/{id:int}", async (int id, BerichtService berichte) => Oder404(await BerichtAsync(berichte, id)));
        g.MapPost("/berichte/{id:int}/aenderung", BerichtAendernAsync);
        g.MapPost("/berichte/{id:int}/aufnahme", AufnahmeAsync).WithMetadata(new RequestSizeLimitAttribute(BerichtService.MaxVideo + 11 * 1024 * 1024));
        g.MapPost("/berichte/{id:int}/angebot", AngebotAsync).WithMetadata(new RequestSizeLimitAttribute(16 * 1024 * 1024));
        g.MapPost("/berichte/{id:int}/veroeffentlichen", VeroeffentlichenAsync);
        g.MapPost("/schluessel/{id:int}/zurueck", SchluesselZurueckAsync);

        g.MapGet("/foto/{id:int}", async (int id, PcDbContext db, IDateiSpeicher speicher, HttpContext ctx) =>
            await BildAsync(await db.Fotos.Where(f => f.Id == id).Select(f => f.VorschauPfad ?? f.Pfad).FirstOrDefaultAsync(), speicher, ctx));
        g.MapGet("/titelbild/{id:int}", async (int id, PcDbContext db, IDateiSpeicher speicher, HttpContext ctx) =>
            await BildAsync(await db.Objekte.Where(o => o.Id == id).Select(o => o.TitelbildPfad).FirstOrDefaultAsync(), speicher, ctx));
    }

    private static IResult Oder404(object? daten) => daten is null ? Results.NotFound() : Results.Ok(daten);

    private static async Task<IResult> BildAsync(string? pfad, IDateiSpeicher speicher, HttpContext ctx) =>
        pfad is not null && await speicher.OeffnenAsync(pfad, ctx.RequestAborted) is { } d ? Results.Stream(d.Inhalt, d.ContentType) : Results.NotFound();

    // ---------------- Besuche

    private static async Task<AppBesuche> BesucheAsync(PcDbContext db, CancellationToken ct)
    {
        DateTime heute = Zeit.Jetzt.Date, von = Ortszeit.Utc(heute), bis = Ortszeit.Utc(heute.AddDays(15));
        var entwuerfe = await db.Berichte.AsNoTracking().Include(b => b.Objekt).Where(b => !b.Veroeffentlicht).OrderByDescending(b => b.Beginn).Take(20)
            .Select(b => new { b.Id, b.Nummer, b.Objekt, b.Beginn, b.BesuchId }).ToListAsync(ct);
        var begonnen = entwuerfe.Select(e => e.BesuchId).ToList();
        var besuche = await db.Besuche.AsNoTracking().Include(b => b.Objekt)
            .Where(b => b.Objekt.Aktiv && b.GeplantAm >= von && b.GeplantAm < bis && !begonnen.Contains(b.Id) && !db.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht))
            .OrderBy(b => b.GeplantAm).Take(30).ToListAsync(ct);
        var objekte = await db.Objekte.AsNoTracking().Where(o => o.Aktiv).OrderBy(o => o.Ort).ThenBy(o => o.Id).Take(200).ToListAsync(ct);
        return new AppBesuche(
            [.. entwuerfe.Select(e => new AppBesuchZeile(e.Id, BerichtService.Name(e.Objekt), TF("Bericht Nr. {0}", e.Nummer), CareFmt.Kurz(Ortszeit.Lokal(e.Beginn))))],
            [.. besuche.Select(b => new AppBesuchZeile(b.Id, BerichtService.Name(b.Objekt), b.Objekt.Adresse, BesuchWann(Ortszeit.Lokal(b.GeplantAm))))],
            [.. objekte.Select(o => new AppBesuchZeile(o.Id, BerichtService.Name(o), o.Adresse, null))]);
    }

    private static string BesuchWann(DateTime lokal) => (lokal.Date - Zeit.Jetzt.Date).Days switch
    {
        0 => TF("Heute um {0}", CareFmt.Uhr(lokal)),
        1 => TF("Morgen um {0}", CareFmt.Uhr(lokal)),
        _ => TF("{0} um {1}", CareFmt.Tag(lokal), CareFmt.Uhr(lokal)),
    };

    /// <summary>Geplanter Besuch oder, ohne Termin, nur das Objekt.</summary>
    private static async Task<AppBesuch?> BesuchAsync(PcDbContext db, int? besuchId, int? objektId)
    {
        var b = besuchId is null ? null : await db.Besuche.AsNoTracking().FirstOrDefaultAsync(x => x.Id == besuchId);
        if (besuchId is not null && b is null) return null;
        var o = await db.Objekte.AsNoTracking().FirstOrDefaultAsync(x => x.Id == (b == null ? objektId : b.ObjektId));
        if (o is null || (b is null && !o.Aktiv)) return null;
        var bericht = b is null ? null : await db.Berichte.AsNoTracking().Where(r => r.BesuchId == b.Id).Select(r => new { r.Id, r.Veroeffentlicht }).FirstOrDefaultAsync();
        return new AppBesuch(b?.Id, o.Id, BerichtService.Name(o), $"{o.Adresse}, {o.Ort}", o.TitelbildPfad is not null,
            b is null ? null : BesuchWann(Ortszeit.Lokal(b.GeplantAm)), Leer(b?.Durch),
            [.. (await db.SchluesselSaetze.AsNoTracking().Where(s => s.ObjektId == o.Id).OrderBy(s => s.Reihenfolge).ThenBy(s => s.Id).ToListAsync()).Select(s => new AppFeld(s.Bezeichnung, s.Ort))],
            Leer(b?.KundenWunsch), [.. BerichtService.Zeilen(b?.Aufgaben)], bericht?.Id, bericht?.Veroeffentlicht == true);
    }

    // ---------------- Bericht

    private static async Task<AppBericht?> BerichtAsync(BerichtService berichte, int id)
    {
        if (await berichte.EditorAsync(id) is not { } vm) return null;
        var b = vm.Bericht;
        static long Ms(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        return new AppBericht(b.Id, b.Nummer, b.ObjektId, vm.ObjektName, b.Objekt.TitelbildPfad is not null, b.Veroeffentlicht,
            Ms(b.Beginn), $"{vm.Beginn:yyyy-MM-dd}", CareFmt.Uhr(vm.Beginn), vm.Ende is { } e ? CareFmt.Uhr(e) : null,
            b.Zusammenfassung, b.InnenTemperatur?.ToString("0.0", Fmt.De), b.Luftfeuchte?.ToString(), b.Witterung, b.DurchgefuehrtVon, Leer(vm.Wunsch),
            [.. b.Aufgaben.OrderBy(a => a.Reihenfolge).Select(a => new AppBesuchAufgabe(a.Id, a.Text, a.Erledigt))],
            [.. b.PruefPunkte.OrderBy(p => p.Reihenfolge).Select(p => new AppPunkt(p.Id, T(p.Gruppe), T(p.Bezeichnung), !p.Geprueft ? "offen" : p.Ok ? "ok" : "mangel",
                p.Ergebnis, BerichtService.InOrdnung(p.Bezeichnung), p.Bezeichnung))],
            [.. vm.Zaehler.Select(z => new AppZaehler(z.Art, T(z.Art), z.Einheit, z.Wert is { } w ? CareFmt.Stand(w) : null, z.Zuletzt, z.Ueblich))],
            vm.Hinweise,
            [.. vm.Raeume.Select(r => new AppRaum(r, T(r)))],
            [.. b.Fotos.OrderBy(f => f.Reihenfolge).Select(f => new AppFoto(f.Id, f.ClientId, f.Raum, Ms(f.AufgenommenAm), f.PruefPunktId, f.Video, f.Dauer ?? 0))],
            [.. vm.Empfaenger.Select(p => new AppEmpfaenger(p.Id, p.Name))]);
    }

    private static async Task<IResult> BerichtAendernAsync(int id, [FromBody] AppBerichtAenderung d, ClaimsPrincipal ich, PcDbContext db, BerichtService berichte, CancellationToken ct)
    {
        if (!await db.Berichte.AnyAsync(b => b.Id == id, ct)) return Results.NotFound();
        try
        {
            await (d switch
            {
                { Art: "feld", Name: { } feld } => berichte.FeldAsync(id, feld, d.Wert),
                { Art: "punkt", Id: { } punkt } => berichte.PunktAsync(id, punkt, d.Name ?? "offen", d.Wert),
                { Art: "aufgabe", Id: { } aufgabe } => berichte.AufgabeAsync(id, aufgabe, d.Wert == "true"),
                { Art: "zaehler", Name: { } zaehler } => berichte.ZaehlerAsync(id, zaehler, d.Wert),
                { Art: "raum", ClientId: { } foto } => berichte.FotoRaumAsync(id, foto, d.Wert),
                { Art: "foto-weg", ClientId: { } foto } => berichte.FotoLoeschenAsync(id, foto),
                { Art: "hinweis", Hinweis: { } h } => berichte.HinweisAsync(id, h, null, ich.Anzeigename(), ct),
                { Art: "hinweis-weg", ClientId: { } hinweis } => berichte.HinweisLoeschenAsync(id, hinweis),
                _ => throw new CareEingabeException("Unbekanntes Feld."),
            });
        }
        catch (CareEingabeException e) { return Results.BadRequest(new { grund = e.Message }); }
        db.ChangeTracker.Clear();
        return Oder404(await BerichtAsync(berichte, id));
    }

    // ---------------- Dateien: der Inhalt steht unverpackt im Rumpf der Anfrage

    /// <summary>Große Dateien nicht im Arbeitsspeicher halten. Die Zwischendatei löscht sich beim Schließen.</summary>
    private static async Task<FileStream> RumpfAsync(HttpContext ctx)
    {
        var f = new FileStream(Path.Combine(Path.GetTempPath(), $"app-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            await ctx.Request.Body.CopyToAsync(f, ctx.RequestAborted);
            return f;
        }
        catch
        {
            await f.DisposeAsync();
            throw;
        }
    }

    /// <param name="zeit">Aufnahmezeit in Millisekunden seit 1970</param>
    /// <param name="standbild">nur bei Videos: so viele Bytes am Anfang sind das Standbild, danach kommt das Video</param>
    private static async Task<IResult> AufnahmeAsync(int id, Guid clientId, long zeit, HttpContext ctx, PcDbContext db, BerichtService berichte, CancellationToken ct,
        string? raum = null, int? punkt = null, int dauer = 0, long standbild = 0)
    {
        if (!await db.Berichte.AnyAsync(b => b.Id == id, ct)) return Results.NotFound();
        await using var f = await RumpfAsync(ctx);
        if (standbild < 0 || standbild > f.Length) return Grund("Das Foto konnte nicht gelesen werden (JPG, PNG oder WebP bis 10 MB).");
        IFormFile bild = new FormFile(f, 0, standbild > 0 ? standbild : f.Length, "datei", "aufnahme.jpg");
        var video = standbild > 0 ? new FormFile(f, standbild, f.Length - standbild, "video", "aufnahme.mp4") : null;
        try { return Results.Ok(new { Id = await berichte.FotoAsync(id, clientId, raum, zeit, punkt, bild, ct, video, dauer, nachreichen: true) }); }
        catch (CareEingabeException e) { return Results.BadRequest(new { grund = e.Message }); }
    }

    /// <summary>Angebot als PDF zu einem Hinweis, der schon gespeichert ist.</summary>
    private static async Task<IResult> AngebotAsync(int id, Guid clientId, HttpContext ctx, ClaimsPrincipal ich, BerichtService berichte, CancellationToken ct, string? name = null)
    {
        if ((await berichte.EditorAsync(id))?.Hinweise.FirstOrDefault(x => x.ClientId == clientId) is not { } h) return Results.NotFound();
        await using var f = await RumpfAsync(ctx);
        try { await berichte.HinweisAsync(id, h, new FormFile(f, 0, f.Length, "pdf", Kurz(name, 160) ?? "Angebot.pdf"), ich.Anzeigename(), ct); }
        catch (CareEingabeException e) { return Results.BadRequest(new { grund = e.Message }); }
        return Results.NoContent();
    }

    // ---------------- Abschluss

    private static async Task<IResult> VeroeffentlichenAsync(int id, [FromBody] AppVeroeffentlichenEingabe d, PcDbContext db, BerichtService berichte, CancellationToken ct)
    {
        if (await db.Berichte.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct) is not { } b) return Results.NotFound();
        (List<string> Benachrichtigt, List<string> Fehlgeschlagen) an = ([], []);
        // Schon veröffentlicht: die Antwort beim ersten Mal kam nicht an. Nicht noch einmal benachrichtigen.
        if (!b.Veroeffentlicht)
            try { an = await berichte.VeroeffentlichenAsync(id, d.Empfaenger ?? [], ct); }
            catch (CareEingabeException e) { return Results.BadRequest(new { grund = e.Message }); }

        var ab = DateTime.UtcNow;
        var naechster = await db.Besuche.AsNoTracking().Where(x => x.ObjektId == b.ObjektId && x.Id != b.BesuchId && x.GeplantAm > ab).OrderBy(x => x.GeplantAm).FirstOrDefaultAsync(CancellationToken.None);
        var schluessel = await db.SchluesselSaetze.AsNoTracking().Where(s => s.ObjektId == b.ObjektId && s.Status == SchluesselStatus.Verwahrt)
            .Where(s => !db.Schluessel.Any(e => e.ObjektId == s.ObjektId && e.SchluesselName == s.Bezeichnung && e.Zeitpunkt >= b.Beginn))
            .OrderBy(s => s.Reihenfolge).ToListAsync(CancellationToken.None);
        return Results.Ok(new AppVeroeffentlicht(an.Benachrichtigt, an.Fehlgeschlagen, b.Veroeffentlicht, naechster is null ? null : BesuchWann(Ortszeit.Lokal(naechster.GeplantAm)),
            [.. schluessel.Select(s => new AppSchluessel(s.Id, s.Bezeichnung, s.Ort))]));
    }

    /// <summary>Nach dem Besuch liegt der Schlüssel wieder an seinem Platz. Steht im Zutrittsprotokoll, das auch der Kunde sieht.</summary>
    private static async Task<IResult> SchluesselZurueckAsync(int id, ClaimsPrincipal ich, PcDbContext db, CancellationToken ct)
    {
        if (await db.SchluesselSaetze.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct) is not { } s) return Results.NotFound();
        var ab = DateTime.UtcNow.AddHours(-1);
        const string anlass = "Kontrollgang, Schlüssel zurückgelegt";
        if (!await db.Schluessel.AnyAsync(e => e.ObjektId == s.ObjektId && e.SchluesselName == s.Bezeichnung && e.Anlass == anlass && e.Zeitpunkt > ab, ct))
        {
            var wer = Kurz(ich.Anzeigename(), 120);
            db.Schluessel.Add(new SchluesselEintrag { ObjektId = s.ObjektId, Zeitpunkt = DateTime.UtcNow, Person = wer, Anlass = anlass, SchluesselName = s.Bezeichnung, Text = $"{anlass}: {wer}" });
            await db.SaveChangesAsync(ct);
        }
        return Results.NoContent();
    }
}

/// <summary>Id ist je nach Liste die des Berichts, des Besuchs oder des Objekts.</summary>
public sealed record AppBesuchZeile(int Id, string Name, string Info, string? Zeit);
public sealed record AppBesuche(List<AppBesuchZeile> Entwuerfe, List<AppBesuchZeile> Geplant, List<AppBesuchZeile> Objekte);
/// <param name="Id">null: ohne Termin</param>
public sealed record AppBesuch(int? Id, int ObjektId, string Name, string Adresse, bool Bild, string? Wann, string? Durch, List<AppFeld> Schluessel,
    string? Wunsch, List<string> Aufgaben, int? BerichtId, bool Veroeffentlicht);

public sealed record AppBesuchAufgabe(int Id, string Text, bool Erledigt);
/// <param name="Zustand">offen, ok oder mangel</param>
/// <param name="InOrdnung">Vorschlag für das Ergebnis beim Abhaken</param>
/// <param name="NameDe">So steht der Punkt im Bericht, für Titel und Räume, die der Kunde liest</param>
public sealed record AppPunkt(int Id, string Gruppe, string Name, string Zustand, string Ergebnis, string InOrdnung, string NameDe);
public sealed record AppZaehler(string Art, string Name, string Einheit, string? Wert, decimal? Zuletzt, decimal? Ueblich);
public sealed record AppRaum(string Wert, string Name);
public sealed record AppFoto(int Id, Guid? ClientId, string Raum, long Zeit, int? PunktId, bool Video, int Dauer);
public sealed record AppEmpfaenger(int Id, string Name);
/// <summary>Beginn in Millisekunden seit 1970. Datum und Uhrzeiten sind deutsche Ortszeit.</summary>
public sealed record AppBericht(int Id, int Nummer, int ObjektId, string Name, bool Bild, bool Veroeffentlicht, long BeginnMs, string Datum, string Beginn, string? Ende,
    string? Zusammenfassung, string? InnenTemperatur, string? Luftfeuchte, string? Witterung, string DurchgefuehrtVon, string? Wunsch,
    List<AppBesuchAufgabe> Aufgaben, List<AppPunkt> Punkte, List<AppZaehler> Zaehler, List<CareHinweisDaten> Hinweise, List<AppRaum> Raeume, List<AppFoto> Fotos, List<AppEmpfaenger> Empfaenger);

/// <summary>Eine einzelne Änderung am Entwurf. Art: feld, punkt, aufgabe, zaehler, raum, foto-weg, hinweis oder hinweis-weg.</summary>
public sealed record AppBerichtAenderung(string? Art, string? Name, string? Wert, int? Id, Guid? ClientId, CareHinweisDaten? Hinweis);
public sealed record AppVeroeffentlichenEingabe(int[]? Empfaenger);
public sealed record AppSchluessel(int Id, string Name, string Ort);
/// <param name="War">war schon veröffentlicht</param>
public sealed record AppVeroeffentlicht(List<string> Benachrichtigt, List<string> Fehlgeschlagen, bool War, string? Naechster, List<AppSchluessel> Schluessel);
