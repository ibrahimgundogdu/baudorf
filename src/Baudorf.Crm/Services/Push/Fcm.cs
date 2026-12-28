using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Baudorf.Crm.Services.Push;

/// <summary>Dienstkonto von Firebase. Nur in der Umgebung des Servers (Push__…), nie im Repository.</summary>
public class PushOptionen
{
    public string ProjektId { get; set; } = "";
    public string Konto { get; set; } = "";
    /// <summary>Privater Schlüssel: der Inhalt zwischen BEGIN und END PRIVATE KEY in einer Zeile.</summary>
    public string Schluessel { get; set; } = "";
    public bool Konfiguriert => ProjektId.Length > 0 && Konto.Length > 0 && Schluessel.Length > 0;
}

public enum PushErgebnis { Gesendet, GeraetWeg, Unzustellbar, Spaeter }

/// <summary>Sendet über Firebase Cloud Messaging (HTTP v1). Nur Daten, den Text bildet die App in ihrer Sprache.</summary>
public sealed class Fcm(IOptions<PushOptionen> optionen, ILogger<Fcm> logger) : IDisposable
{
    private readonly HttpClient _netz = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10) }) { Timeout = TimeSpan.FromSeconds(20) };
    private (string Wert, DateTime Bis)? _zugriff;

    public bool Konfiguriert => optionen.Value.Konfiguriert;

    public async Task<PushErgebnis> SendenAsync(string geraet, IReadOnlyDictionary<string, string> daten, bool dringend, TimeSpan gueltig, CancellationToken ct)
    {
        var nachricht = new
        {
            message = new
            {
                token = geraet, data = daten,
                android = new { priority = dringend ? "HIGH" : "NORMAL", ttl = $"{(int)Math.Max(60, gueltig.TotalSeconds)}s" },
            },
        };
        using var anfrage = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{optionen.Value.ProjektId}/messages:send") { Content = JsonContent.Create(nachricht) };
        anfrage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await ZugriffAsync(ct));
        using var antwort = await _netz.SendAsync(anfrage, ct);
        if (antwort.IsSuccessStatusCode) return PushErgebnis.Gesendet;

        var code = Fehlercode(await antwort.Content.ReadAsStringAsync(ct));
        logger.LogWarning("Push abgelehnt: {Status} {Code}", (int)antwort.StatusCode, code);
        if (antwort.StatusCode == HttpStatusCode.Unauthorized) _zugriff = null;
        return code switch
        {
            "UNREGISTERED" or "SENDER_ID_MISMATCH" => PushErgebnis.GeraetWeg,
            "INVALID_ARGUMENT" => PushErgebnis.Unzustellbar,
            _ => PushErgebnis.Spaeter,
        };
    }

    /// <summary>Genauer Code aus den Einzelheiten ("UNREGISTERED"), sonst der allgemeine Status.</summary>
    private static string Fehlercode(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text);
            var fehler = json.RootElement.GetProperty("error");
            if (fehler.TryGetProperty("details", out var liste))
                foreach (var d in liste.EnumerateArray())
                    if (d.TryGetProperty("errorCode", out var c)) return c.GetString() ?? "";
            return fehler.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }

    /// <summary>Zugriffstoken für das Dienstkonto, eine Stunde gültig (RFC 7523). Nur der Versand ruft dies auf, nie gleichzeitig.</summary>
    private async Task<string> ZugriffAsync(CancellationToken ct)
    {
        if (_zugriff is { } z && z.Bis > DateTime.UtcNow) return z.Wert;
        const string ziel = "https://oauth2.googleapis.com/token";
        var o = optionen.Value;
        var jetzt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var inhalt = Teil(new { alg = "RS256", typ = "JWT" }) + "." + Teil(new { iss = o.Konto, scope = "https://www.googleapis.com/auth/firebase.messaging", aud = ziel, iat = jetzt, exp = jetzt + 3600 });
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(o.Schluessel), out _);
        var jwt = inhalt + "." + Url(rsa.SignData(Encoding.ASCII.GetBytes(inhalt), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var antwort = await _netz.PostAsync(ziel, new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = jwt }), ct);
        if (!antwort.IsSuccessStatusCode) throw new HttpRequestException($"Anmeldung bei Firebase abgelehnt ({(int)antwort.StatusCode}).");
        using var json = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync(ct));
        var wert = json.RootElement.GetProperty("access_token").GetString()!;
        _zugriff = (wert, DateTime.UtcNow.AddSeconds(json.RootElement.GetProperty("expires_in").GetInt32() - 300));
        return wert;

        static string Teil(object wert) => Url(JsonSerializer.SerializeToUtf8Bytes(wert));
        static string Url(byte[] daten) => Convert.ToBase64String(daten).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public void Dispose() => _netz.Dispose();
}
