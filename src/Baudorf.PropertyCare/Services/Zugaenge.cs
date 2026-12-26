using System.Net;
using System.Security.Claims;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Eingang;
using Baudorf.Shared.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.PropertyCare.Services;

public enum AnnahmeErgebnis { Ok, Ungueltig, Abgelaufen, BereitsAngenommen, AndereEmail }

/// <summary>
/// Einladungen, Zugangsanfragen und Protokoll. Keine offene Registrierung:
/// Zugang entsteht nur über eine Einladung, die BAUDORF verschickt.
/// </summary>
public class Zugaenge(PcDbContext db, Einladungsdienst dienst, IEmailService mail, IOptions<SiteOptions> site, IOptions<EmailOptions> emailOptions,
    IOptions<EingangOptions> crm, ILogger<Zugaenge> logger)
{
    /// <summary>Einladung gespeichert, nur der Versand schlug fehl (kein harter Fehler).</summary>
    public static string MailFehler => Sprache.T("Einladung gespeichert, aber die E-Mail konnte nicht versendet werden. Bitte erneut senden.", "Invitation saved, but the email could not be sent. Please resend.");

    public static string Normalisieren(string email) => Einladungsdienst.Normalisieren(email);

    public static string Wer(ClaimsPrincipal u) =>
        u.FindFirst("email")?.Value ?? u.FindFirst("name")?.Value ?? u.FindFirst("sub")?.Value ?? "unbekannt";

    public void Protokollieren(string aktion, string email, int? objektId, string von, string? details = null) =>
        dienst.Protokollieren(aktion, email, objektId, von, details);

    public async Task<(bool Ok, string? Fehler)> EinladenAsync(int objektId, string email, string? name, ZugangsRolle rolle,
        string sprache, string von, int? anfrageId = null, CancellationToken ct = default) =>
        await dienst.EinladenAsync(objektId, email, name, rolle, sprache, von, anfrageId, ct) switch
        {
            EinladungErgebnis.Ok => (true, null),
            EinladungErgebnis.ObjektFehlt => (false, Sprache.T("Objekt nicht gefunden.", "Property not found.")),
            EinladungErgebnis.SchonZugang => (false, Sprache.T("Diese Adresse hat für das Objekt bereits Zugang.", "This address already has access to the property.")),
            _ => (false, MailFehler),
        };

    /// <summary>Offene, gültige Einladung zum Token (ohne Prüfung der angemeldeten Person).</summary>
    public async Task<(Einladung? Einladung, AnnahmeErgebnis Status)> FindenAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return (null, AnnahmeErgebnis.Ungueltig);
        var hash = Einladungsdienst.Hash(token);
        var e = await db.Einladungen.Include(x => x.Objekt).FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (e is null || e.ZurueckgezogenAm is not null || !e.Objekt.Aktiv) return (null, AnnahmeErgebnis.Ungueltig);
        if (e.AngenommenAm is not null) return (e, AnnahmeErgebnis.BereitsAngenommen);
        if (e.GueltigBis <= DateTime.UtcNow) return (e, AnnahmeErgebnis.Abgelaufen);
        return (e, AnnahmeErgebnis.Ok);
    }

    /// <summary>Nimmt die Einladung für die angemeldete Person an. Gilt nur, wenn deren Baudorf-ID-Adresse übereinstimmt.</summary>
    public async Task<(Einladung? Einladung, AnnahmeErgebnis Status)> AnnehmenAsync(string token, ClaimsPrincipal u, CancellationToken ct = default)
    {
        var (e, status) = await FindenAsync(token, ct);
        if (e is null || status != AnnahmeErgebnis.Ok) return (e, status);
        var sub = Kundenzugang.Sub(u);
        var email = Kundenzugang.Email(u);
        if (sub is null || email is null || email != e.Email) return (e, AnnahmeErgebnis.AndereEmail);

        var zugang = await db.Zugaenge.FirstOrDefaultAsync(z => z.ObjektId == e.ObjektId && z.Email == e.Email, ct);
        if (zugang is null)
            db.Zugaenge.Add(new ObjektZugang { ObjektId = e.ObjektId, Email = e.Email, Name = e.Name ?? u.FindFirst("name")?.Value, Rolle = e.Rolle, Sub = sub });
        else
            zugang.Sub = sub;
        e.AngenommenAm = DateTime.UtcNow;
        Protokollieren("angenommen", e.Email, e.ObjektId, e.Email);
        await db.SaveChangesAsync(ct);
        return (e, AnnahmeErgebnis.Ok);
    }

    // ------------------------------------------------------------------ Mails

    /// <summary>Freigabe von Zugangsanfragen: im CRM, ohne eingerichtetes CRM auf dieser Website.</summary>
    public string VerwaltungUrl => crm.Value.Seite("/care/zugaenge") ?? site.Value.BaseUrl.TrimEnd('/') + "/verwaltung/zugaenge";
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    public async Task AnfrageMeldenAsync(Zugangsanfrage a, Guid schluessel, CancellationToken ct = default)
    {
        var body = $"""
            <p><strong>Neue Zugangsanfrage zum Kundenbereich</strong> ({(a.Sprache == "en" ? "englisch" : "deutsch")})</p>
            <p>Name: {E(a.Name)}<br>E-Mail: {E(a.Email)}<br>Telefon: {E(a.Telefon)}<br>Objekt: {E(a.ObjektAngabe)}<br>Beziehung: {E(BeziehungText(a.Beziehung).De)}</p>
            <p style="white-space:pre-wrap">{E(a.Nachricht)}</p>
            <p>Bitte telefonisch prüfen und Vollmacht klären, dann unter <a href="{VerwaltungUrl}">{VerwaltungUrl}</a> freigeben oder ablehnen.</p>
            {crm.Value.MailKnopf(schluessel)}
            <p style="color:#888">Anfrage Nr. {a.Id}, {a.ErstelltAm:dd.MM.yyyy HH:mm} UTC.</p>
            """;
        try { await mail.SendAsync(emailOptions.Value.NotifyTo, $"Property Care: Zugangsanfrage {a.Name}", body, ct); }
        catch (Exception ex) { logger.LogError(ex, "Benachrichtigung zu Zugangsanfrage {Id} fehlgeschlagen.", a.Id); }
    }

    public Task AblehnungSendenAsync(Zugangsanfrage a) => dienst.AblehnungSendenAsync(a);

    public static Txt BeziehungText(Beziehung b) => b switch
    {
        Beziehung.Eigentuemer => new("Eigentümer/in", "Owner"),
        Beziehung.Erbe => new("Erbe/Erbin oder Erbengemeinschaft", "Heir or community of heirs"),
        Beziehung.Bevollmaechtigt => new("Bevollmächtigte Person", "Authorised representative"),
        Beziehung.Angehoeriger => new("Angehörige/r", "Relative"),
        Beziehung.Verwaltung => new("Hausverwaltung oder Nachlassvertretung", "Property manager or estate representative"),
        _ => new("Sonstiges", "Other"),
    };
}
