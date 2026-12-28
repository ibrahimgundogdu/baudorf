using System.Globalization;
using System.Net;
using System.Text;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Push;
using Baudorf.Shared.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.Crm.Services;

/// <summary>Sendet fällige Erinnerungen an Termine und Aufgaben, jede minutengenau und nur einmal. Nur ans Team, nie an Kunden.</summary>
public class TerminErinnerer(IServiceScopeFactory scopes, ILogger<TerminErinnerer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var uhr = new PeriodicTimer(TimeSpan.FromSeconds(30));
        var aufgeraeumt = DateTime.MinValue;
        try
        {
            while (await uhr.WaitForNextTickAsync(stop))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<TerminErinnerung>().RundeAsync(stop);
                    if (DateTime.UtcNow - aufgeraeumt < TimeSpan.FromHours(1)) continue;
                    await scope.ServiceProvider.GetRequiredService<App.TelefonDienst>().AufraeumenAsync(stop); // Anmeldungen der App nur 90 Tage
                    aufgeraeumt = DateTime.UtcNow;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stop.IsCancellationRequested)
                {
                    logger.LogError(ex, "Erinnerungen an Termine: Durchlauf fehlgeschlagen.");
                }
            }
        }
        catch (OperationCanceledException) { }
    }
}

public class TerminErinnerung(CrmDbContext db, IEmailService mail, IOptions<EmailOptions> optionen, IOptions<CareOptions> adressen,
    IWebHostEnvironment env, PushDienst push, ILogger<TerminErinnerung> logger)
{
    /// <summary>Länger verspätet (Server aus, Mailserver gestört) hilft die Erinnerung niemandem mehr.</summary>
    private static readonly TimeSpan ZuSpaet = TimeSpan.FromHours(6);

    public async Task RundeAsync(CancellationToken stop)
    {
        if (!optionen.Value.IsConfigured && !env.IsDevelopment()) return;
        var jetzt = Zeit.Jetzt;
        var faellig = await db.Erinnerungen.AsNoTracking().Where(e => e.GesendetAm == null && e.SendeAm <= jetzt)
            .Include(e => e.Aktivitaet).ThenInclude(a => a.Kontakt).ThenInclude(k => k!.Kommunikation)
            .Include(e => e.Aktivitaet).ThenInclude(a => a.Objekt)
            .Include(e => e.Aktivitaet).ThenInclude(a => a.Kategorie)
            .OrderBy(e => e.SendeAm).Take(50).ToListAsync(stop);

        foreach (var e in faellig)
        {
            if (stop.IsCancellationRequested) return;
            // Bedingung im UPDATE: jede Erinnerung geht nur einmal hinaus, auch wenn sie gerade verschoben wird.
            var zeile = db.Erinnerungen.Where(x => x.Id == e.Id && x.GesendetAm == null && x.SendeAm == e.SendeAm);
            if (await zeile.ExecuteUpdateAsync(s => s.SetProperty(x => x.GesendetAm, jetzt), CancellationToken.None) == 0) continue;
            if (e.Aktivitaet.Erledigt || KalenderService.Zeitpunkt(e.Aktivitaet) is not { } beginn) continue;
            var ganztags = beginn.TimeOfDay == TimeSpan.Zero;
            if ((ganztags ? beginn + KalenderService.GanztagsAb : beginn) < jetzt - ZuSpaet)
            {
                logger.LogWarning("Erinnerung {Id} ist mehr als {Stunden} Stunden zu spät und entfällt.", e.Id, ZuSpaet.TotalHours);
                continue;
            }
            try
            {
                var (an, sprache) = await EmpfaengerAsync(e.Aktivitaet);
                // Auf das Telefon nur beim ersten Versuch: ein Fehler beim Mailversand soll dort nicht noch einmal klingeln.
                if (e.SendeAm == (ganztags ? beginn + KalenderService.GanztagsAb : beginn).AddMinutes(-e.MinutenVorher)) await push.TerminAsync(an, e.Aktivitaet, beginn, ganztags);
                var (betreff, html) = Text(e.Aktivitaet, beginn, ganztags, jetzt, sprache);
                await mail.SendAsync(an, betreff, html, CancellationToken.None, "Baudorf CRM");
                logger.LogInformation("Erinnerung {Id} zu Aktivität {Aktivitaet} gesendet.", e.Id, e.AktivitaetId);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Erinnerung {Id} konnte nicht gesendet werden, neuer Versuch in 5 Minuten.", e.Id);
                await db.Erinnerungen.Where(x => x.Id == e.Id && x.SendeAm == e.SendeAm && x.GesendetAm != null).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.GesendetAm, (DateTime?)null).SetProperty(x => x.SendeAm, jetzt.AddMinutes(5)), CancellationToken.None);
            }
        }
    }

    /// <summary>Zuständige Person, sonst wer den Eintrag angelegt hat, sonst die Adresse für interne Benachrichtigungen.</summary>
    private async Task<(string An, string Sprache)> EmpfaengerAsync(Aktivitaet a)
    {
        foreach (var name in new[] { a.Zustaendig, a.ErstelltVon })
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (await db.Benutzer.AsNoTracking().Where(b => b.Name == name).OrderByDescending(b => b.GesehenAm).FirstOrDefaultAsync() is { } b) return (b.Email, b.Sprache);
        }
        return (optionen.Value.NotifyTo, "de");
    }

    private (string Betreff, string Html) Text(Aktivitaet a, DateTime beginn, bool ganztags, DateTime jetzt, string sprache)
    {
        var vorher = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(sprache == "en" ? "en-GB" : "de-DE");
        try
        {
            static string H(string? s) => WebUtility.HtmlEncode(s?.Trim() ?? "").Replace("\r\n", "\n").Replace("\n", "<br>");
            var minuten = (int)Math.Round((beginn - jetzt).TotalMinutes);
            var wann = (beginn.Date - jetzt.Date).Days switch
            {
                0 when ganztags || minuten <= -5 => Sprache.T("Heute"),
                0 when minuten <= 1 => Sprache.T("Jetzt"),
                0 when minuten < 58 => Sprache.TF("In {0} Minuten", minuten),
                0 when minuten <= 62 => Sprache.T("In 1 Stunde"),
                0 => Sprache.T("Heute"),
                1 => Sprache.T("Morgen"),
                _ => CareFmt.Tag(beginn),
            };
            // Der Betreff erscheint auf dem Sperrbildschirm: nur Art und Uhrzeit, keine Namen und Adressen.
            var art = Sprache.T(a.Kategorie?.Name) ?? KalenderArten.Name(a.Typ == AktivitaetTypen.Termin ? KalenderArten.Termin : KalenderArten.Aufgabe);
            var betreff = $"{wann}: {art}{(ganztags ? "" : ", " + CareFmt.Uhr(beginn))}";

            var zeit = CareFmt.TagJahr(beginn) + (ganztags ? "" : ", " + (a.Ende is { } ende ? Sprache.TF("{0} bis {1}", CareFmt.Uhr(beginn), CareFmt.Uhr(ende)) : CareFmt.UhrText(beginn)));
            var telefon = Telefon(a.Kontakt);
            var html = new StringBuilder($"<h2 style=\"font-size:20px;margin:0 0 14px\">{H(KalenderService.Titel(a))}</h2><p style=\"margin:0 0 8px\"><strong>{H(zeit)}</strong></p>");
            if (a.Ort is not null) html.Append($"<p style=\"margin:0 0 8px\">{H(a.Ort)}</p>");
            if (a.Objekt is not null) html.Append($"<p style=\"margin:0 0 8px\">{H(a.Objekt.Anzeigename)}</p>");
            if (a.Kontakt is not null) html.Append($"<p style=\"margin:0 0 8px\">{H(a.Kontakt.Anzeigename)}{(telefon is null ? "" : $", <a href=\"tel:{H(TelLink(telefon))}\">{H(telefon)}</a>")}</p>");
            if (a.Beschreibung is not null) html.Append($"<p style=\"margin:0 0 8px\">{H(a.Beschreibung)}</p>");
            html.Append($"<p style=\"margin:18px 0\"><a href=\"{H(adressen.Value.CrmUrl.TrimEnd('/'))}/kalender/{a.Id}\" style=\"display:inline-block;padding:11px 18px;border-radius:8px;background:#1C1A17;color:#ffffff;text-decoration:none\">{H(Sprache.T("Im CRM öffnen"))}</a>");
            if (a.Ort is not null) html.Append($" &nbsp; <a href=\"{H(Route(a.Ort))}\">{H(Sprache.T("Route anzeigen"))}</a>");
            html.Append($"</p><p style=\"color:#6B655C;font-size:12px\">{H(Sprache.T("Sie erhalten diese E-Mail, weil zu diesem Eintrag eine Erinnerung eingestellt ist."))}</p>");
            return (betreff, html.ToString());
        }
        finally { CultureInfo.CurrentUICulture = vorher; }
    }

    public static string? Telefon(Kontakt? k) => k?.Kommunikation.Where(c => c.Kanal is Kanaele.Telefon or Kanaele.Mobil).OrderByDescending(c => c.IstPrimaer).ThenBy(c => c.Id).FirstOrDefault()?.Wert;
    public static string TelLink(string telefon) => new(telefon.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
    public static string Route(string ort) => "https://www.google.com/maps/dir/?api=1&destination=" + Uri.EscapeDataString(ort);
}
