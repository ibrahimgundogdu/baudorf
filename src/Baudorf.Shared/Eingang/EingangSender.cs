using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Baudorf.Shared.Eingang;

/// <summary>Abschnitt "CrmEingang". Anmeldung mit den vorhandenen Baudorf-ID-Zugangsdaten der Website.</summary>
public class EingangOptions
{
    public const string SectionName = "CrmEingang";
    public const string Scope = "crm.eingang";

    /// <summary>Adresse des CRM. Leer: Formulare werden nur vorgemerkt, E-Mails enthalten keinen Link.</summary>
    public string? Url { get; set; }

    internal string Authority { get; set; } = "";
    internal string ClientId { get; set; } = "";
    internal string? ClientSecret { get; set; }

    public bool Aktiv => !string.IsNullOrWhiteSpace(Url);

    /// <summary>Absatz mit Knopf für die Benachrichtigung. Funktioniert schon vor der Übergabe, der Schlüssel steht fest.</summary>
    public string MailKnopf(Guid schluessel) => MailKnopf($"/eingang/{schluessel}");

    /// <summary>Adresse einer Seite im CRM oder null, wenn kein CRM eingerichtet ist.</summary>
    public string? Seite(string pfad) => Aktiv ? Url!.TrimEnd('/') + pfad : null;

    public string MailKnopf(string pfad) => !Aktiv ? "" :
        $"""<p><a href="{WebUtility.HtmlEncode(Seite(pfad))}" style="display:inline-block;padding:12px 22px;border-radius:8px;background:#181614;color:#FDFCFA;text-decoration:none">Im CRM öffnen</a></p>""";
}

public static class EingangSenderExtensions
{
    public static IServiceCollection AddEingangSender<TDb>(this IServiceCollection services, IConfiguration config) where TDb : DbContext
    {
        services.Configure<EingangOptions>(o =>
        {
            o.Url = config[$"{EingangOptions.SectionName}:Url"];
            o.Authority = config["BaudorfId:Authority"] ?? "https://auth.baudorf.de";
            o.ClientId = config["BaudorfId:ClientId"] ?? "";
            o.ClientSecret = config["BaudorfId:ClientSecret"];
        });
        services.AddHttpClient(EingangOptions.SectionName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHostedService<EingangSender<TDb>>();
        return services;
    }
}

/// <summary>Sendet vorgemerkte Formulare ans CRM und wiederholt bei Fehlern mit wachsendem Abstand (bis 1 Stunde).</summary>
public class EingangSender<TDb>(
    IServiceScopeFactory scopes, IHttpClientFactory http, IOptions<EingangOptions> options,
    ILogger<EingangSender<TDb>> logger) : BackgroundService where TDb : DbContext
{
    private static readonly TimeSpan Takt = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Aufbewahrung = TimeSpan.FromDays(30);

    private string? _token;
    private DateTime _tokenBis;
    private DateTime _naechstesAufraeumen;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var o = options.Value;
        if (!o.Aktiv || string.IsNullOrWhiteSpace(o.ClientSecret))
        {
            logger.LogWarning("Übergabe ans CRM ist aus (CrmEingang:Url oder BaudorfId:ClientSecret fehlt). Formulare bleiben vorgemerkt.");
            return;
        }

        using var uhr = new PeriodicTimer(Takt);
        try
        {
            do
            {
                try { await RundeAsync(o, stop); }
                catch (Exception ex) when (ex is not OperationCanceledException || !stop.IsCancellationRequested)
                {
                    logger.LogError(ex, "Übergabe ans CRM: Durchlauf fehlgeschlagen.");
                }
            } while (await uhr.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) { /* Anwendung wird beendet */ }
    }

    private async Task RundeAsync(EingangOptions o, CancellationToken stop)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TDb>();
        var ausgang = db.Set<EingangAusgang>();
        var jetzt = DateTime.UtcNow;

        if (jetzt >= _naechstesAufraeumen)
        {
            var grenze = jetzt - Aufbewahrung;
            await ausgang.Where(x => x.GesendetAm != null && x.GesendetAm < grenze).ExecuteDeleteAsync(stop);
            _naechstesAufraeumen = jetzt.AddHours(6);
        }

        var faellig = await ausgang.Where(x => x.GesendetAm == null && x.NaechsterVersuchAm <= jetzt)
            .OrderBy(x => x.ErstelltAm).Take(20).ToListAsync(stop);
        foreach (var x in faellig)
        {
            var fehler = await SendenAsync(o, x, stop);
            x.Versuche++;
            if (fehler is null)
            {
                x.GesendetAm = DateTime.UtcNow;
                x.Nutzlast = "";
                x.LetzterFehler = null;
            }
            else
            {
                x.LetzterFehler = fehler.Length > 300 ? fehler[..300] : fehler;
                x.NaechsterVersuchAm = DateTime.UtcNow + Abstand(x.Versuche);
                logger.LogWarning("Formular {Schluessel} ({Art}) noch nicht im CRM, Versuch {Versuche}: {Fehler}",
                    x.Schluessel, x.Art, x.Versuche, fehler);
            }
            await db.SaveChangesAsync(stop);
        }
    }

    /// <summary>20 s, 40 s, 80 s … höchstens 1 Stunde.</summary>
    public static TimeSpan Abstand(int versuche) =>
        TimeSpan.FromSeconds(Math.Min(3600, 10 * Math.Pow(2, Math.Min(versuche, 12))));

    private async Task<string?> SendenAsync(EingangOptions o, EingangAusgang x, CancellationToken stop)
    {
        try
        {
            var client = http.CreateClient(EingangOptions.SectionName);
            using var req = new HttpRequestMessage(HttpMethod.Post, o.Url!.TrimEnd('/') + "/api/eingang")
            {
                Content = new StringContent(x.Nutzlast, Encoding.UTF8, "application/json"),
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(client, o, stop));
            using var res = await client.SendAsync(req, stop);
            if (res.IsSuccessStatusCode) return null;
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) _token = null;
            return $"CRM antwortet {(int)res.StatusCode}";
        }
        catch (Exception ex) when (!stop.IsCancellationRequested)
        {
            return ex.Message;
        }
    }

    private async Task<string> TokenAsync(HttpClient client, EingangOptions o, CancellationToken stop)
    {
        if (_token is not null && DateTime.UtcNow < _tokenBis) return _token;
        using var res = await client.PostAsync(o.Authority.TrimEnd('/') + "/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = o.ClientId,
            ["client_secret"] = o.ClientSecret!,
            ["scope"] = EingangOptions.Scope,
        }), stop);
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"Baudorf ID antwortet {(int)res.StatusCode}");
        var json = await res.Content.ReadFromJsonAsync<JsonElement>(stop);
        _token = json.GetProperty("access_token").GetString()!;
        _tokenBis = DateTime.UtcNow.AddSeconds(json.GetProperty("expires_in").GetInt32() - 60);
        return _token;
    }
}
