using Baudorf.Crm.Services.Protokollierung;
using System.Net;
using Baudorf.Crm.Data;
using Baudorf.Shared.Eingang;
using Baudorf.Shared.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.Crm.Services;

/// <summary>
/// Eingangsbestätigung für einen Widerruf (§ 356a Abs. 4 BGB: Inhalt der Erklärung, Datum und Uhrzeit des Eingangs).
/// Sie geht von selbst hinaus (WiderrufBestaetiger) oder auf Knopfdruck und sagt nichts darüber, ob der Widerruf wirksam ist.
/// </summary>
public class WiderrufBestaetigung(CrmDbContext db, IEmailService mail, IOptions<EmailOptions> optionen, IWebHostEnvironment env, ILogger<WiderrufBestaetigung> logger)
{
    /// <summary>Steht in BestaetigtVon, wenn niemand auf den Knopf gedrückt hat.</summary>
    public const string Automatisch = "Automatisch";

    public enum Ergebnis { Gesendet, SchonGesendet, Fehlgeschlagen }

    public async Task<Ergebnis> SendenAsync(Eingang e, string person)
    {
        if (e.Art != EingangArten.Widerruf || string.IsNullOrWhiteSpace(e.Email) || (!optionen.Value.IsConfigured && !env.IsDevelopment())) return Ergebnis.Fehlgeschlagen;

        // Bedingung im UPDATE: bei Doppelklick geht nur eine E-Mail hinaus.
        var n = await db.Eingaenge.Where(x => x.Id == e.Id && x.BestaetigtAm == null).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.BestaetigtAm, Zeit.Jetzt).SetProperty(x => x.BestaetigtVon, person)));
        if (n == 0) return Ergebnis.SchonGesendet;
        try
        {
            await mail.SendAsync(e.Email, "Eingangsbestätigung zu Ihrem Widerruf", Text(e), CancellationToken.None, "Baudorf Immobilien");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Eingangsbestätigung für Widerruf {Id} fehlgeschlagen.", e.Id);
            await db.Eingaenge.Where(x => x.Id == e.Id).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s
                .SetProperty(x => x.BestaetigtAm, (DateTime?)null).SetProperty(x => x.BestaetigtVon, (string?)null)));
            return Ergebnis.Fehlgeschlagen;
        }
        // Automatisch bestätigt heißt nicht bearbeitet: der Eingang bleibt "Neu", bis ihn jemand ansieht.
        if (person != Automatisch) await db.Eingaenge.Where(x => x.Id == e.Id && x.Status == EingangStatus.Neu).ProtokolliertAsync(db, q => q.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status, EingangStatus.InBearbeitung).SetProperty(x => x.Zustaendig, x => x.Zustaendig ?? person)));
        logger.LogInformation("Eingangsbestätigung für Widerruf {Id} gesendet von {Person}.", e.Id, person);
        return Ergebnis.Gesendet;
    }

    private static string Text(Eingang e)
    {
        static string H(string? s) => WebUtility.HtmlEncode(s?.Trim() ?? "").Replace("\r\n", "\n").Replace("\n", "<br>");
        static string Zeile(string name, string? wert) => string.IsNullOrWhiteSpace(wert) ? "" : $"<p><strong>{name}:</strong><br>{H(wert)}</p>";
        return $"""
            <p>Guten Tag {H(e.Name)},</p>
            <p>Ihre Widerrufserklärung ist am {e.ErstelltAm:dd.MM.yyyy} um {e.ErstelltAm:HH:mm:ss} Uhr bei uns eingegangen. Ihre Angaben:</p>
            {Zeile("Name", e.Name)}{Zeile("Anschrift", e.Anschrift)}{Zeile("E-Mail", e.Email)}
            {string.Concat(e.FelderListe.Select(f => Zeile(H(f.Name), f.Wert)))}{Zeile("Datum und Beschreibung", e.Nachricht)}
            <p>Diese E-Mail bestätigt den Eingang Ihrer Erklärung. Wir prüfen sie und melden uns bei Ihnen.</p>
            <p style="color:#5C5550">We have received your withdrawal notice. This email confirms its receipt.</p>
            <p>Mit freundlichen Grüßen<br>Baudorf Immobilien GmbH</p>
            """;
    }
}
