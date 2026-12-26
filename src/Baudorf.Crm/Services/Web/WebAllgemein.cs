using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Baudorf.Crm.Services.Care;
using Baudorf.Web.Models;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;
using Ganss.Xss;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Services.Web;

/// <summary>Arbeitsbereich baudorf.de. Aktiv, sobald WEB_DB_CONNECTION gesetzt ist.</summary>
public sealed record WebStatus(bool Aktiv, string BaseUrl, string? MedienUrl)
{
    /// <summary>Bildadresse der Website für die Anzeige im CRM ("/img/…" und "/uploads/…" liegen auf baudorf.de).</summary>
    public string Bild(string url) => url.StartsWith('/') ? BaseUrl + url : url;

    public string Seite(Property p) => $"{BaseUrl}/Immobilien/Details/{Uri.EscapeDataString(p.Slug)}";

    public string Seite(Leistung l) => $"{BaseUrl}/Leistungen/{Uri.EscapeDataString(l.Slug)}";

    public string Seite(BlogPost b) => $"{BaseUrl}/Aktuelles/{Uri.EscapeDataString(b.Slug)}";

    /// <summary>Feste Adressen der Rechtstexte (Views/Legal der Website).</summary>
    public string Seite(LegalPage l) => $"{BaseUrl}/Legal/{Uri.EscapeDataString(l.Slug.Length == 0 ? "" : char.ToUpperInvariant(l.Slug[0]) + l.Slug[1..])}";

    /// <summary>Herkunft der Bilder für die Content-Security-Policy.</summary>
    public IEnumerable<string> BildQuellen =>
        !Aktiv ? [] : new[] { BaseUrl, MedienUrl }.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => new Uri(u!).GetLeftPart(UriPartial.Authority)).Distinct();
}

public static class WebBenutzer
{
    /// <summary>Inhalte der Website ändern: nur Admins mit zweitem Faktor.</summary>
    public static bool DarfWeb(this ClaimsPrincipal u) => u.IsInRole(CrmRollen.Admin) && u.HasClaim("amr", "mfa");
}

public static class WebFmt
{
    public static readonly PropertyStatus[] Status =
        [PropertyStatus.Verfuegbar, PropertyStatus.OffMarket, PropertyStatus.Vorankuendigung, PropertyStatus.Reserviert, PropertyStatus.Verkauft];

    public static string Name(PropertyStatus s) => s switch
    {
        PropertyStatus.OffMarket => "Off-Market",
        PropertyStatus.Verfuegbar => T("Verfügbar"),
        PropertyStatus.Reserviert => T("Reserviert"),
        PropertyStatus.Verkauft => T("Verkauft"),
        _ => T("Vorankündigung"),
    };

    public static string Ton(PropertyStatus s) => s switch
    {
        PropertyStatus.Verfuegbar => "green",
        PropertyStatus.Reserviert => "amber",
        PropertyStatus.Verkauft => "gray",
        PropertyStatus.Vorankuendigung => "blue",
        _ => "violet",
    };

    public static string Preis(decimal? p) => p is null ? T("auf Anfrage") : p.Value.ToString(p == Math.Truncate(p.Value) ? "#,##0" : "#,##0.00", Fmt.De) + " €";

    /// <summary>Wert für ein Eingabefeld, deutsche Schreibweise.</summary>
    public static string? Feld(decimal? v) => v?.ToString("#,##0.######", Fmt.De);
    public static string? Feld(double? v) => v is null ? null : Feld((decimal)v.Value);
    public static string? Koordinate(double? v) => v?.ToString("0.##########", Fmt.De);

    /// <summary>"51,334" und "51.334" sind hier dasselbe, einen Tausenderpunkt gibt es bei Koordinaten nicht.</summary>
    public static double? Koordinate(string? s) =>
        double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var d) ? d : null;

    public static decimal? Zahl(string? s) => CareFmt.Zahl(s?.Replace("m²", "").Replace("%", ""));

    public static string? Titelbild(Property p) =>
        (p.Medien.Where(m => m.Typ == MediaType.Image).OrderByDescending(m => m.IstCover).ThenBy(m => m.Reihenfolge).FirstOrDefault())?.Url;
}

/// <summary>Fingerabdruck des gespeicherten Inhalts, für Tabellen ohne Änderungsdatum: erkennt Änderungen an anderer Stelle.</summary>
public static class WebStand
{
    public static string Von(params object?[] werte) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(werte))))[..16];
}

public static class WebListe
{
    /// <summary>Verschiebt einen Eintrag um einen Platz und nummeriert neu ab 1. false = schon am Rand oder nicht dabei.</summary>
    public static bool Verschieben<T>(List<T> alle, Predicate<T> welcher, bool hoch, Action<T, int> platz)
    {
        var i = alle.FindIndex(welcher);
        var j = hoch ? i - 1 : i + 1;
        if (i < 0 || j < 0 || j >= alle.Count) return false;
        (alle[i], alle[j]) = (alle[j], alle[i]);
        for (var n = 0; n < alle.Count; n++) platz(alle[n], n + 1);
        return true;
    }

    /// <summary>Freie Seitenadresse, bei Bedarf mit "-2", "-3" …</summary>
    public static async Task<string> FreierSlugAsync(string aus, string ersatz, Func<string, Task<bool>> belegt)
    {
        var basis = SlugHelper.Generate(aus) is { Length: > 0 } s ? s : ersatz;
        var slug = basis;
        for (var i = 2; await belegt(slug); i++) slug = $"{basis}-{i}";
        return slug;
    }
}

/// <summary>Beschreibungen erscheinen als HTML auf der öffentlichen Website: nur die Formate des Editors bleiben übrig.</summary>
public static class WebHtml
{
    private static readonly HtmlSanitizer Filter = Erstellen();

    private static HtmlSanitizer Erstellen()
    {
        return new HtmlSanitizer(new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "p", "br", "strong", "b", "em", "i", "u", "s", "a", "ol", "ul", "li", "h2", "h3", "h4", "blockquote", "span", "img" },
            AllowedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href", "target", "rel", "src", "alt", "class", "data-list", "contenteditable" },
            AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "https", "http", "mailto", "tel" },
            UriAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href", "src" },
            AllowedClasses = new HashSet<string>(StringComparer.Ordinal) { "ql-ui", "ql-indent-1", "ql-indent-2", "ql-indent-3", "ql-align-center", "ql-align-right", "ql-align-justify" },
        });
    }

    /// <summary>Gleicher Text, unabhängig von der Schreibweise der Zeilenenden (Browser schicken immer CRLF).</summary>
    public static bool Gleich(string? a, string? b) => (a ?? "").Replace("\r\n", "\n").Trim() == (b ?? "").Replace("\r\n", "\n").Trim();

    /// <summary>Älterer Text ohne Formatierung als Absätze, so wie ihn die Website anzeigt.</summary>
    public static string? AlsHtml(string? text) => string.IsNullOrWhiteSpace(text) || text.Contains('<') ? text
        : string.Concat(text.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(a => $"<p>{a.Trim().Replace("&", "&amp;").Replace(">", "&gt;")}</p>"));

    public static string? Saeubern(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        lock (Filter) html = Filter.Sanitize(html).Trim();
        return html is "" or "<p><br></p>" ? null : html;
    }
}
