using System.Globalization;

namespace Baudorf.PropertyCare.Services;

/// <summary>Zweisprachiger Text. Deutsch ist führend, Englisch die Übersetzung.</summary>
public readonly record struct Txt(string De, string En)
{
    public override string ToString() => Sprache.IstEn ? En : De;
    public static implicit operator string(Txt t) => t.ToString();

    /// <summary>Ohne Übersetzung gilt auch auf der englischen Seite der deutsche Text.</summary>
    public static Txt Von(string? de, string? en) => new(de ?? "", string.IsNullOrWhiteSpace(en) ? de ?? "" : en);

    /// <summary>Liste aus zwei Feldern, ein Eintrag je Zeile. Fehlt die englische Zeile, gilt die deutsche.</summary>
    public static Txt[] Zeilen(string? de, string? en)
    {
        var e = (en ?? "").Replace("\r", "").Split('\n');
        return (de ?? "").Replace("\r", "").Split('\n').Select((z, i) => Von(z.Trim(), i < e.Length ? e[i].Trim() : null)).Where(t => t.De != "").ToArray();
    }
}

/// <summary>
/// Sprachwahl über das URL-Präfix: "/en/..." ist Englisch, alles andere Deutsch.
/// Die Middleware schneidet "/en" ab und setzt es als PathBase, dadurch erzeugen
/// alle Links (~/, Url.Action, Tag-Helper) automatisch englische URLs.
/// Ausgenommen sind Kundenbereich, Verwaltung und Anmeldung (OIDC-Redirect-URIs sind fest registriert);
/// dort gilt die zuletzt gewählte Sprache aus dem Cookie.
/// </summary>
public static class Sprache
{
    public const string CookieName = "pc-lang";
    public static readonly CultureInfo De = new("de-DE");
    public static readonly CultureInfo En = new("en-GB");

    public static bool IstEn => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    public static string Code => IstEn ? "en" : "de";

    public static string T(string de, string en) => IstEn ? en : de;

    private static readonly string[] OhnePraefix = ["/kundenbereich", "/verwaltung", "/konto", "/signin-oidc", "/signout-oidc", "/signout-callback-oidc", "/healthz", "/dateien"];

    public static bool IstFesterPfad(PathString p) => OhnePraefix.Any(x => p.StartsWithSegments(x));

    public static IApplicationBuilder UseSprache(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var path = ctx.Request.Path;
        CultureInfo kultur;
        if (path.StartsWithSegments("/en", out var rest))
        {
            ctx.Request.PathBase = ctx.Request.PathBase.Add("/en");
            ctx.Request.Path = rest.HasValue ? rest : "/";
            kultur = En;
            ctx.Response.Cookies.Append(CookieName, "en", Cookie());
        }
        else
        {
            var fest = IstFesterPfad(path);
            kultur = fest && ctx.Request.Cookies[CookieName] == "en" ? En : De;
            if (!fest && !path.StartsWithSegments("/css") && !path.StartsWithSegments("/js") && !path.StartsWithSegments("/img")
                && ctx.Request.Cookies[CookieName] == "en")
                ctx.Response.Cookies.Append(CookieName, "de", Cookie());
        }
        CultureInfo.CurrentCulture = kultur;
        CultureInfo.CurrentUICulture = kultur;
        await next();
    });

    // Funktionales Cookie (Sprachwahl), keine Einwilligung nötig.
    internal static CookieOptions Cookie() => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, IsEssential = true,
        MaxAge = TimeSpan.FromDays(180), Path = "/"
    };

    /// <summary>Gleiche Seite in der anderen Sprache.</summary>
    public static string Umschalten(HttpRequest req, bool zuEn)
    {
        var p = req.Path.Value ?? "/";
        var q = req.QueryString.Value ?? "";
        if (IstFesterPfad(req.Path)) // Kundenbereich: gleicher Pfad, Sprache per Cookie
            return $"/konto/sprache/{(zuEn ? "en" : "de")}?r={Uri.EscapeDataString(p + q)}";
        return (zuEn ? "/en" + (p == "/" ? "" : p) : p) + q;
    }
}
