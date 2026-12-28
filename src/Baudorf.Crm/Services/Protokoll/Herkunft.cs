using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Baudorf.Crm.Data;

namespace Baudorf.Crm.Services.Protokollierung;

/// <summary>Wer gerade handelt und von wo: Person, Weg (Browser, App, Website, Automatik), Gerät und IP.</summary>
public sealed partial record Herkunft(string Benutzer, string? BenutzerId, string Quelle, string? Geraet, string? Ip)
{
    public const string Browser = "CRM im Browser";
    public const string App = "Android App";
    public const string Website = "Formular der Website";
    public const string Automatik = "Automatisch";

    public static Herkunft Aus(HttpContext? ctx)
    {
        if (ctx is null) return new("System", null, Automatik, null, null);
        // Formulare kommen von einer Website, nicht von einer Person: weder Name noch Gerät noch IP der Absender.
        if (ctx.Request.Path.StartsWithSegments("/api/eingang")) return new(EingangService.Verfasser, null, Website, null, null);

        var agent = ctx.Request.Headers.UserAgent.ToString();
        var app = ctx.Request.Path.StartsWithSegments("/api/app");
        return new(ctx.User.Anzeigename(), ctx.User.FindFirstValue("sub"), app ? App : Browser,
            app ? AppGeraet(agent) : BrowserGeraet(agent), Adresse(ctx.Connection.RemoteIpAddress));
    }

    private static string? Adresse(IPAddress? ip) => ip is null ? null : (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();

    [GeneratedRegex(@"^BaudorfCRM/([\w.\-]{1,20})(?: \(([^)]{1,80})\))?")] private static partial Regex AppKennung();

    // "BaudorfCRM/1.2.0 (SM-S938B, Android 16)", ältere Versionen ohne Klammer
    private static string? AppGeraet(string agent) => AppKennung().Match(agent) is { Success: true } m
        ? "Version " + m.Groups[1].Value + (m.Groups[2].Success ? ", " + m.Groups[2].Value : "") : null;

    public static string? BrowserGeraet(string agent)
    {
        if (agent.Length == 0) return null;
        bool Hat(string s) => agent.Contains(s, StringComparison.Ordinal);
        var browser = Hat("Edg") ? "Edge" : Hat("OPR/") ? "Opera" : Hat("SamsungBrowser") ? "Samsung Internet" : Hat("Firefox/") || Hat("FxiOS") ? "Firefox"
            : Hat("Chrome/") || Hat("CriOS") ? "Chrome" : Hat("Safari/") ? "Safari" : null;
        var system = Hat("Android") ? "Android" : Hat("iPhone") ? "iPhone" : Hat("iPad") ? "iPad" : Hat("Windows") ? "Windows" : Hat("Mac OS X") ? "macOS" : Hat("Linux") ? "Linux" : null;
        return browser is null && system is null ? null : string.Join(", ", new[] { browser, system }.Where(x => x is not null));
    }
}
