using System.Net;
using System.Text;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baudorf.Crm.Services.Care;

/// <summary>
/// Erinnert das Team (Email:NotifyTo) an Wartungen und überfällige Schlüssel, höchstens eine E-Mail pro Durchlauf und
/// jeder Eintrag nur einmal pro Datum. An Kunden geht nichts hinaus.
/// </summary>
public class CareErinnerung(IServiceScopeFactory scopes, IOptions<EmailOptions> emailOptions, IOptions<CareOptions> care,
    IWebHostEnvironment env, ILogger<CareErinnerung> logger) : BackgroundService
{
    private const int TageTermin = 7;
    private const int TageAnlage = 30;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(env.IsDevelopment() ? 5 : 60), stop);
            using var uhr = new PeriodicTimer(TimeSpan.FromMinutes(env.IsDevelopment() ? 1 : 30));
            do
            {
                try { if (env.IsDevelopment() || Zeit.Jetzt.Hour is >= 7 and < 20) await RundeAsync(stop); }
                catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested)
                {
                    logger.LogError(e, "Erinnerung an Wartungen fehlgeschlagen.");
                }
            } while (await uhr.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) { }
    }

    private async Task RundeAsync(CancellationToken stop)
    {
        if (!emailOptions.Value.IsConfigured && !env.IsDevelopment()) return;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PcDbContext>();
        var heute = DateOnly.FromDateTime(Zeit.Jetzt);
        var bisTermin = Ortszeit.Utc(heute.AddDays(TageTermin + 1).ToDateTime(default));
        var bisAnlage = heute.AddDays(TageAnlage);

        var termine = (await db.Wartungen.Include(w => w.Objekt).Where(w => w.Objekt.Aktiv && w.Status != WartungsStatus.Erledigt && w.Datum < bisTermin).OrderBy(w => w.Datum).ToListAsync(stop))
            .Where(w => w.ErinnertFuer != Tag(w)).ToList();
        var anlagen = await db.Anlagen.Include(a => a.Objekt).Where(a => a.Objekt.Aktiv && a.NaechsteAm != null && a.NaechsteAm <= bisAnlage
                && (a.ErinnertFuer == null || a.ErinnertFuer != a.NaechsteAm) && !db.Wartungen.Any(w => w.AnlageId == a.Id && w.Status != WartungsStatus.Erledigt))
            .OrderBy(a => a.NaechsteAm).ToListAsync(stop);
        var schluessel = await db.SchluesselSaetze.Include(s => s.Objekt).Where(s => s.Objekt.Aktiv && s.Status == SchluesselStatus.Ausgegeben && s.RueckgabeBis != null
                && s.RueckgabeBis < heute && (s.ErinnertFuer == null || s.ErinnertFuer != s.RueckgabeBis))
            .OrderBy(s => s.RueckgabeBis).ToListAsync(stop);
        if (termine.Count + anlagen.Count + schluessel.Count == 0) return;

        var html = new StringBuilder("<p>Guten Tag,</p><p>das steht bei BAUDORF PROPERTY CARE an:</p>");
        Liste(html, "Wartungstermine", termine.Select(w => (Pfad: $"/care/wartung/termin/{w.Id}",
            Text: $"{(w.Status == WartungsStatus.InPlanung ? $"{Tag(w):MM.yyyy} (in Planung)" : $"{Ortszeit.Lokal(w.Datum):dd.MM.yyyy HH:mm} Uhr")}: {w.Titel}", w.Objekt)));
        Liste(html, "Wartung fällig, noch kein Termin", anlagen.Select(a => ($"/care/wartung/anlage/{a.Id}", $"{a.NaechsteAm:dd.MM.yyyy}: {a.Name}", a.Objekt)));
        Liste(html, "Schlüssel nicht zurückgegeben", schluessel.Select(s => ($"/care/schluessel/{s.Id}", $"{s.Bezeichnung}: {s.Ort}", s.Objekt)));
        html.Append("<p style=\"color:#5C5550\">Jeder Eintrag kommt nur einmal. Bei einem neuen Datum erinnern wir erneut.</p>");

        await scope.ServiceProvider.GetRequiredService<IEmailService>().SendAsync(emailOptions.Value.NotifyTo, "Property Care: Erinnerung an Wartung und Schlüssel",
            html.ToString(), CancellationToken.None, Einladungsdienst.Absender);
        foreach (var w in termine) w.ErinnertFuer = Tag(w);
        foreach (var a in anlagen) a.ErinnertFuer = a.NaechsteAm;
        foreach (var s in schluessel) s.ErinnertFuer = s.RueckgabeBis;
        await db.SaveChangesAsync(CancellationToken.None);
        logger.LogInformation("Erinnerung gesendet: {Termine} Termine, {Anlagen} Anlagen, {Schluessel} Schlüssel.", termine.Count, anlagen.Count, schluessel.Count);
    }

    private static DateOnly Tag(WartungsTermin w) => DateOnly.FromDateTime(Ortszeit.Lokal(w.Datum));

    private void Liste(StringBuilder html, string titel, IEnumerable<(string Pfad, string Text, Objekt Objekt)> zeilen)
    {
        var erste = true;
        foreach (var (pfad, text, objekt) in zeilen)
        {
            if (erste) html.Append($"<p style=\"margin-bottom:4px\"><strong>{titel}</strong></p><ul style=\"margin-top:0\">");
            erste = false;
            html.Append($"<li><a href=\"{WebUtility.HtmlEncode(care.Value.CrmUrl.TrimEnd('/') + pfad)}\">{WebUtility.HtmlEncode(text)}</a>, {WebUtility.HtmlEncode(BerichtService.Name(objekt))}</li>");
        }
        if (!erste) html.Append("</ul>");
    }
}
