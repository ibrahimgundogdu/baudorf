using Baudorf.Crm.Data;
using Baudorf.Shared.Eingang;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services;

/// <summary>
/// Sendet die Eingangsbestätigung für neue Widerrufe von selbst (§ 356a Abs. 4 BGB: unverzüglich).
/// Der Stand liegt in der Datenbank: nach Neustart oder Mailfehler geht es weiter. Was hier nicht hinausgeht, bleibt für den Knopf im Eingang.
/// </summary>
public class WiderrufBestaetiger(IServiceScopeFactory scopes, ILogger<WiderrufBestaetiger> logger) : BackgroundService
{
    private static readonly TimeSpan Takt = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan NachFehler = TimeSpan.FromMinutes(5);

    // Das Formular ist öffentlich und die E-Mail enthält fremden Text: Grenzen gegen Missbrauch als Mailschleuder.
    private const int ProAdresseUndTag = 3;
    private const int ProStunde = 20;

    private readonly Dictionary<int, DateTime> _pause = [];

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var uhr = new PeriodicTimer(Takt);
        try
        {
            do
            {
                try { await RundeAsync(stop); }
                catch (Exception ex) when (ex is not OperationCanceledException || !stop.IsCancellationRequested)
                {
                    logger.LogError(ex, "Automatische Eingangsbestätigung: Durchlauf fehlgeschlagen.");
                }
            } while (await uhr.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) { }
    }

    private async Task RundeAsync(CancellationToken stop)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        var jetzt = Zeit.Jetzt;
        var (seitGestern, seitStunde, seitDreiTagen) = (jetzt.AddDays(-1), jetzt.AddHours(-1), jetzt.AddDays(-3));

        var offen = await db.Eingaenge.AsNoTracking()
            .Where(e => e.Art == EingangArten.Widerruf && e.BestaetigtAm == null && e.Email != null && e.Status != EingangStatus.Erledigt && e.EmpfangenAm > seitDreiTagen)
            .OrderBy(e => e.Id).Take(50).ToListAsync(stop);
        foreach (var id in _pause.Keys.Except(offen.Select(e => e.Id)).ToList()) _pause.Remove(id);

        foreach (var e in offen)
        {
            if (stop.IsCancellationRequested) return;
            if (_pause.TryGetValue(e.Id, out var bis) && bis > DateTime.UtcNow) continue;

            var gesendet = db.Eingaenge.Where(x => x.Art == EingangArten.Widerruf && x.BestaetigtVon == WiderrufBestaetigung.Automatisch);
            var adresse = e.Email!.ToLowerInvariant();
            if (await gesendet.CountAsync(x => x.BestaetigtAm > seitStunde, stop) >= ProStunde
                || await gesendet.CountAsync(x => x.BestaetigtAm > seitGestern && x.Email!.ToLower() == adresse, stop) >= ProAdresseUndTag)
            {
                logger.LogWarning("Widerruf {Id}: Grenze für automatische Bestätigungen erreicht, bitte im CRM prüfen.", e.Id);
                _pause[e.Id] = DateTime.UtcNow + NachFehler;
                continue;
            }

            var bestaetigung = scope.ServiceProvider.GetRequiredService<WiderrufBestaetigung>();
            if (await bestaetigung.SendenAsync(e, WiderrufBestaetigung.Automatisch) == WiderrufBestaetigung.Ergebnis.Fehlgeschlagen)
                _pause[e.Id] = DateTime.UtcNow + NachFehler;
        }
    }
}
