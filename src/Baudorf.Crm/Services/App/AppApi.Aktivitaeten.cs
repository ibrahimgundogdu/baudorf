using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Protokollierung;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.App;

/// <summary>Aktivitäten in der App: dieselbe Liste und dieselben Rechte wie /aktivitaeten im CRM.</summary>
public static partial class AppApi
{
    private static void MapAktivitaeten(RouteGroupBuilder g)
    {
        g.MapGet("/zahlen", ZahlenAsync);
        g.MapGet("/aktivitaeten", AktivitaetenAsync);
        g.MapGet("/aktivitaeten/anzahl", async (ClaimsPrincipal ich, ChronikService chronik, [AsParameters] AppChronikFilter f) => new AppAnzahl(await chronik.ZaehlenAsync(Filter(f), ich)));
        g.MapGet("/aktivitaeten/personen", (ClaimsPrincipal ich, ChronikService chronik) => chronik.PersonenAsync(ich.Anzeigename(), null));
        g.MapGet("/aktivitaeten/{schluessel}", AktivitaetAsync);
        g.MapPost("/eintraege", EintragNeuAsync);
        g.MapPost("/eintraege/{id:int}", EintragAendernAsync);
        g.MapPost("/eintraege/{id:int}/loeschen", EintragLoeschenAsync);
    }

    /// <summary>Kleine Zahlen im Menü "Mehr".</summary>
    private static async Task<AppZahlen> ZahlenAsync(ClaimsPrincipal ich, CrmDbContext db, KalenderService kalender, ChronikService chronik, CancellationToken ct)
    {
        var (name, heute) = (ich.Anzeigename(), Zeit.Heute);
        return new((await kalender.LadenAsync(heute, heute.AddDays(1), name, ich)).Count, await chronik.ZaehlenAsync(new("", null, heute, heute, null), ich),
            await db.Aktivitaeten.CountAsync(a => a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt && (a.Zustaendig == name || a.Zustaendig == null || a.Zustaendig == ""), ct));
    }

    private static ChronikFilter Filter(AppChronikFilter f)
    {
        var (von, bis) = f.Von > f.Bis ? (f.Bis, f.Von) : (f.Von, f.Bis);
        return new(ChronikArten.Reiter.Any(r => r.Wert == f.Art) ? f.Art! : "", Kurz(f.Person, 200), von, bis, Kurz(f.Q, 100), f.KontaktId, f.ObjektId);
    }

    private static async Task<AppAktivitaeten> AktivitaetenAsync(ClaimsPrincipal ich, ChronikService chronik, [AsParameters] AppChronikFilter f, int seite = 1)
    {
        var (zeilen, mehr) = await chronik.LadenAsync(Filter(f), Math.Clamp(seite, 1, 1000), ich);
        return new(mehr, [.. zeilen.Select(z => new AppAktivitaet(z.Schluessel, z.Art, ChronikArten.Ton(z.Art), Tagestitel(z.Tag), Glatt(ChronikService.Titel(z)), ChronikService.Zeile2(z),
            Von(z), z.Uhr, z.Art is ChronikArten.Termin or ChronikArten.Aufgabe ? (int)z.Id : null))]);
    }

    private static string Tagestitel(DateOnly? tag)
    {
        if (tag is not { } t) return T("Ohne Datum");
        var (heute, lokal) = (Zeit.Heute, t.ToDateTime(default));
        return t == heute ? T("Heute") : t == heute.AddDays(-1) ? T("Gestern") : t.Year == heute.Year ? CareFmt.Tag(lokal) : CareFmt.TagJahr(lokal);
    }

    /// <summary>"Telefonat von Andrea". Nur bei Vor- und Nachname reicht der Vorname.</summary>
    private static string Von(ChronikZeile z)
    {
        var art = T(ChronikArten.Name(z.Art));
        if (z.Wer is not { } wer) return art;
        if (wer == EingangService.Verfasser) return art + (IstEn ? " from the website" : " von der Website");
        return $"{art} {(IstEn ? "by" : "von")} {(wer.Split(' ') is [var vorname, _] ? vorname : wer)}";
    }

    /// <summary>"heute um 11:05" oder "Montag, 4. Januar 2027, 11:05 Uhr". Alte Einträge haben oft keine Uhrzeit.</summary>
    private static string Wann(DateTime d)
    {
        if (d.TimeOfDay == TimeSpan.Zero) return CareFmt.TagJahr(d);
        var tag = DateOnly.FromDateTime(d);
        return tag == Zeit.Heute ? TF("heute um {0}", CareFmt.Uhr(d)) : tag == Zeit.Heute.AddDays(-1) ? TF("gestern um {0}", CareFmt.Uhr(d)) : $"{CareFmt.TagJahr(d)}, {CareFmt.UhrText(d)}";
    }

    private static async Task<IResult> AktivitaetAsync(string schluessel, ClaimsPrincipal ich, CrmDbContext db, ChronikService chronik, CancellationToken ct)
    {
        if (await chronik.EinerAsync(schluessel, ich) is not { } z) return Results.NotFound();
        var wer = $"{z.Wer ?? T("Nicht erfasst")}, {(z.Zeit is { } t ? Wann(t) : T("Ohne Datum"))}";
        var marken = new List<AppMarke> { new(T(ChronikArten.Name(z.Art)), ChronikArten.Ton(z.Art)) };
        var kopf = T(ChronikArten.Name(z.Art));
        if (z.Herkunft != "a") return Results.Ok(await AenderungAsync(z, kopf, marken, wer, ich, db, ct));

        var a = await db.Aktivitaeten.AsNoTracking().Include(x => x.Kategorie).Include(x => x.Objekt).ThenInclude(o => o!.Objektart)
            .Include(x => x.Kontakt).ThenInclude(k => k!.Kommunikation).FirstOrDefaultAsync(x => x.Id == z.Id, ct);
        if (a is null) return Results.NotFound();
        if (z.Kategorie is { } kat && z.Art != ChronikArten.Telefonat) marken.Add(new(T(kat), "gray"));
        var nr = a.Id.ToString();
        var angelegt = await db.Protokoll.AsNoTracking().Where(p => p.Bereich == Bereiche.Crm && p.Entitaet == "Aktivitaet" && p.EntitaetId == nr && p.Vorgang == Vorgaenge.Angelegt)
            .OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        var notiz = a.Typ == AktivitaetTypen.Notiz;
        var text = notiz ? ChronikService.NotizText(z) : z.Text;
        var darf = notiz && TerminService.DarfLoeschen(a, ich);
        return Results.Ok(new AppEintrag(z.Schluessel, z.Art, kopf, Glatt(ChronikService.Titel(z)), wer, marken, T(z.Art == ChronikArten.Anfrage ? "Anfrage" : "Notiz"), Leer(text), [], null,
            a.KontaktId, a.Kontakt is null ? null : Glatt(a.Kontakt.Anzeigename), a.Kontakt is null ? null : Tel(Nummer(a.Kontakt)),
            a.ObjektId, a.Objekt?.Anzeigename, a.Objekt is null ? null : Leer(string.Join(", ", new[] { T(a.Objekt.Objektart?.Name), a.Objekt.Ort }.Where(x => !string.IsNullOrWhiteSpace(x)))),
            null, angelegt is null ? null : $"{TF("Angelegt von {0}, {1}", angelegt.Benutzer, Wann(angelegt.Zeitpunkt))}, {T(angelegt.Quelle)}",
            darf ? a.Id : null, darf ? new(text, z.Art == ChronikArten.Telefonat, a.KontaktId, a.ObjektId) : null));
    }

    private static async Task<AppEintrag> AenderungAsync(ChronikZeile z, string kopf, List<AppMarke> marken, string wer, ClaimsPrincipal ich, CrmDbContext db, CancellationToken ct)
    {
        var (bereich, entitaet, nr) = (z.Bereich!, z.Entitaet!, z.EntitaetId!);
        var alle = await db.Protokoll.AsNoTracking().Where(p => p.Bereich == bereich && p.Entitaet == entitaet && p.EntitaetId == nr).OrderByDescending(p => p.Id).Take(1000).ToListAsync(ct);
        var angelegt = alle.LastOrDefault(p => p.Vorgang == Vorgaenge.Angelegt);
        var geloescht = alle.FirstOrDefault(p => p.Vorgang == Vorgaenge.Geloescht);
        Data.Protokoll? eintrag = null;
        if (z.Herkunft == "p")
        {
            eintrag = HerkunftViewComponent.Zusammenfassen(alle, entitaet == "Bericht").FirstOrDefault(p => p.Id == z.Id) ?? await db.Protokoll.AsNoTracking().FirstOrDefaultAsync(p => p.Id == z.Id, ct);
            z.Aenderungen = eintrag?.Aenderungen ?? z.Aenderungen;
        }
        var weg = z.Vorgang == Vorgaenge.Geloescht;
        var einspaltig = weg || z.Vorgang == Vorgaenge.Angelegt;
        var felder = ChronikService.Felder(z).Select(f =>
        {
            string? W(string? w) => w is null ? null : Feldnamen.Wert(f.Feld, w);
            return new AppWechsel(Feldnamen.Text(f.Feld), einspaltig ? null : W(f.Alt) ?? T("leer"), W(weg ? f.Neu ?? f.Alt : f.Neu) ?? T("leer"));
        }).ToList();

        var name = T(Datensaetze.Name(bereich, entitaet));
        var info = string.Join("\n", new[]
        {
            bereich == Bereiche.Web ? name + ", baudorf.de" : bereich == Bereiche.Care ? name + ", Property Care" : name,
            angelegt is null ? null : TF("Angelegt von {0}, {1}", angelegt.Benutzer, Wann(angelegt.Zeitpunkt)),
            geloescht is null ? null : TF("Gelöscht von {0}, {1}", geloescht.Benutzer, Wann(geloescht.Zeitpunkt)),
        }.Where(x => x is not null));

        // Was die App selbst zeigen kann, öffnet sie selbst, den Rest im Browser.
        string? ziel = null;
        var link = geloescht is null ? Datensaetze.Link(bereich, entitaet, nr) : null;
        if (link is not null && bereich == Bereiche.Crm && int.TryParse(nr, out var id))
        {
            ziel = entitaet switch
            {
                "Kontakt" => "kontakt", "Objekt" => "objekt", "Eingang" => "anfrage",
                "Suchprofil" when ich.KannBearbeiten() => "suchprofil",
                "Aktivitaet" => await db.Aktivitaeten.Where(a => a.Id == id).Select(a => a.Typ).FirstOrDefaultAsync(ct) is { } typ ? typ == AktivitaetTypen.Notiz ? "eintrag" : "termin" : null,
                _ => null,
            };
            if (ziel is null && entitaet is ("Suchprofil" or "Aktivitaet")) link = null;
        }
        else id = 0;
        var titel = Glatt(ChronikService.Titel(z));
        return new(z.Schluessel, z.Art, kopf, titel, wer, marken,
            T(weg ? "Gelöscht" : z.Vorgang == Vorgaenge.Angelegt ? "Angaben beim Anlegen" : "Was Sich Geändert Hat"),
            felder.Count > 0 ? null : weg ? T("Der Inhalt wurde beim Löschen nicht aufbewahrt.") : ChronikService.Aenderungstext(z), felder,
            eintrag is null ? null : new(T(eintrag.Quelle), Leer(string.Join(", ", new[] { eintrag.Geraet, eintrag.Ip is not null && ich.IsInRole(CrmRollen.Admin) ? "IP " + eintrag.Ip : null }.Where(x => x is not null)))),
            null, null, null, null, null, null, new(titel, info, ziel, id, link), null, null, null);
    }

    // ---------------- Notiz und Telefonat

    /// <summary>Notiz oder festgehaltener Anruf an einem Kontakt oder Objekt.</summary>
    private static async Task<IResult> EintragNeuAsync([FromBody] AppEintragEingabe d, ClaimsPrincipal ich, CrmDbContext db, CancellationToken ct)
    {
        var a = new Aktivitaet { Typ = AktivitaetTypen.Notiz, Erledigt = true, ErstelltVon = ich.Anzeigename(), ErstelltAm = Zeit.Jetzt };
        if (await EintragFuellenAsync(a, d, db, ct) is { } fehler) return fehler;
        db.Aktivitaeten.Add(a);
        if (d.KontaktId is not null && await db.Kontakte.FindAsync([d.KontaktId], ct) is { } k) k.LetzterKontaktAm = Zeit.Heute;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { a.Id });
    }

    private static async Task<IResult> EintragAendernAsync(int id, [FromBody] AppEintragEingabe d, ClaimsPrincipal ich, CrmDbContext db, CancellationToken ct)
    {
        if (await db.Aktivitaeten.Include(x => x.Kategorie).FirstOrDefaultAsync(x => x.Id == id && x.Typ == AktivitaetTypen.Notiz, ct) is not { } a) return Results.NotFound();
        if (!TerminService.DarfLoeschen(a, ich)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        if (await EintragFuellenAsync(a, d, db, ct) is { } fehler) return fehler;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> EintragLoeschenAsync(int id, ClaimsPrincipal ich, CrmDbContext db, CancellationToken ct)
    {
        if (await db.Aktivitaeten.FirstOrDefaultAsync(x => x.Id == id && x.Typ == AktivitaetTypen.Notiz, ct) is not { } a) return Results.NotFound();
        if (!TerminService.DarfLoeschen(a, ich)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        db.Aktivitaeten.Remove(a);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult?> EintragFuellenAsync(Aktivitaet a, AppEintragEingabe d, CrmDbContext db, CancellationToken ct)
    {
        if (Kurz(d.Text, 8000) is not { } text) return Grund("Die Notiz ist leer.");
        if (await FehltAsync(db, d.KontaktId, d.ObjektId, ct)) return Grund("Dieser Eintrag ist nicht mehr vorhanden.");
        (a.Titel, a.Beschreibung) = d.Anruf ? (NotizForm.KategorieTelefonat, text) : KalenderService.NotizTitel(text);
        (a.KontaktId, a.ObjektId) = (d.KontaktId, d.ObjektId);
        // Andere Kategorien (zum Beispiel Mail) bleiben beim Bearbeiten stehen
        if (d.Anruf) a.KategorieId = await db.Aktivitaetskategorien.Where(k => k.Name == NotizForm.KategorieTelefonat).Select(k => (int?)k.Id).FirstOrDefaultAsync(ct);
        else if (a.Kategorie?.Name == NotizForm.KategorieTelefonat) a.KategorieId = null;
        return null;
    }
}
