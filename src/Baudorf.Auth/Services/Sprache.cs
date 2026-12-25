using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;

namespace Baudorf.Auth.Services;

/// <summary>
/// Zweisprachigkeit (Deutsch/Englisch) für Baudorf ID. Die Sprache gilt pro Anfrage über
/// <see cref="CultureInfo.CurrentUICulture"/> und wirkt damit auch in PageModels und E-Mails.
/// Reihenfolge: ?lang=de|en (Umschalter) → ui_locales der Anwendung (nur an /connect/authorize)
/// → Cookie → Browser-Sprache (deutsch → DE, sonst EN).
/// </summary>
public static class Sprache
{
    public const string CookieName = "bd_lang";
    public static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    public static readonly CultureInfo EnGb = CultureInfo.GetCultureInfo("en-GB");

    public static bool IstEn => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    public static string Code => IstEn ? "en" : "de";
    public static CultureInfo Kultur => IstEn ? EnGb : De;

    /// <summary>Text in der aktuellen Sprache.</summary>
    public static string T(string de, string en) => IstEn ? en : de;

    // Validierungsmeldungen stehen als Konstanten in Attributen (deutsch) und werden hier übersetzt.
    private static readonly Dictionary<string, string> Meldungen = new()
    {
        ["Bitte geben Sie Ihre E-Mail-Adresse ein."] = "Please enter your email address.",
        ["Bitte geben Sie eine E-Mail-Adresse ein."] = "Please enter an email address.",
        ["Bitte geben Sie eine gültige E-Mail-Adresse ein."] = "Please enter a valid email address.",
        ["Bitte geben Sie Ihren Vornamen ein."] = "Please enter your first name.",
        ["Bitte geben Sie Ihren Nachnamen ein."] = "Please enter your last name.",
        ["Bitte stimmen Sie der Datenschutzerklärung zu."] = "Please accept the privacy policy.",
    };

    /// <summary>Validierungsmeldung (deutscher Schlüssel) in der aktuellen Sprache.</summary>
    public static string? Meldung(string? de) =>
        de is not null && IstEn && Meldungen.TryGetValue(de, out var en) ? en : de;

    private static string? Normieren(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var c = v.Trim().ToLowerInvariant();
        return c.StartsWith("en") ? "en" : c.StartsWith("de") ? "de" : null;
    }

    public static async Task Middleware(HttpContext ctx, Func<Task> next)
    {
        var req = ctx.Request;
        string? wahl = Normieren(req.Query["lang"]);
        var gemerkt = wahl is not null;

        // Die Anwendung (z. B. Property Care) übergibt die Sprache des Kunden beim Start der Anmeldung.
        if (wahl is null && req.Path.StartsWithSegments("/connect/authorize"))
        {
            string? ui = req.Query["ui_locales"];
            if (string.IsNullOrEmpty(ui) && req.HasFormContentType)
                ui = (await req.ReadFormAsync()).TryGetValue("ui_locales", out var f) ? f.ToString() : null;
            wahl = ui?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Normieren).FirstOrDefault(x => x is not null);
            gemerkt = wahl is not null;
        }

        wahl ??= Normieren(req.Cookies[CookieName]);
        wahl ??= req.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(x => x.Quality ?? 1)
            .Select(x => x.Value.Value?.ToLowerInvariant())
            .FirstOrDefault(x => !string.IsNullOrEmpty(x) && x != "*") is { } bl
                ? (bl.StartsWith("de") ? "de" : "en")
                : "de";

        if (gemerkt)
            ctx.Response.Cookies.Append(CookieName, wahl, new CookieOptions
            {
                // Technisch notwendig (Spracheinstellung), kein Tracking.
                MaxAge = TimeSpan.FromDays(365), HttpOnly = true, Secure = true,
                SameSite = SameSiteMode.Lax, IsEssential = true, Path = "/",
            });

        var kultur = wahl == "en" ? EnGb : De;
        CultureInfo.CurrentCulture = kultur;
        CultureInfo.CurrentUICulture = kultur;
        await next();
    }

    /// <summary>Aktuelle URL mit ?lang=xx (für den Umschalter), andere Parameter bleiben erhalten.</summary>
    public static string Umschalten(HttpRequest req, string lang)
    {
        var q = QueryHelpers.ParseQuery(req.QueryString.Value)
            .Where(p => p.Key != "lang")
            .SelectMany(p => p.Value.Select(v => new KeyValuePair<string, string?>(p.Key, v)))
            .Append(new KeyValuePair<string, string?>("lang", lang));
        return req.PathBase + req.Path + QueryString.Create(q);
    }
}
