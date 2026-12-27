using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Baudorf.Shared.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Baudorf.PropertyCare.Data;

/// <summary>Adresse der Website und Telefonnummer für die E-Mails an Kunden.</summary>
public sealed record EinladungsKontakt(string BaseUrl, string Telefon);

public enum EinladungErgebnis
{
    Ok,
    ObjektFehlt,
    /// <summary>Die Adresse hat für das Objekt schon Zugang.</summary>
    SchonZugang,
    /// <summary>Einladung gespeichert, nur der Versand schlug fehl.</summary>
    MailFehler,
}

/// <summary>
/// Einladungen in den Kundenbereich. Website und CRM (/care/zugaenge) verschicken sie über denselben Weg.
/// Keine offene Registrierung: Zugang entsteht nur über eine Einladung, die BAUDORF verschickt.
/// </summary>
public class Einladungsdienst(PcDbContext db, IEmailService mail, EinladungsKontakt kontakt, ILogger<Einladungsdienst> logger)
{
    public const string Absender = "BAUDORF PROPERTY CARE";
    public static readonly TimeSpan Gueltigkeit = TimeSpan.FromDays(7);

    public static string Normalisieren(string email) => email.Trim().ToLowerInvariant();

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string NeuesToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public void Protokollieren(string aktion, string email, int? objektId, string von, string? details = null) =>
        db.ZugangsProtokolle.Add(new ZugangsProtokoll
        {
            Aktion = aktion, Email = email, ObjektId = objektId, Von = von.Length > 200 ? von[..200] : von,
            Details = details is { Length: > 500 } ? details[..500] : details,
        });

    /// <summary>Legt eine Einladung an, zieht ältere offene Einladungen für dieselbe Adresse zurück und verschickt die Mail.</summary>
    public async Task<EinladungErgebnis> EinladenAsync(int objektId, string email, string? name, ZugangsRolle rolle,
        string sprache, string von, int? anfrageId = null, CancellationToken ct = default)
    {
        email = Normalisieren(email);
        name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        var objekt = await db.Objekte.FirstOrDefaultAsync(o => o.Id == objektId && o.Aktiv, ct);
        if (objekt is null) return EinladungErgebnis.ObjektFehlt;
        if (await db.Zugaenge.AnyAsync(z => z.ObjektId == objektId && z.Email == email, ct)) return EinladungErgebnis.SchonZugang;

        var jetzt = DateTime.UtcNow;
        var alte = await db.Einladungen
            .Where(e => e.ObjektId == objektId && e.Email == email && e.AngenommenAm == null && e.ZurueckgezogenAm == null)
            .ToListAsync(ct);
        foreach (var a in alte) a.ZurueckgezogenAm = jetzt;

        var token = NeuesToken();
        var einladung = new Einladung
        {
            ObjektId = objektId, Email = email, Name = name is { Length: > 120 } ? name[..120] : name,
            Rolle = rolle, Sprache = sprache == "en" ? "en" : "de", TokenHash = Hash(token),
            GueltigBis = jetzt + Gueltigkeit, ErstelltVon = von.Length > 200 ? von[..200] : von, ZugangsanfrageId = anfrageId,
        };
        db.Einladungen.Add(einladung);
        Protokollieren("einladung", email, objektId, von, alte.Count > 0 ? $"ersetzt {alte.Count} offene Einladung(en)" : null);
        await db.SaveChangesAsync(ct);

        try
        {
            // Die Einladung ist gespeichert: Versand nicht mit der Anfrage abbrechen
            await mail.SendAsync(email, Betreff(einladung.Sprache), EinladungsMail(einladung, objekt, token, await TelefonAsync()), CancellationToken.None, Absender);
            return EinladungErgebnis.Ok;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Einladung {Id} konnte nicht versendet werden.", einladung.Id);
            return EinladungErgebnis.MailFehler;
        }
    }

    /// <summary>Im CRM gepflegte Telefonnummer der Website, sonst die aus der Konfiguration.</summary>
    private async Task<string> TelefonAsync() =>
        await db.WebAngaben.Where(a => a.Schluessel == WebAngabe.Telefon).Select(a => a.Wert).FirstOrDefaultAsync() ?? kontakt.Telefon;

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    private static string Betreff(string sprache) => sprache == "en"
        ? "Your invitation to the BAUDORF PROPERTY CARE client area"
        : "Ihre Einladung in den Kundenbereich von BAUDORF PROPERTY CARE";

    private string EinladungsMail(Einladung e, Objekt o, string token, string telefon)
    {
        var link = $"{kontakt.BaseUrl.TrimEnd('/')}/konto/einladung/{token}";
        var en = e.Sprache == "en";
        var anrede = string.IsNullOrWhiteSpace(e.Name) ? (en ? "Hello," : "Guten Tag,") : (en ? $"Hello {E(e.Name)}," : $"Guten Tag {E(e.Name)},");
        var objekt = $"{E(o.Bezeichnung)}, {E(o.Ort)}";
        var bis = e.GueltigBis.ToString(en ? "d MMMM yyyy" : "d. MMMM yyyy", CultureInfo.GetCultureInfo(en ? "en-GB" : "de-DE"));
        return en
            ? $"""
              <p>{anrede}</p>
              <p>Andrea Krüger has given you access to the client area of BAUDORF PROPERTY CARE for <strong>{objekt}</strong>. There you will find reports, notes, documents and appointments for the property.</p>
              <p><a href="{link}" style="display:inline-block;padding:12px 22px;border-radius:999px;background:#111D1A;color:#FBFAF6;text-decoration:none">Accept invitation</a></p>
              <p>You sign in with Baudorf ID using this email address ({E(e.Email)}). You will receive a one-time code by email, no password is needed.</p>
              <p style="color:#5E6E68">The link is valid until {bis} and only works for this email address. If you were not expecting this invitation, simply ignore this email.</p>
              <p>Kind regards<br>Andrea Krüger<br>BAUDORF PROPERTY CARE · {E(telefon)}</p>
              """
            : $"""
              <p>{anrede}</p>
              <p>Andrea Krüger hat Ihnen den Kundenbereich von BAUDORF PROPERTY CARE für <strong>{objekt}</strong> freigegeben. Dort finden Sie Berichte, Hinweise, Dokumente und Termine zur Immobilie.</p>
              <p><a href="{link}" style="display:inline-block;padding:12px 22px;border-radius:999px;background:#111D1A;color:#FBFAF6;text-decoration:none">Einladung annehmen</a></p>
              <p>Sie melden sich mit Baudorf ID und dieser E-Mail-Adresse an ({E(e.Email)}). Sie erhalten einen einmaligen Code per E-Mail, ein Passwort ist nicht nötig.</p>
              <p style="color:#5E6E68">Der Link ist bis zum {bis} gültig und funktioniert nur für diese E-Mail-Adresse. Wenn Sie diese Einladung nicht erwartet haben, können Sie die E-Mail einfach ignorieren.</p>
              <p>Mit freundlichen Grüßen<br>Andrea Krüger<br>BAUDORF PROPERTY CARE · {E(telefon)}</p>
              """;
    }

    public async Task AblehnungSendenAsync(Zugangsanfrage a)
    {
        var telefon = await TelefonAsync();
        var en = a.Sprache == "en";
        var body = en
            ? $"""
              <p>Hello {E(a.Name)},</p>
              <p>thank you for your request for access to the BAUDORF PROPERTY CARE client area. Unfortunately we cannot grant access at this time. Access is only possible for people who have been named by the client for the property.</p>
              <p>If you have any questions, Andrea Krüger is happy to speak with you personally: {E(telefon)}.</p>
              <p>Kind regards<br>BAUDORF PROPERTY CARE</p>
              """
            : $"""
              <p>Guten Tag {E(a.Name)},</p>
              <p>vielen Dank für Ihre Anfrage zum Kundenbereich von BAUDORF PROPERTY CARE. Leider können wir Ihnen derzeit keinen Zugang einrichten. Zugang erhalten nur Personen, die von der auftraggebenden Person für das Objekt benannt wurden.</p>
              <p>Bei Fragen spricht Andrea Krüger gern persönlich mit Ihnen: {E(telefon)}.</p>
              <p>Mit freundlichen Grüßen<br>BAUDORF PROPERTY CARE</p>
              """;
        await mail.SendAsync(a.Email, en ? "Your request for client area access" : "Ihre Anfrage zum Kundenbereich", body, CancellationToken.None, Absender);
    }
}
