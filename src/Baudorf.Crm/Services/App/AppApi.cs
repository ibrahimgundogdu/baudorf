using Baudorf.Crm.Services.Web;
using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services.Care;
using Baudorf.Shared.Eingang;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.App;

/// <summary>
/// /api/app/…: Schnittstelle der Android-App. Zugang nur mit einem Zugriffstoken, das Baudorf ID für die App
/// ausgestellt hat (Empfänger "crm-api"). Das Anmelde-Cookie des CRM gilt hier nicht, deshalb braucht es
/// auch keinen Schutz gegen fremde Formulare. Rechte sind dieselben wie auf den CRM-Seiten.
/// </summary>
public static partial class AppApi
{
    public const string Schema = "AppApi";
    public const string Empfaenger = "crm-api";
    private const int ProSeite = 50;

    public static void MapAppApi(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/app").RequireAuthorization(Schema).WithMetadata(new RequestSizeLimitAttribute(64 * 1024))
            .AddEndpointFilter(async (ctx, next) =>
            {
                // Kundendaten nie in einem Zwischenspeicher ablegen.
                ctx.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(ctx);
            })
            .AddEndpointFilter(PruefenAsync);
        MapTelefon(app, g);
        g.MapGet("/ich", IchAsync);
        g.MapGet("/heute", HeuteAsync);

        g.MapGet("/eingang", EingangAsync);
        g.MapGet("/eingang/{id:int}", EingangDetailAsync);
        g.MapPost("/eingang/{id:int}/status", EingangStatusAsync).RequireAuthorization(CrmRollen.PolicyBearbeiten);
        g.MapPost("/eingang/{id:int}/notiz", EingangNotizAsync).RequireAuthorization(CrmRollen.PolicyBearbeiten);

        g.MapGet("/aufgaben", AufgabenAsync);
        g.MapPost("/aufgaben", AufgabeNeuAsync);
        g.MapPost("/aufgaben/{id:int}/erledigt", AufgabeErledigtAsync);
        g.MapGet("/kalender", KalenderAsync);
        g.MapPost("/kalender", TerminSpeichernAsync);
        g.MapGet("/kalender/arten", TerminArtenAsync);
        g.MapGet("/kalender/{id:int}", TerminAsync);
        g.MapPost("/kalender/{id:int}/verschieben", TerminVerschiebenAsync);
        g.MapPost("/kalender/{id:int}/erledigt", TerminErledigtAsync);
        g.MapPost("/kalender/{id:int}/loeschen", TerminLoeschenAsync);
        g.MapGet("/personen", (ClaimsPrincipal ich, KalenderService kalender) => kalender.PersonenAsync(ich.Anzeigename()));
        MapAktivitaeten(g);
        MapSuchprofile(g);
        MapGeraet(g);
        if (app.ServiceProvider.GetRequiredService<CareStatus>().Aktiv) MapBesuche(g.MapGroup("/care").RequireAuthorization(CrmRollen.PolicyCare));
        MapHinweise(g);

        g.MapGet("/kontakte", KontakteAsync);
        g.MapGet("/kontakte/{id:int}", KontaktDetailAsync);
        g.MapGet("/objekte", ObjekteAsync);
        g.MapGet("/objekte/{id:int}", ObjektDetailAsync);
    }

    // ---------------- Ich und Heute

    private static async Task<AppIch> IchAsync(ClaimsPrincipal ich, CrmDbContext db, EingangService eingang, CareStatus care, CancellationToken ct) =>
        new(ich.Anzeigename(), ich.Vorname(), Fmt.Initialen(ich.Anzeigename()), ich.RolleText(), ich.KannBearbeiten(), care.Aktiv && ich.DarfCare(),
            await eingang.Sichtbar(ich).CountAsync(e => e.Status == EingangStatus.Neu, ct), await UngelesenAsync(db, ich, ct));

    private static async Task<AppHeute> HeuteAsync(ClaimsPrincipal ich, CrmDbContext db, EingangService eingang, KalenderService kalender, CancellationToken ct)
    {
        var name = ich.Anzeigename();
        var neu = eingang.Sichtbar(ich).AsNoTracking().Where(e => e.Status == EingangStatus.Neu);
        var offen = db.Aktivitaeten.AsNoTracking().Where(a => a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt && (a.Zustaendig == name || a.Zustaendig == null || a.Zustaendig == ""));
        var heute = Zeit.Heute;
        // Aufgaben stehen darunter in einer eigenen Liste.
        var termine = (await kalender.LadenAsync(heute, heute.AddDays(1), name, ich)).Where(e => e.Art != KalenderArten.Aufgabe);
        var aufgaben = await Sortiert(offen.Include(a => a.Kontakt).Include(a => a.Objekt).Include(a => a.Kategorie)).Take(5).ToListAsync(ct);
        return new AppHeute(
            Zeit.Jetzt.ToString(IstEn ? "dddd, d MMMM" : "dddd, d. MMMM", Kultur),
            await neu.CountAsync(ct),
            [.. (await neu.OrderByDescending(e => e.ErstelltAm).ThenByDescending(e => e.Id).Take(3).ToListAsync(ct)).Select(Anfrage)],
            [.. termine.Select(Termin)],
            await offen.CountAsync(ct),
            [.. aufgaben.Select(Aufgabe)],
            await UngelesenAsync(db, ich, ct));
    }

    // ---------------- Eingang

    private static async Task<AppAnfragen> EingangAsync(ClaimsPrincipal ich, EingangService eingang, CareStatus care, CancellationToken ct, string filter = "offen", int seite = 1)
    {
        var basis = eingang.Sichtbar(ich).AsNoTracking();
        var offen = basis.Where(e => e.Status != EingangStatus.Erledigt);
        var q = filter switch
        {
            "web" => offen.Where(e => e.Quelle == EingangQuellen.Web),
            "care" => offen.Where(e => e.Quelle == EingangQuellen.Care),
            "erledigt" => basis.Where(e => e.Status == EingangStatus.Erledigt),
            _ => offen,
        };
        var zeilen = await q.OrderByDescending(e => e.ErstelltAm).ThenByDescending(e => e.Id).Skip(Ab(seite)).Take(ProSeite + 1).ToListAsync(ct);
        return new AppAnfragen(await offen.CountAsync(ct), await basis.CountAsync(e => e.Status == EingangStatus.Neu, ct), care.Aktiv && ich.DarfCare(),
            zeilen.Count > ProSeite, [.. zeilen.Take(ProSeite).Select(Anfrage)]);
    }

    private static async Task<IResult> EingangDetailAsync(int id, ClaimsPrincipal ich, EingangService eingang, CancellationToken ct) =>
        await eingang.Sichtbar(ich).AsNoTracking().Include(e => e.Kontakt).FirstOrDefaultAsync(e => e.Id == id, ct) is { } e
            ? Results.Ok(Detail(e)) : Results.NotFound();

    private static async Task<IResult> EingangStatusAsync(int id, [FromBody] AppStatusEingabe daten, ClaimsPrincipal ich, EingangService eingang, CrmDbContext db, CancellationToken ct)
    {
        if (await eingang.Sichtbar(ich).Include(e => e.Kontakt).FirstOrDefaultAsync(e => e.Id == id, ct) is not { } e) return Results.NotFound();
        if (daten.Status is null || !EingangStatus.Alle.Contains(daten.Status)) return Grund("Dieser Status ist nicht bekannt.");
        EingangService.StatusSetzen(e, daten.Status, ich.Anzeigename());
        await db.SaveChangesAsync(ct);
        return Results.Ok(Detail(e));
    }

    private static async Task<IResult> EingangNotizAsync(int id, [FromBody] AppNotizEingabe daten, ClaimsPrincipal ich, EingangService eingang, CrmDbContext db, CancellationToken ct)
    {
        if (await eingang.Sichtbar(ich).Include(e => e.Kontakt).FirstOrDefaultAsync(e => e.Id == id, ct) is not { } e) return Results.NotFound();
        e.Notiz = Kurz(daten.Notiz, 2000);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Detail(e));
    }

    private static List<AppMarke> Marken(Eingang e, bool mitStatus)
    {
        var liste = new List<AppMarke> { new(T(e.Art), EingangService.ArtTon(e.Art)), new(e.Quelle, "gray") };
        if (mitStatus || e.Status == EingangStatus.Neu) liste.Add(new(T(e.Status), EingangService.StatusTon(e.Status), true));
        return liste;
    }

    private static AppAnfrage Anfrage(Eingang e) => new(e.Id, e.Name, Fmt.Initialen(e.Name), KurzeZeit(e.ErstelltAm),
        Einzeilig(e.Nachricht ?? e.Betreff) ?? T("Ohne Nachricht."), e.Status, e.Status == EingangStatus.Neu, Marken(e, false), Tel(e.Telefon), WhatsApp(e.Telefon));

    private static AppAnfrageDetail Detail(Eingang e)
    {
        var angaben = new List<AppFeld>();
        void Dazu(string name, string? wert) { if (!string.IsNullOrWhiteSpace(wert)) angaben.Add(new(T(name), wert)); }
        Dazu("Telefon", e.Telefon);
        Dazu("E-Mail", e.Email);
        Dazu("Firma", e.Firma);
        Dazu("Anschrift", e.Anschrift);
        Dazu("Datenschutz", e.DatenschutzAm is null ? null : TF("bestätigt am {0}", Fmt.Datum(e.DatenschutzAm)));
        Dazu("Zuständig", e.Zustaendig);
        Dazu("Erledigt", e.ErledigtAm is null ? null : $"{Fmt.Datum(e.ErledigtAm)}, {e.ErledigtVon}");
        var marken = Marken(e, true);
        marken.RemoveAt(1); // Quelle steht schon im Untertitel
        return new AppAnfrageDetail(e.Id, e.Name, Fmt.Initialen(e.Name), $"{e.Quelle} · {Fmt.DatumZeit(e.ErstelltAm)}", e.Status, marken,
            e.Art == EingangArten.Widerruf && e.Status != EingangStatus.Erledigt
                ? T(e.BestaetigtAm is null ? "Vertragswiderruf: bitte zeitnah prüfen und den Eingang bestätigen." : "Vertragswiderruf: bitte zeitnah prüfen. Der Eingang ist schon bestätigt.") : null,
            e.Betreff, e.Nachricht ?? T("Ohne Nachricht."), [.. e.FelderListe.Select(f => new AppFeld(T(f.Name), f.Wert))], angaben,
            Tel(e.Telefon), WhatsApp(e.Telefon), e.Email, EingangService.AntwortBetreff(e), e.Link,
            e.KontaktId, e.Kontakt?.Anzeigename, e.KontaktNeu, e.Notiz, e.Zustaendig);
    }

    // ---------------- Aufgaben und Notizen

    /// <summary>Erst heute, dann das zuletzt Überfällige, dann Kommendes: alte Wiedervorlagen sollen den Tag nicht verdecken.</summary>
    private static IQueryable<Aktivitaet> Sortiert(IQueryable<Aktivitaet> q)
    {
        DateTime heute = Zeit.Jetzt.Date, morgen = heute.AddDays(1);
        return q.OrderBy(a => a.FaelligAm >= heute && a.FaelligAm < morgen ? 0 : a.FaelligAm < heute ? 1 : a.FaelligAm != null ? 2 : 3)
            .ThenByDescending(a => a.FaelligAm < heute ? a.FaelligAm : null).ThenBy(a => a.FaelligAm).ThenByDescending(a => a.ErstelltAm);
    }

    private static async Task<AppAufgaben> AufgabenAsync(ClaimsPrincipal ich, CrmDbContext db, CancellationToken ct, string filter = "meine")
    {
        var name = ich.Anzeigename();
        var basis = db.Aktivitaeten.AsNoTracking().Where(a => a.Typ == AktivitaetTypen.Aufgabe);
        var offen = basis.Where(a => !a.Erledigt);
        var meine = offen.Where(a => a.Zustaendig == name || a.Zustaendig == null || a.Zustaendig == "");
        var q = (filter switch { "alle" => offen, "erledigt" => basis.Where(a => a.Erledigt), _ => meine })
            .Include(a => a.Kontakt).Include(a => a.Objekt).Include(a => a.Kategorie);
        var gruppen = new List<AppGruppe<AppAufgabe>>();
        if (filter == "erledigt")
            Dazu("Erledigt", await q.OrderByDescending(a => a.FaelligAm ?? a.ErstelltAm).ThenByDescending(a => a.Id).Take(100).ToListAsync(ct));
        else
        {
            var liste = await Sortiert(q).Take(300).ToListAsync(ct);
            DateTime heute = Zeit.Jetzt.Date, morgen = heute.AddDays(1), ende = heute.AddDays(7);
            Dazu("Heute", liste.Where(a => a.FaelligAm >= heute && a.FaelligAm < morgen));
            Dazu("Überfällig", liste.Where(a => a.FaelligAm < heute));
            Dazu("Nächste 7 Tage", liste.Where(a => a.FaelligAm >= morgen && a.FaelligAm < ende));
            Dazu("Später", liste.Where(a => a.FaelligAm >= ende));
            Dazu("Ohne Termin", liste.Where(a => a.FaelligAm is null));
        }
        return new AppAufgaben(await meine.CountAsync(ct), await offen.CountAsync(ct), gruppen);

        void Dazu(string titel, IEnumerable<Aktivitaet> zeilen)
        {
            var z = zeilen.Select(Aufgabe).ToList();
            if (z.Count > 0) gruppen.Add(new(T(titel), z));
        }
    }

    private static AppAufgabe Aufgabe(Aktivitaet a)
    {
        var heute = Zeit.Jetzt.Date;
        var ton = a.Erledigt || a.FaelligAm is null ? "gray" : a.FaelligAm < heute ? "red" : a.FaelligAm < heute.AddDays(1) ? "amber" : "gray";
        return new(a.Id, KalenderService.Titel(a), Einzeilig(KalenderService.Bezug(a)), a.FaelligAm is null ? null : a.Erledigt ? Fmt.Datum(a.FaelligAm) : Fmt.Faellig(a.FaelligAm), ton, a.Erledigt, a.Zustaendig);
    }

    private static async Task<IResult> AufgabeNeuAsync([FromBody] AppAufgabeEingabe d, ClaimsPrincipal ich, CrmDbContext db, CancellationToken ct)
    {
        if (Kurz(d.Titel, 300) is not { } titel) return Grund("Bitte einen Titel eingeben.");
        if (d.Datum is null && d.Uhrzeit is not null) return Grund("Bitte ein Datum wählen.");
        if (await FehltAsync(db, d.KontaktId, d.ObjektId, ct)) return Grund("Dieser Eintrag ist nicht mehr vorhanden.");
        var a = new Aktivitaet
        {
            Typ = AktivitaetTypen.Aufgabe, Titel = titel, KontaktId = d.KontaktId, ObjektId = d.ObjektId,
            FaelligAm = d.Datum?.ToDateTime(d.Uhrzeit ?? TimeOnly.MinValue), Zustaendig = Kurz(d.Zustaendig, 100) ?? ich.Anzeigename(),
            ErstelltVon = ich.Anzeigename(), ErstelltAm = Zeit.Jetzt,
        };
        db.Aktivitaeten.Add(a);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { a.Id });
    }

    private static async Task<IResult> AufgabeErledigtAsync(int id, [FromBody] AppErledigtEingabe d, CrmDbContext db, CancellationToken ct)
    {
        if (await db.Aktivitaeten.FirstOrDefaultAsync(a => a.Id == id && a.Typ == AktivitaetTypen.Aufgabe, ct) is not { } a) return Results.NotFound();
        a.Erledigt = d.Erledigt;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ---------------- Kalender

    private static async Task<IResult> KalenderAsync(ClaimsPrincipal ich, KalenderService kalender, DateOnly von, int tage = 7, string? person = null)
    {
        if (von.Year is < 2000 or > 2100) return Grund("Bitte das Datum prüfen.");
        tage = Math.Clamp(tage, 1, 62);
        await kalender.MerkenAsync(ich);
        var filter = Leer(person) switch { null => ich.Anzeigename(), "alle" => null, var p => p };
        var eintraege = (await kalender.LadenAsync(von, von.AddDays(tage), filter, ich)).ToLookup(e => e.Tag);
        return Results.Ok(Enumerable.Range(0, tage).Select(von.AddDays).Select(t => new AppTag(t, [.. eintraege[t].Select(Termin)])));
    }

    /// <summary>Der Bezug steht in der App in einer eigenen Zeile, im gebildeten Titel wäre er doppelt.</summary>
    private static AppTermin Termin(KalenderEintrag e) => new(e.Art, e.Id,
        e.Info is { Length: > 0 } i && e.Titel.EndsWith(": " + i, StringComparison.Ordinal) ? e.Titel[..^(i.Length + 2)] : e.Titel, Einzeilig(e.Info),
        e.Ganztags ? T("Ganztägig") : CareFmt.Uhr(e.Von), KalenderArten.Ton(e.Art), e.Erledigt, e.Ganztags, e.Erinnert, e.Beweglich ? null : e.Link);

    private static readonly string[] HauptArten = ["Besichtigung", "Bewertung", "Notar", "Telefonat", "Sonstiges"];

    private static async Task<List<AppArt>> TerminArtenAsync(CrmDbContext db, CancellationToken ct) =>
        [.. (await db.Aktivitaetskategorien.AsNoTracking().Where(k => k.Aktiv).OrderBy(k => k.Sortierung).ThenBy(k => k.Name).ToListAsync(ct))
            .OrderBy(k => Array.IndexOf(HauptArten, k.Name) is var i && i < 0 ? 99 : i).Select(k => new AppArt(k.Id, T(k.Name), HauptArten.Contains(k.Name)))];

    private static Task<Aktivitaet?> EintragAsync(CrmDbContext db, int id, CancellationToken ct) =>
        db.Aktivitaeten.Include(a => a.Erinnerungen).FirstOrDefaultAsync(a => a.Id == id && a.Typ != AktivitaetTypen.Notiz, ct);

    private static async Task<IResult> TerminAsync(int id, ClaimsPrincipal ich, CrmDbContext db, TerminService termine, CancellationToken ct)
    {
        var a = await db.Aktivitaeten.AsNoTracking().Include(x => x.Kategorie).Include(x => x.Erinnerungen)
            .Include(x => x.Objekt).ThenInclude(o => o!.Objektart).Include(x => x.Kontakt).ThenInclude(k => k!.Kommunikation)
            .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id && x.Typ != AktivitaetTypen.Notiz, ct);
        if (a is null) return Results.NotFound();
        var aufgabe = a.Typ == AktivitaetTypen.Aufgabe;
        var z = KalenderService.Zeitpunkt(a);
        var ganztags = z?.TimeOfDay == TimeSpan.Zero && a.Ende is null;
        var zeit = z is not { } t ? T("Ohne Datum") : CareFmt.TagJahr(t) + (ganztags ? ""
            : ", " + (a.Ende is { } e ? TF("{0} bis {1}", CareFmt.Uhr(t), e.Date == t.Date ? CareFmt.Uhr(e) : Fmt.DatumZeit(e)) : CareFmt.UhrText(t)));
        // Selbst gebildeter Titel: leer an das Formular geben, damit er bei einer Änderung neu entsteht.
        var gebildet = !aufgabe && a.Kategorie is { } k && a.Titel == TerminService.AutoTitel(k, a.Objekt, a.Kontakt);
        var bezug = Einzeilig(KalenderService.Bezug(a));
        var marken = new List<AppMarke> { new(a.Kategorie is { } art ? T(art.Name) : T(a.Typ), aufgabe ? "amber" : "blue", true) };
        if (a.Erledigt) marken.Add(new(T("Erledigt"), "green"));
        var folgende = await termine.Folgende(a).CountAsync(ct);
        return Results.Ok(new AppTerminDetail(a.Id, aufgabe, gebildet && bezug is not null ? bezug : KalenderService.Titel(a), zeit, marken, a.Erledigt,
            a.KontaktId, a.Kontakt is null ? null : Glatt(a.Kontakt.Anzeigename), a.Kontakt is null ? null : Tel(Nummer(a.Kontakt)),
            a.ObjektId, a.Objekt?.Anzeigename, a.Objekt is null ? null : OrtUndArt(a.Objekt), Leer(a.Ort), Leer(a.Ort) ?? (a.Objekt is null ? null : KalenderService.Adresse(a.Objekt)),
            a.Erinnerungen.Count > 0 && a.Erinnerungen.All(x => x.GesendetAm is not null), Leer(a.Zustaendig),
            a.SerieId is null ? null : folgende == 0 ? T("Der letzte Termin der Serie") : folgende == 1 ? T("Danach folgt noch 1 Termin") : TF("Danach folgen noch {0} Termine", folgende),
            folgende, TerminService.DarfLoeschen(a, ich), Leer(a.Beschreibung),
            new AppTerminEingabe(a.Id, aufgabe, a.KategorieId, gebildet ? null : a.Titel, z is { } d ? DateOnly.FromDateTime(d) : null, z is { } v && !ganztags ? TimeOnly.FromDateTime(v) : null,
                a.Ende is { } b && b.Date == z?.Date ? TimeOnly.FromDateTime(b) : null, a.KontaktId, a.ObjektId, a.DealId, a.Ort, Leer(a.Zustaendig),
                [.. a.Erinnerungen.Select(x => x.MinutenVorher).Order()], a.Beschreibung, null, null)));
    }

    private static async Task<IResult> TerminSpeichernAsync([FromBody] AppTerminEingabe d, ClaimsPrincipal ich, TerminService termine, KalenderService kalender)
    {
        var f = new TerminForm
        {
            Id = d.Id, Typ = d.Aufgabe ? AktivitaetTypen.Aufgabe : AktivitaetTypen.Termin, KategorieId = d.KategorieId, Titel = Kurz(d.Titel, 300),
            Datum = d.Datum, Von = d.Von, Bis = d.Bis, KontaktId = d.KontaktId, ObjektId = d.ObjektId, DealId = d.DealId, Ort = Kurz(d.Ort, 200),
            Zustaendig = Kurz(d.Zustaendig, 100), Erinnerungen = d.Erinnerungen ?? [], Beschreibung = Kurz(d.Notiz, 8000),
            Wiederholung = d.Wiederholung, WiederholungBis = d.WiederholungBis,
        };
        var plan = await termine.PruefenAsync(f);
        if (plan.Fehlt) return Results.NotFound();
        if (plan.Fehler.Count > 0) return Results.BadRequest(new { grund = plan.Fehler[0].Text });
        var a = await termine.SpeichernAsync(plan, f, ich.Anzeigename());
        await kalender.MerkenAsync(ich);
        return Results.Ok(new { a.Id });
    }

    private static async Task<IResult> TerminVerschiebenAsync(int id, [FromBody] AppVerschiebenEingabe d, CrmDbContext db, CancellationToken ct)
    {
        if (await EintragAsync(db, id, ct) is not { } a) return Results.NotFound();
        if (d.Datum.Year is < 2000 or > 2100) return Grund("Bitte das Datum prüfen.");
        TerminService.Verschieben(a, d.Datum, d.Uhrzeit);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> TerminErledigtAsync(int id, [FromBody] AppErledigtEingabe d, CrmDbContext db, CancellationToken ct)
    {
        if (await EintragAsync(db, id, ct) is not { } a) return Results.NotFound();
        a.Erledigt = d.Erledigt;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> TerminLoeschenAsync(int id, [FromBody] AppLoeschenEingabe d, ClaimsPrincipal ich, CrmDbContext db, TerminService termine, CancellationToken ct)
    {
        if (await EintragAsync(db, id, ct) is not { } a) return Results.NotFound();
        if (!TerminService.DarfLoeschen(a, ich)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        await termine.LoeschenAsync(a, d.Folgende);
        return Results.NoContent();
    }

    private static async Task<bool> FehltAsync(CrmDbContext db, int? kontaktId, int? objektId, CancellationToken ct) =>
        (kontaktId is not null && !await db.Kontakte.AnyAsync(k => k.Id == kontaktId, ct)) || (objektId is not null && !await db.Objekte.AnyAsync(o => o.Id == objektId, ct));

    // ---------------- Kontakte

    private static async Task<AppKontakte> KontakteAsync(CrmDbContext db, CancellationToken ct, string? q = null, int? rolle = null, int seite = 1)
    {
        var basis = db.Kontakte.AsNoTracking().Where(k => !k.Archiviert);
        if (Kurz(q, 100) is { } suche)
        {
            var muster = Muster(suche);
            // Telefonnummern sind mal mit, mal ohne Leerzeichen gespeichert: zusätzlich nur die Ziffern vergleichen.
            var ziffern = EingangService.Ziffern(suche).TrimStart('0');
            var nummer = ziffern.Length >= 5 && !suche.Any(char.IsLetter) ? "%" + ziffern + "%" : null;
            basis = basis.Where(k => EF.Functions.ILike(k.Anzeigename ?? "", muster)
                || (k.Firma != null && EF.Functions.ILike(k.Firma.Firmenname ?? "", muster))
                || k.Kommunikation.Any(c => EF.Functions.ILike(c.Wert, muster))
                || (nummer != null && k.Kommunikation.Any(c => (c.Kanal == Kanaele.Telefon || c.Kanal == Kanaele.Mobil)
                    && EF.Functions.Like(System.Text.RegularExpressions.Regex.Replace(c.Wert, "\\(0\\)|[^0-9]", ""), nummer)))
                || k.Adressen.Any(a => EF.Functions.ILike(a.Ort ?? "", muster)));
        }
        if (rolle is not null) basis = basis.Where(k => k.Rollen.Any(r => r.KontaktrolleId == rolle));
        var gesamt = await basis.CountAsync(ct);
        var zeilen = await basis
            .OrderByDescending(k => k.Anzeigename != null && System.Text.RegularExpressions.Regex.IsMatch(k.Anzeigename, "^[[:alpha:]]")).ThenBy(k => k.Anzeigename).ThenBy(k => k.Id)
            .Skip(Ab(seite)).Take(ProSeite)
            .Select(k => new
            {
                k.Id, Name = k.Anzeigename ?? "", Firma = k.Kontaktart == Kontaktarten.Unternehmen,
                Ort = k.Adressen.OrderByDescending(a => a.IstPrimaer).Select(a => a.Ort).FirstOrDefault(),
                Arbeitgeber = k.Firma != null ? k.Firma.Firmenname : null,
                Rolle = k.Rollen.OrderBy(r => r.Rolle.Sortierung).Select(r => r.Rolle.Name).FirstOrDefault(),
                Telefon = k.Kommunikation.Where(c => c.Kanal == Kanaele.Mobil || c.Kanal == Kanaele.Telefon)
                    .OrderByDescending(c => c.IstPrimaer).ThenByDescending(c => c.Kanal == Kanaele.Mobil).Select(c => c.Wert).FirstOrDefault(),
            }).ToListAsync(ct);
        // Die häufigsten Rollen als Schnellfilter, nur für die erste Seite nötig.
        var rollen = seite > 1 ? [] : await db.Kontaktrollen.AsNoTracking().Where(r => r.Aktiv)
            .Select(r => new { r.Id, r.Name, Anzahl = db.Kontakte.Count(k => !k.Archiviert && k.Rollen.Any(x => x.KontaktrolleId == r.Id)) })
            .Where(r => r.Anzahl > 0).OrderByDescending(r => r.Anzahl).ThenBy(r => r.Id).Take(6).ToListAsync(ct);
        return new AppKontakte(gesamt, Ab(seite) + zeilen.Count < gesamt, [.. rollen.Select(r => new AppAuswahl(r.Id, T(r.Name), r.Anzahl))],
            [.. zeilen.Select(k => new AppKontakt(k.Id, Glatt(k.Name), Fmt.Initialen(k.Name), Leer(k.Ort) ?? Leer(k.Arbeitgeber),
                k.Rolle is { } r ? new AppMarke(T(r), RolleTon(r)) : k.Firma ? new AppMarke(T("Firma"), "gray") : null, Tel(k.Telefon)))]);
    }

    private static async Task<IResult> KontaktDetailAsync(int id, CrmDbContext db, FeedService feed, ObjektFotos fotos, CancellationToken ct)
    {
        var k = await db.Kontakte.AsNoTracking()
            .Include(x => x.Firma).Include(x => x.Quelle).Include(x => x.Kommunikation).Include(x => x.Adressen)
            .Include(x => x.Rollen).ThenInclude(r => r.Rolle)
            .Include(x => x.Suchprofile).ThenInclude(s => s.Objektarten).ThenInclude(o => o.Objektart)
            .Include(x => x.Merkmale).ThenInclude(m => m.Merkmal)
            .Include(x => x.Deals).ThenInclude(d => d.Phase).Include(x => x.Deals).ThenInclude(d => d.Objekt)
            .Include(x => x.Mitarbeiter.Where(m => !m.Archiviert)).ThenInclude(m => m.Kommunikation)
            .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (k is null) return Results.NotFound();
        var objekte = await db.ObjektKontakte.AsNoTracking().Where(x => x.KontaktId == id)
            .Include(x => x.Objekt).ThenInclude(o => o.Objektstatus).ToListAsync(ct);
        var beziehungen = await db.KontaktBeziehungen.AsNoTracking().Where(b => b.KontaktId == id || b.ZielKontaktId == id)
            .Include(b => b.Kontakt).ThenInclude(x => x.Kommunikation).Include(b => b.ZielKontakt).ThenInclude(x => x.Kommunikation).AsSplitQuery().ToListAsync(ct);
        var bilder = await fotos.TitelbilderAsync([.. objekte.Select(x => x.Objekt).Concat(k.Deals.Where(d => d.Objekt is not null).Select(d => d.Objekt!)).DistinctBy(o => o.Id)]);

        var adresse = k.Adressen.OrderByDescending(a => a.IstPrimaer).FirstOrDefault();
        var telefon = k.Kommunikation.Where(c => c.Kanal is Kanaele.Mobil or Kanaele.Telefon)
            .OrderByDescending(c => c.IstPrimaer).ThenByDescending(c => c.Kanal == Kanaele.Mobil).FirstOrDefault()?.Wert;
        var mobil = k.Kommunikation.Where(c => c.Kanal is Kanaele.Mobil or Kanaele.Telefon).Select(c => WhatsApp(c.Wert)).FirstOrDefault(w => w is not null);

        var details = k.Kommunikation.OrderByDescending(c => c.IstPrimaer).ThenBy(c => c.Id).Select(c => new AppFeld(T(c.Kanal), c.Wert)).ToList();
        void Dazu(string name, string? wert) { if (Leer(wert) is { } w) details.Add(new(T(name), w)); }
        foreach (var a in k.Adressen.OrderByDescending(a => a.IstPrimaer))
            Dazu("Anschrift", string.Join(", ", new[] { a.Strasse, $"{a.Plz} {a.Ort}".Trim(), a.Land }.Where(x => !string.IsNullOrWhiteSpace(x))));
        Dazu("Firma", k.Firma?.Firmenname);
        Dazu("Position", k.Position);
        Dazu("Quelle", T(k.Quelle?.Name));
        Dazu("Zuständig", k.Zustaendig);
        Dazu("Letzter Kontakt", k.LetzterKontaktAm is null ? null : Fmt.Datum(k.LetzterKontaktAm));

        var marken = k.Rollen.OrderBy(r => r.Rolle.Sortierung).Take(4).Select(r => new AppMarke(T(r.Rolle.Name), RolleTon(r.Rolle.Name))).ToList();
        if (k.Gesperrt) marken.Add(new(T("Gesperrt"), "red", true));
        var untertitel = string.Join(" · ", new[] { k.IstFirma ? T("Firma") : Leer(k.Position) ?? Leer(k.Firma?.Firmenname), Leer(adresse?.Ort) }.Where(x => x is not null));
        return Results.Ok(new AppKontaktDetail(k.Id, Glatt(k.Anzeigename), Fmt.Initialen(k.Anzeigename), Leer(untertitel), marken, Leer(k.Warnhinweis),
            Tel(telefon), mobil, k.Kommunikation.Where(c => c.Kanal == Kanaele.EMail).OrderByDescending(c => c.IstPrimaer).FirstOrDefault()?.Wert,
            Verlauf(await feed.LadenAsync(kontaktId: id, anzahl: 30)), details,
            [.. objekte.Select(x => new AppVerweis(x.ObjektId, x.Objekt.Anzeigename, T(x.Rolle), Status(x.Objekt), null, bilder.GetValueOrDefault(x.ObjektId)))],
            [.. k.Suchprofile.Where(s => s.Aktiv).Select(Suche)],
            KontaktAngaben(k), [.. k.Merkmale.OrderBy(m => m.Merkmal.Gruppe).ThenBy(m => m.Merkmal.Sortierung).Select(m => T(m.Merkmal.Name))],
            [.. Personen(k, beziehungen)],
            [.. k.Deals.OrderByDescending(d => d.ErstelltAm).Select(d => new AppVerweis(d.ObjektId ?? 0, d.Objekt?.Anzeigename ?? T("Ohne Objekt"),
                Leer(string.Join(" · ", new[] { d.ErstelltAm is null ? null : Fmt.Datum(d.ErstelltAm), d.Angebotspreis is null ? null : Fmt.Euro(d.Angebotspreis) }.Where(x => x is not null))),
                new AppMarke(T(d.Phase.Name), Fmt.PhaseTon(d.Phase)), null, d.ObjektId is { } o ? bilder.GetValueOrDefault(o) : null))]));
    }

    private static AppGruppe<AppFeld> Suche(Suchprofil s)
    {
        var f = new List<AppFeld>();
        void Dazu(string name, string? wert) { if (Leer(wert) is { } w) f.Add(new(T(name), w)); }
        Dazu("Objektart", string.Join(", ", s.Objektarten.Select(o => T(o.Objektart.Name))));
        Dazu("Orte", s.Orte);
        Dazu("Regionen", s.Regionen);
        Dazu("Umkreis", s.RadiusKm is null ? null : $"{s.RadiusKm} km {s.RadiusOrt}".Trim());
        Dazu("Kaufpreis", Spanne(s.KaufpreisVon, s.KaufpreisBis, v => Fmt.EuroKurz(v)));
        Dazu("Fläche", Spanne(s.FlaecheVon, s.FlaecheBis, v => Fmt.Qm(v)));
        Dazu("Faktor", Spanne(s.FaktorVon, s.FaktorBis, v => Fmt.Zahl(v, "0.#")));
        Dazu("Notiz", s.Notiz);
        return new(Leer(s.Bezeichnung) ?? T("Suchprofil"), f);
    }

    // ---------------- Objekte

    private static async Task<AppObjekte> ObjekteAsync(CrmDbContext db, MatchingService matching, ObjektFotos fotos, CancellationToken ct, string? q = null, int? status = null)
    {
        var basis = db.Objekte.AsNoTracking();
        if (Kurz(q, 100) is { } suche)
        {
            var muster = Muster(suche);
            basis = basis.Where(o => EF.Functions.ILike(o.Titel ?? "", muster) || EF.Functions.ILike(o.Bezeichnung ?? "", muster)
                || EF.Functions.ILike(o.Ort ?? "", muster) || EF.Functions.ILike(o.Strasse ?? "", muster)
                || EF.Functions.ILike(o.Objektnummer ?? "", muster) || EF.Functions.ILike(o.Plz ?? "", muster));
        }
        var zaehler = await basis.GroupBy(o => o.ObjektstatusId).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        var statusListe = await db.Objektstatus.AsNoTracking().Where(s => s.Aktiv).OrderBy(s => s.Sortierung).ToListAsync(ct);
        if (status is not null) basis = basis.Where(o => o.ObjektstatusId == status);
        var objekte = await basis.Include(o => o.Objektstatus).Include(o => o.Objektart)
            .OrderBy(o => o.Objektstatus == null ? 99 : o.Objektstatus.Sortierung).ThenByDescending(o => o.ErstelltAm).ThenByDescending(o => o.Id).ToListAsync(ct);
        var treffer = (await matching.AlleAsync()).GroupBy(m => m.Objekt.Id).ToDictionary(g => g.Key, g => g.Select(m => m.Profil.KontaktId).Distinct().Count());
        var bilder = await fotos.TitelbilderAsync(objekte);
        return new AppObjekte(zaehler.Sum(z => z.Anzahl),
            [.. statusListe.Select(s => new AppAuswahl(s.Id, T(s.Name), zaehler.FirstOrDefault(z => z.Key == s.Id)?.Anzahl ?? 0)).Where(s => s.Anzahl > 0)],
            [.. objekte.Select(o => new AppObjekt(o.Id, o.Anzeigename, OrtUndArt(o), Fmt.Preis(o), o.Flaeche is null ? null : Fmt.Qm(o.Flaeche), Status(o), treffer.GetValueOrDefault(o.Id), KalenderService.Adresse(o), bilder.GetValueOrDefault(o.Id)))]);
    }

    private static async Task<IResult> ObjektDetailAsync(int id, CrmDbContext db, MatchingService matching, FeedService feed, ObjektFotos fotos, WebStatus web, CancellationToken ct)
    {
        var o = await db.Objekte.AsNoTracking().Include(x => x.Objektart).Include(x => x.Objektstatus).Include(x => x.Merkmale).ThenInclude(m => m.Merkmal)
            .Include(x => x.Nutzungsart).Include(x => x.Energieausweis).Include(x => x.Zielgruppen).ThenInclude(z => z.Rolle)
            .Include(x => x.Kontakte).ThenInclude(k => k.Kontakt).ThenInclude(k => k.Kommunikation)
            .Include(x => x.Deals).ThenInclude(d => d.Phase).Include(x => x.Deals).ThenInclude(d => d.Kontakt).ThenInclude(k => k.Kommunikation)
            .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (o is null) return Results.NotFound();

        var zahlen = new List<AppFeld> { new(T("Kaufpreis"), o.PreisAufAnfrage || o.Kaufpreis is null ? T("Auf Anfrage") : Fmt.EuroKurz(o.Kaufpreis)) };
        void Dazu(string name, bool da, string wert) { if (da) zahlen.Add(new(T(name), wert)); }
        Dazu("Wohnfläche", o.Wohnflaeche > 0, Fmt.Qm(o.Wohnflaeche));
        Dazu("Nutzfläche", o.Nutzflaeche > 0, Fmt.Qm(o.Nutzflaeche));
        Dazu("Grundstück", o.Grundstuecksflaeche > 0, Fmt.Qm(o.Grundstuecksflaeche));
        Dazu("Rendite", o.RenditeIstProzent > 0, Fmt.Prozent(o.RenditeIstProzent));
        Dazu("Faktor", o.FaktorIst > 0, Fmt.Zahl(o.FaktorIst, "0.0#"));
        Dazu("Zimmer", o.Zimmer > 0, Fmt.Zahl(o.Zimmer));
        Dazu("Baujahr", o.Baujahr > 0, o.Baujahr?.ToString() ?? "");

        // Zuerst laufende Verkaufsvorgänge, danach passende Suchprofile, jede Person nur einmal.
        var interessenten = o.Deals.Where(d => !d.Phase.IstVerloren).OrderByDescending(d => d.Phase.Sortierung)
            .Select(d => new AppVerweis(d.KontaktId, Glatt(d.Kontakt.Anzeigename), T("Verkaufsvorgang"), new AppMarke(T(d.Phase.Name), Fmt.PhaseTon(d.Phase)), Tel(Nummer(d.Kontakt))))
            .Concat((await matching.FuerObjektAsync(o)).OrderByDescending(m => m.Score)
                .Select(m => new AppVerweis(m.Profil.KontaktId, Glatt(m.Profil.Kontakt.Anzeigename), T("Passendes Suchprofil"), new AppMarke($"{m.Score} %", "green"))))
            .DistinctBy(v => v.Id).Take(20).ToList();
        var ohne = interessenten.Where(v => v.Telefon is null).Select(v => v.Id).ToList();
        var nummern = (await db.Kontakte.AsNoTracking().Include(k => k.Kommunikation).Where(k => ohne.Contains(k.Id)).ToListAsync(ct)).ToDictionary(k => k.Id, k => Tel(Nummer(k)));

        var inserat = await fotos.LadenAsync(o.InseratId);
        var marken = Status(o) is { } s ? [s] : new List<AppMarke>();
        if (o.Objektart is not null) marken.Add(new(T(o.Objektart.Name), "gray"));
        return Results.Ok(new AppObjektDetail(o.Id, o.Anzeigename, T(Fmt.Adresse(o)), KalenderService.Adresse(o) is not null, marken, zahlen,
            [.. o.Kontakte.Select(k => new AppVerweis(k.KontaktId, Glatt(k.Kontakt.Anzeigename), T(k.Rolle), null, Tel(Nummer(k.Kontakt))))],
            [.. interessenten.Select(v => v with { Telefon = v.Telefon ?? nummern.GetValueOrDefault(v.Id) })],
            Leer(o.Objektbeschreibung), Verlauf(await feed.LadenAsync(objektId: id, anzahl: 20)),
            inserat?.Fotos ?? [], ObjektAngaben(o, inserat?.Daten), ObjektTexte(o, inserat?.Daten),
            [.. o.Merkmale.OrderBy(m => m.Merkmal.Gruppe).ThenBy(m => m.Merkmal.Sortierung).Select(m => T(m.Merkmal.Name))],
            inserat?.Seite, Video(inserat?.Daten.VideoUrl, web)));
    }

    // ---------------- Helfer

    private static List<AppVerlauf> Verlauf(IEnumerable<FeedEintrag> feed) => [.. feed.Select(e => new AppVerlauf(
        e.Kategorie == "Telefonat" ? "anruf" : e.Benutzer == EingangService.Verfasser && e.Art == "notiz" ? "eingang" : e.Art,
        e.Art == "aenderung" ? Aktion(e.Titel) : e.Kategorie is { } k && e.Titel == k ? T(k) : e.Titel,
        e.Diff is { Count: > 0 } d ? string.Join("\n", d.Select(x => $"{T(x.Feld)}: {DiffWert(x.Feld, x.Neu)}")) : Leer(e.Text), e.Benutzer, Fmt.Relativ(e.Zeit)))];

    private static AppMarke? Status(Objekt o) => o.Objektstatus is { } s ? new(T(s.Name), Fmt.StatusTon(s.Name), true) : null;
    private static string? OrtUndArt(Objekt o) => Leer(string.Join(" · ", new[] { o.Ort, T(o.Objektart?.Name) }.Where(x => !string.IsNullOrWhiteSpace(x))));
    private static string? Nummer(Kontakt k) => k.Kommunikation.Where(c => c.Kanal is Kanaele.Mobil or Kanaele.Telefon)
        .OrderByDescending(c => c.IstPrimaer).ThenByDescending(c => c.Kanal == Kanaele.Mobil).FirstOrDefault()?.Wert;

    private static string RolleTon(string rolle) => rolle switch { "Eigentümer" or "Verkäufer" => "violet", "Käufer" or "Bestandshalter" => "amber", "Dienstleister" => "blue", _ => "gray" };

    private static string? Spanne(decimal? von, decimal? bis, Func<decimal?, string> f) =>
        (von, bis) switch { (null, null) => null, (not null, null) => TF("ab {0}", f(von)), (null, not null) => TF("bis {0}", f(bis)), _ => TF("{0} bis {1}", f(von), f(bis)) };

    /// <summary>Heute die Uhrzeit, sonst "gestern", "vor 3 Tagen" oder das Datum.</summary>
    private static string KurzeZeit(DateTime d) => d.Date == Zeit.Jetzt.Date ? CareFmt.Uhr(d) : Fmt.Relativ(d);

    /// <summary>Wählbare Nummer oder null, wenn im Feld keine steht.</summary>
    private static string? Tel(string? s) => EingangService.Waehlbar(s);
    private static string? WhatsApp(string? s) => EingangService.WhatsApp(s);

    private static string Muster(string s) => "%" + s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
    private static int Ab(int seite) => (Math.Clamp(seite, 1, 10_000) - 1) * ProSeite;
    private static string? Leer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Kurz(string? s, int max) => Leer(s?.Replace("\0", "")) is { } t ? t.Length > max ? t[..max] : t : null;
    private static string? Einzeilig(string? s) => Leer(s) is { } t ? string.Join(' ', Kurz(t, 200)!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : null;
    /// <summary>Alte Datensätze enthalten im Namen teils mehrere Leerzeichen oder Umbrüche.</summary>
    private static string Glatt(string? name) => Einzeilig(name) ?? "";
    private static IResult Grund(string text) => Results.BadRequest(new { grund = T(text) });
}
