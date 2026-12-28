using System.Text.Json;
using System.Threading.Channels;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.Shared.Eingang;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Baudorf.Crm.Services.Push;

public static class PushTypen
{
    public const string Anfrage = "anfrage", Widerruf = "widerruf", Termin = "termin", Morgen = "morgen", Probe = "probe";
}

/// <summary>Weckt den Versand, damit eine neue Anfrage nicht auf den nächsten Durchlauf wartet.</summary>
public sealed class PushWecker
{
    private readonly Channel<bool> _kanal = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    public void Wecken() => _kanal.Writer.TryWrite(true);
    public async Task WartenAsync(TimeSpan hoechstens, CancellationToken stop)
    {
        using var ende = CancellationTokenSource.CreateLinkedTokenSource(stop);
        ende.CancelAfter(hoechstens);
        try { await _kanal.Reader.ReadAsync(ende.Token); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
    }
}

/// <summary>
/// Stellt Push-Nachrichten in die Warteschlange. Sie laufen über Google: enthalten sind nur Art, Nummer und Uhrzeit, nie Namen oder Texte.
/// Ein Fehler hier darf weder das Formular noch die E-Mail stören, deshalb wird er nur gemeldet.
/// </summary>
public class PushDienst(CrmDbContext db, Fcm fcm, PushWecker wecker, ILogger<PushDienst> logger)
{
    /// <summary>Wer die App so lange nicht geöffnet hat, ist dort abgemeldet oder nicht mehr dabei.</summary>
    public const int TageAktiv = 30;
    /// <summary>So lange bleiben Benachrichtigungen in der Liste der App.</summary>
    public const int TageListe = 90;

    public bool Aktiv => fcm.Konfiguriert;

    public Task AnfrageAsync(Eingang e) => VersuchenAsync(async () =>
    {
        var (care, widerruf) = (e.Quelle == EingangQuellen.Care, e.Art == EingangArten.Widerruf);
        var ids = await Geraete().Where(g => (!care || g.DarfCare) && (widerruf ? g.Widerrufe : care ? g.PropertyCare : g.Web)).Select(g => g.Id).ToListAsync();
        await EinreihenAsync(ids, widerruf ? PushTypen.Widerruf : PushTypen.Anfrage, new() { ["id"] = $"{e.Id}", ["quelle"] = e.Quelle }, Zeit.Jetzt.AddDays(1));
    });

    public Task TerminAsync(string email, Aktivitaet a, DateTime beginn, bool ganztags) => VersuchenAsync(async () =>
    {
        email = email.ToLowerInvariant();
        var ids = await Geraete().Where(g => g.Email == email).Select(g => g.Id).ToListAsync();
        var daten = new Dictionary<string, string> { ["id"] = $"{a.Id}", ["art"] = a.Typ == AktivitaetTypen.Aufgabe ? KalenderArten.Aufgabe : KalenderArten.Termin, ["tag"] = $"{beginn:yyyy-MM-dd}" };
        if (!ganztags) daten["uhr"] = $"{beginn:HH\\:mm}";
        await EinreihenAsync(ids, PushTypen.Termin, daten, (ganztags ? beginn.Date.AddDays(1) : beginn.AddHours(1)) is var ende && ende > Zeit.Jetzt ? ende : Zeit.Jetzt.AddMinutes(30));
    });

    public Task ProbeAsync(int geraetId) => EinreihenAsync([geraetId], PushTypen.Probe, [], Zeit.Jetzt.AddMinutes(10));

    /// <summary>Übersicht am Morgen, einmal am Tag und Gerät. Ist nichts zu tun, bleibt das Telefon still.</summary>
    public async Task MorgenAsync(KalenderService kalender, CancellationToken ct)
    {
        var (jetzt, heute) = (Zeit.Jetzt, Zeit.Heute);
        if (jetzt.Hour is < 8 or >= 12) return;
        foreach (var g in await Geraete().Where(g => g.Morgen && (g.MorgenAm == null || g.MorgenAm < heute)).ToListAsync(ct))
        {
            if (await db.AppGeraete.Where(x => x.Id == g.Id && (x.MorgenAm == null || x.MorgenAm < heute)).ExecuteUpdateAsync(s => s.SetProperty(x => x.MorgenAm, heute), ct) == 0) continue;
            var tag = (await kalender.LadenAsync(heute, heute.AddDays(1), g.Name, g.DarfCare && g.Besuche)).Where(e => !e.Erledigt).ToLookup(e => e.Art);
            var (termine, aufgaben, besuche) = (tag[KalenderArten.Termin].Count(), g.Aufgaben ? tag[KalenderArten.Aufgabe].Count() : 0,
                tag[KalenderArten.Besuch].Count() + tag[KalenderArten.Wartung].Count() + tag[KalenderArten.Schluessel].Count());
            if (termine + aufgaben + besuche == 0) continue;
            await EinreihenAsync([g.Id], PushTypen.Morgen, new() { ["tag"] = $"{heute:yyyy-MM-dd}", ["termine"] = $"{termine}", ["aufgaben"] = $"{aufgaben}", ["besuche"] = $"{besuche}" }, heute.ToDateTime(new(14, 0)));
        }
    }

    /// <summary>Nachts und sonntags kommt die Nachricht ohne Ton. Widerrufe und selbst eingestellte Erinnerungen sind davon ausgenommen.</summary>
    public static bool Leise(AppGeraet g, string typ, DateTime jetzt) => typ is PushTypen.Anfrage or PushTypen.Morgen
        && ((g.Nachtruhe && jetzt.Hour is >= 20 or < 7) || (g.Sonntag && jetzt.DayOfWeek == DayOfWeek.Sunday));

    private IQueryable<AppGeraet> Geraete()
    {
        var seit = Zeit.Jetzt.AddDays(-TageAktiv);
        return db.AppGeraete.AsNoTracking().Where(g => g.GesehenAm > seit);
    }

    private async Task EinreihenAsync(List<int> geraete, string typ, Dictionary<string, string> daten, DateTime verfaellt)
    {
        if (geraete.Count == 0) return;
        NpgsqlParameter Zeitwert(DateTime t) => new() { Value = t, NpgsqlDbType = NpgsqlDbType.Timestamp };
        var inhalt = JsonSerializer.Serialize(daten);
        var ziel = new NpgsqlParameter { Value = daten.TryGetValue("id", out var id) ? int.Parse(id) : DBNull.Value, NpgsqlDbType = NpgsqlDbType.Integer };
        // Je Person ein Eintrag in der Liste, je Telefon eine Nachricht mit dessen Nummer.
        await db.Database.ExecuteSqlAsync($"""
            WITH g AS (SELECT "Id", "Email" FROM crm."AppGeraet" WHERE "Id" = ANY({geraete.ToArray()})),
            da AS (SELECT "Email", max("Id") AS "Id" FROM crm."AppHinweis" WHERE {typ} = {PushTypen.Morgen} AND "Typ" = {typ} AND "ErstelltAm" >= {Zeitwert(Zeit.Jetzt.Date)} GROUP BY "Email"),
            neu AS (
                INSERT INTO crm."AppHinweis" ("Email", "Typ", "ZielId", "Daten", "ErstelltAm")
                SELECT DISTINCT "Email", {typ}, {ziel}::int, {inhalt}::jsonb, {Zeitwert(Zeit.Jetzt)}::timestamp FROM g WHERE NOT EXISTS (SELECT 1 FROM da WHERE da."Email" = g."Email")
                RETURNING "Id", "Email")
            INSERT INTO crm."AppNachricht" ("GeraetId", "Typ", "Daten", "SendenAb", "VerfaelltAm")
            SELECT g."Id", {typ}, {inhalt}::jsonb || jsonb_build_object('hinweis', COALESCE(neu."Id", da."Id")::text), {Zeitwert(Zeit.Jetzt)}, {Zeitwert(verfaellt)}
            FROM g LEFT JOIN neu ON neu."Email" = g."Email" LEFT JOIN da ON da."Email" = g."Email"
            """);
        wecker.Wecken();
    }

    private async Task VersuchenAsync(Func<Task> tun)
    {
        if (!Aktiv) return;
        try { await tun(); }
        catch (Exception ex) { logger.LogError(ex, "Push-Nachricht konnte nicht vorbereitet werden."); }
    }
}

/// <summary>Arbeitet die Warteschlange ab. Der Stand liegt in der Datenbank und übersteht einen Neustart.</summary>
public class PushVersand(IServiceScopeFactory scopes, Fcm fcm, PushWecker wecker, ILogger<PushVersand> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!fcm.Konfiguriert) { logger.LogInformation("Push-Nachrichten sind nicht eingerichtet (Push__ProjektId, Push__Konto, Push__Schluessel)."); return; }
        try
        {
            while (!stop.IsCancellationRequested)
            {
                try { await RundeAsync(stop); }
                catch (Exception ex) when (ex is not OperationCanceledException || !stop.IsCancellationRequested) { logger.LogError(ex, "Push-Nachrichten: Durchlauf fehlgeschlagen."); }
                await wecker.WartenAsync(TimeSpan.FromSeconds(20), stop);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task RundeAsync(CancellationToken stop)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        await scope.ServiceProvider.GetRequiredService<PushDienst>().MorgenAsync(scope.ServiceProvider.GetRequiredService<KalenderService>(), stop);

        var jetzt = Zeit.Jetzt;
        await db.AppNachrichten.Where(n => n.VerfaelltAm <= jetzt).ExecuteDeleteAsync(stop);
        var alt = jetzt.AddDays(-2 * PushDienst.TageAktiv);
        await db.AppGeraete.Where(g => g.GesehenAm < alt).ExecuteDeleteAsync(stop);
        var listeAb = jetzt.AddDays(-PushDienst.TageListe);
        await db.AppHinweise.Where(h => h.ErstelltAm < listeAb).ExecuteDeleteAsync(stop);
        var weg = new HashSet<int>();
        foreach (var n in await db.AppNachrichten.AsNoTracking().Include(n => n.Geraet).Where(n => n.SendenAb <= jetzt).OrderBy(n => n.Id).Take(100).ToListAsync(stop))
        {
            if (weg.Contains(n.GeraetId)) continue;
            var leise = PushDienst.Leise(n.Geraet, n.Typ, Zeit.Jetzt);
            var daten = new Dictionary<string, string>(JsonSerializer.Deserialize<Dictionary<string, string>>(n.Daten) ?? []) { ["typ"] = n.Typ, ["leise"] = leise ? "1" : "0" };
            PushErgebnis ergebnis;
            try { ergebnis = await fcm.SendenAsync(n.Geraet.Token, daten, !leise, n.VerfaelltAm - Zeit.Jetzt, stop); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !stop.IsCancellationRequested)
            {
                logger.LogWarning("Push {Id}: Firebase nicht erreichbar ({Grund}).", n.Id, ex.Message);
                ergebnis = PushErgebnis.Spaeter;
            }
            var zeile = db.AppNachrichten.Where(x => x.Id == n.Id);
            switch (ergebnis)
            {
                case PushErgebnis.GeraetWeg:
                    // App gelöscht oder abgemeldet: das Gerät meldet sich beim nächsten Anmelden neu.
                    weg.Add(n.GeraetId);
                    await db.AppGeraete.Where(g => g.Id == n.GeraetId).ExecuteDeleteAsync(CancellationToken.None);
                    break;
                case PushErgebnis.Spaeter:
                    var ab = Zeit.Jetzt.AddSeconds(20 * Math.Pow(2, Math.Min(n.Versuche, 7)));
                    await zeile.ExecuteUpdateAsync(s => s.SetProperty(x => x.Versuche, x => x.Versuche + 1).SetProperty(x => x.SendenAb, ab), CancellationToken.None);
                    break;
                default:
                    await zeile.ExecuteDeleteAsync(CancellationToken.None);
                    break;
            }
        }
    }
}
