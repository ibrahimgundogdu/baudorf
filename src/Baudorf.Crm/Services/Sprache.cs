using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Localization;

namespace Baudorf.Crm.Services;

/// <summary>
/// Deutsch/Englisch für die Bedienoberfläche. Der deutsche Text ist der Schlüssel, ohne Eintrag im
/// Wörterbuch bleibt er stehen. Gesetzt wird nur <see cref="CultureInfo.CurrentUICulture"/>:
/// Zahlen und Datumsfelder bleiben in beiden Sprachen deutsch, damit Eingaben gleich gelesen werden.
/// Gespeicherte Werte (Status, Rollen, Berichtstexte) bleiben deutsch und werden nur für die Anzeige übersetzt.
/// </summary>
public static partial class Sprache
{
    public const string CookieName = "__Host-baudorf-crm-lang";
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");

    public static bool IstEn => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    public static string Code => IstEn ? "en" : "de";

    /// <summary>Für Monats- und Wochentagsnamen.</summary>
    public static CultureInfo Kultur => IstEn ? En : De;

    [return: NotNullIfNotNull(nameof(de))]
    public static string? T(string? de) => de is not null && IstEn && Woerter.TryGetValue(de, out var en) ? en : de;

    /// <summary>Text mit Platzhaltern {0}, {1} …</summary>
    public static string TF(string de, params object?[] werte) => string.Format(De, T(de), werte);

    // --- Änderungsverlauf: gespeichert wird deutsch, z. B. "Deal-Phase geändert · Musterstraße 1"
    [GeneratedRegex(@"^(.+) (hinzugefügt|entfernt)$")] private static partial Regex RolleGeaendert();

    public static string Aktion(string text)
    {
        if (!IstEn) return text;
        var teile = text.Split(" · ", 2);
        var a = teile[0];
        a = !Woerter.ContainsKey(a) && RolleGeaendert().Match(a) is { Success: true } m ? $"{T(m.Groups[1].Value)} {T(m.Groups[2].Value)}" : T(a);
        return teile.Length > 1 ? $"{a} · {teile[1]}" : a;
    }

    /// <summary>Nur Werte aus Auswahllisten übersetzen, nie Namen oder freie Texte.</summary>
    public static string DiffWert(string feld, string wert) =>
        feld is "Phase" or "Status" or "Quelle" or "Anrede" or "Werbeeinwilligung" or "Preis auf Anfrage" ? T(wert) : wert;

    // --- Auswahl: ?lang=de|en setzt das Cookie und leitet auf die Adresse ohne lang zurück
    public static Task Middleware(HttpContext ctx, Func<Task> next)
    {
        var req = ctx.Request;
        // Die App schickt ihre Sprache im Kopf mit und kennt keine Cookies.
        if (req.Path.StartsWithSegments("/api/app"))
        {
            CultureInfo.CurrentCulture = De;
            CultureInfo.CurrentUICulture = req.Headers.AcceptLanguage.ToString().StartsWith("en", StringComparison.OrdinalIgnoreCase) ? En : De;
            return next();
        }
        string? wahl = req.Query["lang"];
        if (wahl is "de" or "en")
        {
            ctx.Response.Cookies.Append(CookieName, wahl, new CookieOptions
            {
                // Technisch notwendig (Spracheinstellung), kein Tracking.
                MaxAge = TimeSpan.FromDays(365), HttpOnly = true, Secure = true,
                SameSite = SameSiteMode.Lax, IsEssential = true, Path = "/",
            });
            if (HttpMethods.IsGet(req.Method))
            {
                ctx.Response.Redirect(Adresse(req, null));
                return Task.CompletedTask;
            }
        }
        else wahl = req.Cookies[CookieName];

        CultureInfo.CurrentCulture = De;
        CultureInfo.CurrentUICulture = wahl == "en" ? En : De;
        return next();
    }

    public static string Umschalten(HttpRequest req, string lang) => Adresse(req, lang);

    private static string Adresse(HttpRequest req, string? lang)
    {
        var q = QueryHelpers.ParseQuery(req.QueryString.Value)
            .Where(p => p.Key != "lang")
            .SelectMany(p => p.Value.Select(v => new KeyValuePair<string, string?>(p.Key, v)));
        if (lang is not null) q = q.Append(new("lang", lang));
        // Genau ein führender Schrägstrich: "//fremde-adresse" darf keine Weiterleitung nach außen werden.
        return "/" + (req.PathBase + req.Path).ToUriComponent().TrimStart('/') + QueryString.Create(q);
    }
}

/// <summary>Meldungen aus [Required(ErrorMessage = "…")] usw. in der gewählten Sprache.</summary>
public sealed class SpracheLocalizer : IStringLocalizer
{
    public LocalizedString this[string name] => new(name, Sprache.T(name));
    public LocalizedString this[string name, params object[] arguments] => new(name, Sprache.TF(name, arguments));
    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
}
