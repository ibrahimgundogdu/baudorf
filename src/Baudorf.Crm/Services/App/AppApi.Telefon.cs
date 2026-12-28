using System.Security.Claims;
using Baudorf.Crm.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.App;

/// <summary>
/// Freischaltung des Telefons. Die App schickt bei jedem Aufruf ihren Schlüssel und ihre Versionsnummer mit.
/// Passt etwas nicht, kommt 423 mit "stand": code (nicht freigeschaltet), gesperrt, person (gehört jemand anderem),
/// abgemeldet (neu anmelden) oder update (Version zu alt).
/// </summary>
public static partial class AppApi
{
    public const string KopfSchluessel = "X-Baudorf-Telefon";
    public const string KopfVersion = "X-Baudorf-Version";
    private static readonly object Merker = new();

    private static void MapTelefon(IEndpointRouteBuilder app, RouteGroupBuilder g)
    {
        // Noch ohne Anmeldung: der Code selbst ist der Nachweis.
        app.MapPost("/api/app/freischalten", FreischaltenAsync).AllowAnonymous().WithMetadata(new RequestSizeLimitAttribute(4 * 1024));
        g.MapPost("/telefon", TelefonAsync).WithMetadata(new TelefonMeldung());
    }

    /// <summary>Darf auch eine veraltete oder gerade abgemeldete App aufrufen, sonst käme sie nie an die neue Version.</summary>
    private sealed class TelefonMeldung;

    private static int VersionCode(HttpContext ctx) => int.TryParse(ctx.Request.Headers[KopfVersion], out var c) && c is > 0 and < 1_000_000 ? c : 0;
    private static AppTelefon? Telefon(HttpContext ctx) => ctx.Items[Merker] as AppTelefon;

    private static IResult Stand(string stand, string grund) => Results.Json(new { stand, grund = T(grund) }, statusCode: StatusCodes.Status423Locked);

    private static async ValueTask<object?> PruefenAsync(EndpointFilterInvocationContext c, EndpointFilterDelegate next)
    {
        var ctx = c.HttpContext;
        var dienst = ctx.RequestServices.GetRequiredService<TelefonDienst>();
        var ct = ctx.RequestAborted;
        var schluessel = ctx.Request.Headers[KopfSchluessel].ToString();
        var einstellung = await dienst.EinstellungAsync(ct);
        var code = VersionCode(ctx);
        var meldung = ctx.GetEndpoint()?.Metadata.GetMetadata<TelefonMeldung>() is not null;

        if (schluessel.Length == 0)
        {
            if (einstellung.NurMitCode || meldung) return Stand("code", "Dieses Telefon ist noch nicht freigeschaltet. Bitte die neue Version der App auf crm.baudorf.de/app laden.");
        }
        else
        {
            if (schluessel.Length != 64 || await dienst.FindenAsync(schluessel, ct) is not { } t) return Stand("code", "Dieses Telefon ist nicht freigeschaltet. Bitte einen Code eingeben.");
            if (t.Gesperrt) return Stand("gesperrt", "Dieses Telefon ist gesperrt.");
            if (!string.Equals(t.Email, ctx.User.FindFirstValue("email"), StringComparison.OrdinalIgnoreCase))
                return Stand("person", "Dieses Telefon ist für eine andere Person freigeschaltet. Bitte mit deren Baudorf ID anmelden oder einen neuen Code anfordern.");
            if (t.Abgemeldet && !meldung) return Stand("abgemeldet", "Bitte neu anmelden.");
            ctx.Items[Merker] = t;
        }
        if (code < einstellung.MindestCode && !meldung) return Stand("update", "Diese Version kann nicht mehr verwendet werden. Bitte die App aktualisieren.");
        return await next(c);
    }

    private static async Task<IResult> FreischaltenAsync([FromBody] AppFreischaltenEingabe d, HttpContext ctx, TelefonDienst dienst, AppBremse bremse)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (!bremse.Code(ctx.Connection.RemoteIpAddress))
            return Results.Json(new { grund = T("Zu viele Versuche. Bitte in zehn Minuten noch einmal versuchen.") }, statusCode: StatusCodes.Status429TooManyRequests);
        if (d.Code is not { Length: 8 } code || !code.All(char.IsAsciiDigit)) return Grund("Der Code hat acht Ziffern.");
        var (schluessel, name, fehler) = await dienst.FreischaltenAsync(code, d.Vorher is { Length: 64 } v ? v : null,
            TelefonDienst.Sauber(d.Modell, 80, "Android"), TelefonDienst.Sauber(d.Android, 20), TelefonDienst.Sauber(d.Version, 20), VersionCode(ctx));
        return fehler is not null ? Grund(fehler) : Results.Ok(new AppFreigeschaltet(schluessel!, name!));
    }

    /// <summary>Bei jedem Öffnen der App: Stand des Telefons merken und sagen, ob es eine neue Version gibt.</summary>
    private static async Task<IResult> TelefonAsync([FromBody] AppTelefonEingabe d, HttpContext ctx, CrmDbContext db, TelefonDienst dienst, CancellationToken ct)
    {
        var t = (await db.AppTelefone.FirstOrDefaultAsync(x => x.Id == Telefon(ctx)!.Id, ct))!;
        if (t.Abgemeldet && !d.Angemeldet) return Stand("abgemeldet", "Bitte neu anmelden.");
        var (code, version, jetzt) = (VersionCode(ctx), TelefonDienst.Sauber(d.Version, 20), Zeit.Jetzt);

        var neuer = code > t.VersionCode;
        (t.Modell, t.Android, t.Version, t.VersionCode) = (TelefonDienst.Sauber(d.Modell, 80, t.Modell), TelefonDienst.Sauber(d.Android, 20, t.Android), version, code);
        (t.Mitteilungen, t.Wartend, t.GesehenAm, t.Name) = (d.Mitteilungen, Math.Clamp(d.Wartend, 0, 9999), jetzt, TelefonDienst.Sauber(ctx.User.Anzeigename(), 100, t.Name));
        if (neuer) db.AppEreignisse.Add(TelefonDienst.Ereignis(AppEreignisse.Aktualisiert, t));
        if (d.Angemeldet) { t.Abgemeldet = false; db.AppEreignisse.Add(TelefonDienst.Ereignis(AppEreignisse.Angemeldet, t)); }
        else if (d.Geoeffnet)
        {
            // Kurz weg und wieder da ist kein neuer Eintrag.
            var ab = jetzt.AddMinutes(-10);
            if (!await db.AppEreignisse.AnyAsync(e => e.TelefonId == t.Id && e.Zeitpunkt > ab && (e.Art == AppEreignisse.Geoeffnet || e.Art == AppEreignisse.Angemeldet), ct))
                db.AppEreignisse.Add(TelefonDienst.Ereignis(AppEreignisse.Geoeffnet, t));
        }
        await db.SaveChangesAsync(ct);

        var einstellung = await dienst.EinstellungAsync(ct);
        var pflicht = code < einstellung.MindestCode;
        var neu = await dienst.NeuesteAsync(ct) is { } v && v.Code > code && (pflicht || einstellung.Anbieten)
            ? new AppNeueVersion(v.Code, TelefonDienst.Kurz(v.Name), TelefonDienst.Mb(v.Groesse), v.Groesse, v.Sha256, $"/app/{v.Datei}", TelefonDienst.Neuerungen(v)) : null;
        return Results.Ok(new AppTelefonStand(pflicht, neu));
    }
}

public sealed record AppFreischaltenEingabe(string? Code, string? Vorher, string? Modell, string? Android, string? Version);
public sealed record AppFreigeschaltet(string Schluessel, string Name);
/// <param name="Geoeffnet">gerade entsperrt</param>
/// <param name="Angemeldet">gerade mit Baudorf ID angemeldet</param>
/// <param name="Wartend">Aufnahmen, die noch nicht gesendet sind</param>
public sealed record AppTelefonEingabe(string? Modell, string? Android, string? Version, bool? Mitteilungen, int Wartend, bool Geoeffnet, bool Angemeldet);
public sealed record AppNeueVersion(int Code, string Name, string Groesse, long Bytes, string Sha256, string Pfad, string[] Neuerungen);
public sealed record AppTelefonStand(bool Pflicht, AppNeueVersion? Neu);
