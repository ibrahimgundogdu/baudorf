using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Push;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services.App;

/// <summary>Das Telefon meldet sich für Push-Nachrichten an und speichert seine Einstellungen.</summary>
public static partial class AppApi
{
    private static void MapGeraet(RouteGroupBuilder g)
    {
        g.MapPost("/geraet", GeraetAsync);
        g.MapPost("/geraet/probe", ProbeAsync);
    }

    /// <summary>Bei jedem Start der App. Ohne Einstellungen bleibt, was gespeichert ist.</summary>
    private static async Task<IResult> GeraetAsync([FromBody] AppGeraetEingabe d, ClaimsPrincipal ich, CrmDbContext db, KalenderService kalender, PushDienst push, CareStatus care, HttpContext ctx, CancellationToken ct)
    {
        if (Leer(d.Token) is not { Length: >= 20 and <= 512 } token || ich.FindFirstValue("email")?.ToLowerInvariant() is not { Length: > 0 and <= 256 } email)
            return Grund("Dieses Gerät kann keine Nachrichten empfangen.");
        await kalender.MerkenAsync(ich);
        var name = ich.Anzeigename();
        var g = await db.AppGeraete.FirstOrDefaultAsync(x => x.Token == token, ct);
        // Google vergibt gelegentlich eine neue Adresse: die Einstellungen ziehen mit um.
        if (g is null && Leer(d.Vorher) is { } vorher) g = await db.AppGeraete.FirstOrDefaultAsync(x => x.Token == vorher && x.Email == email, ct);
        if (g is null) db.AppGeraete.Add(g = new AppGeraet { ErstelltAm = Zeit.Jetzt });
        (g.Token, g.Email, g.Name, g.DarfCare, g.GesehenAm) = (token, email, name.Length > 100 ? name[..100] : name, care.Aktiv && ich.DarfCare(), Zeit.Jetzt);
        g.TelefonId = Telefon(ctx)?.Id;
        if (d.Einstellungen is { } e)
            (g.Web, g.PropertyCare, g.Widerrufe, g.Morgen, g.Aufgaben, g.Besuche, g.Nachtruhe, g.Sonntag) = (e.Web, e.PropertyCare, e.Widerrufe, e.Morgen, e.Aufgaben, e.Besuche, e.Nachtruhe, e.Sonntag);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new AppGeraetStand(push.Aktiv, g.DarfCare, new(g.Web, g.PropertyCare, g.Widerrufe, g.Morgen, g.Aufgaben, g.Besuche, g.Nachtruhe, g.Sonntag)));
    }

    /// <summary>Testnachricht an das eigene Gerät.</summary>
    private static async Task<IResult> ProbeAsync([FromBody] AppGeraetEingabe d, ClaimsPrincipal ich, CrmDbContext db, PushDienst push, CancellationToken ct)
    {
        var email = ich.FindFirstValue("email")?.ToLowerInvariant();
        if (await db.AppGeraete.Where(x => x.Token == d.Token && x.Email == email).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct) is not { } id) return Results.NotFound();
        if (!push.Aktiv) return Grund("Benachrichtigungen sind auf dem Server noch nicht eingerichtet.");
        if (!await db.AppNachrichten.AnyAsync(n => n.GeraetId == id && n.Typ == PushTypen.Probe, ct)) await push.ProbeAsync(id);
        return Results.NoContent();
    }
}
