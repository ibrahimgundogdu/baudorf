using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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
public class Zugaenge(PcDbContext db, IEmailService mail, IOptions<SiteOptions> site, IOptions<EmailOptions> emailOptions,
    IOptions<EingangOptions> crm, ILogger<Zugaenge> logger)
{
    /// <summary>Einladung gespeichert, nur der Versand schlug fehl (kein harter Fehler).</summary>
    public static string MailFehler => Sprache.T("Einladung gespeichert, aber die E-Mail konnte nicht versendet werden. Bitte erneut senden.", "Invitation saved, but the email could not be sent. Please resend.");

    public static readonly TimeSpan Gueltigkeit = TimeSpan.FromDays(7);

    public static string Normalisieren(string email) => email.Trim().ToLowerInvariant();

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string NeuesToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Wer(ClaimsPrincipal u) =>
        u.FindFirst("email")?.Value ?? u.FindFirst("name")?.Value ?? u.FindFirst("sub")?.Value ?? "unbekannt";

    public void Protokollieren(string aktion, string email, int? objektId, string von, string? details = null) =>
        db.ZugangsProtokolle.Add(new ZugangsProtokoll
        {
            Aktion = aktion, Email = email, ObjektId = objektId, Von = von,
            Details = details is { Length: > 500 } ? details[..500] : details,
        });

    /// <summary>Legt eine Einladung an, zieht ältere offene Einladungen für dieselbe Adresse zurück und verschickt die Mail.</summary>
    public async Task<(bool Ok, string? Fehler)> EinladenAsync(int objektId, string email, string? name, ZugangsRolle rolle,
        string sprache, string von, int? anfrageId = null, CancellationToken ct = default)
    {
        email = Normalisieren(email);
        var objekt = await db.Objekte.FirstOrDefaultAsync(o => o.Id == objektId && o.Aktiv, ct);
        if (objekt is null) return (false, Sprache.T("Objekt nicht gefunden.", "Property not found."));
        if (await db.Zugaenge.AnyAsync(z => z.ObjektId == objektId && z.Email == email, ct))
            return (false, Sprache.T("Diese Adresse hat für das Objekt bereits Zugang.", "This address already has access to the property."));

        var jetzt = DateTime.UtcNow;
        var alte = await db.Einladungen
            .Where(e => e.ObjektId == objektId && e.Email == email && e.AngenommenAm == null && e.ZurueckgezogenAm == null)
            .ToListAsync(ct);
        foreach (var a in alte) a.ZurueckgezogenAm = jetzt;

        var token = NeuesToken();
        var einladung = new Einladung
        {
            ObjektId = objektId, Email = email, Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            Rolle = rolle, Sprache = sprache == "en" ? "en" : "de", TokenHash = Hash(token),
            GueltigBis = jetzt + Gueltigkeit, ErstelltVon = von, ZugangsanfrageId = anfrageId,
        };
        db.Einladungen.Add(einladung);
        Protokollieren("einladung", email, objektId, von, alte.Count > 0 ? $"ersetzt {alte.Count} offene Einladung(en)" : null);
        await db.SaveChangesAsync(ct);

        try
        {
            await mail.SendAsync(email, Betreff(einladung.Sprache), EinladungsMail(einladung, objekt, token), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Einladung {Id} konnte nicht versendet werden.", einladung.Id);
            return (false, MailFehler);
        }
        return (true, null);
    }

    /// <summary>Offene, gültige Einladung zum Token (ohne Prüfung der angemeldeten Person).</summary>
    public async Task<(Einladung? Einladung, AnnahmeErgebnis Status)> FindenAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return (null, AnnahmeErgebnis.Ungueltig);
        var hash = Hash(token);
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

    private string Basis => site.Value.BaseUrl.TrimEnd('/');
    public string VerwaltungUrl => Basis + "/verwaltung/zugaenge";
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    private static string Betreff(string sprache) => sprache == "en"
        ? "Your invitation to the BAUDORF PROPERTY CARE client area"
        : "Ihre Einladung in den Kundenbereich von BAUDORF PROPERTY CARE";

    private string EinladungsMail(Einladung e, Objekt o, string token)
    {
        var link = $"{Basis}/konto/einladung/{token}";
        var en = e.Sprache == "en";
        var anrede = string.IsNullOrWhiteSpace(e.Name) ? (en ? "Hello," : "Guten Tag,") : (en ? $"Hello {E(e.Name)}," : $"Guten Tag {E(e.Name)},");
        var objekt = $"{E(o.Bezeichnung)}, {E(o.Ort)}";
        var bis = e.GueltigBis.ToString(en ? "d MMMM yyyy" : "d. MMMM yyyy", en ? System.Globalization.CultureInfo.GetCultureInfo("en-GB") : Sprache.De);
        return en
            ? $"""
              <p>{anrede}</p>
              <p>Andrea Krüger has given you access to the client area of BAUDORF PROPERTY CARE for <strong>{objekt}</strong>. There you will find reports, notes, documents and appointments for the property.</p>
              <p><a href="{link}" style="display:inline-block;padding:12px 22px;border-radius:999px;background:#111D1A;color:#FBFAF6;text-decoration:none">Accept invitation</a></p>
              <p>You sign in with Baudorf ID using this email address ({E(e.Email)}). You will receive a one-time code by email, no password is needed.</p>
              <p style="color:#5E6E68">The link is valid until {bis} and only works for this email address. If you were not expecting this invitation, simply ignore this email.</p>
              <p>Kind regards<br>Andrea Krüger<br>BAUDORF PROPERTY CARE · {E(site.Value.Telefon)}</p>
              """
            : $"""
              <p>{anrede}</p>
              <p>Andrea Krüger hat Ihnen den Kundenbereich von BAUDORF PROPERTY CARE für <strong>{objekt}</strong> freigegeben. Dort finden Sie Berichte, Hinweise, Dokumente und Termine zur Immobilie.</p>
              <p><a href="{link}" style="display:inline-block;padding:12px 22px;border-radius:999px;background:#111D1A;color:#FBFAF6;text-decoration:none">Einladung annehmen</a></p>
              <p>Sie melden sich mit Baudorf ID und dieser E-Mail-Adresse an ({E(e.Email)}). Sie erhalten einen einmaligen Code per E-Mail, ein Passwort ist nicht nötig.</p>
              <p style="color:#5E6E68">Der Link ist bis zum {bis} gültig und funktioniert nur für diese E-Mail-Adresse. Wenn Sie diese Einladung nicht erwartet haben, können Sie die E-Mail einfach ignorieren.</p>
              <p>Mit freundlichen Grüßen<br>Andrea Krüger<br>BAUDORF PROPERTY CARE · {E(site.Value.Telefon)}</p>
              """;
    }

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

    public async Task AblehnungSendenAsync(Zugangsanfrage a, CancellationToken ct = default)
    {
        var en = a.Sprache == "en";
        var body = en
            ? $"""
              <p>Hello {E(a.Name)},</p>
              <p>thank you for your request for access to the BAUDORF PROPERTY CARE client area. Unfortunately we cannot grant access at this time. Access is only possible for people who have been named by the client for the property.</p>
              <p>If you have any questions, Andrea Krüger is happy to speak with you personally: {E(site.Value.Telefon)}.</p>
              <p>Kind regards<br>BAUDORF PROPERTY CARE</p>
              """
            : $"""
              <p>Guten Tag {E(a.Name)},</p>
              <p>vielen Dank für Ihre Anfrage zum Kundenbereich von BAUDORF PROPERTY CARE. Leider können wir Ihnen derzeit keinen Zugang einrichten. Zugang erhalten nur Personen, die von der auftraggebenden Person für das Objekt benannt wurden.</p>
              <p>Bei Fragen spricht Andrea Krüger gern persönlich mit Ihnen: {E(site.Value.Telefon)}.</p>
              <p>Mit freundlichen Grüßen<br>BAUDORF PROPERTY CARE</p>
              """;
        await mail.SendAsync(a.Email, en ? "Your request for client area access" : "Ihre Anfrage zum Kundenbereich", body, ct);
    }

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
