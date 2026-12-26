using Baudorf.Web.Data;
using Baudorf.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services.Web;

/// <summary>Regeln für Weiterleitungen: alte Adresse auf baudorf.de → neue Adresse.</summary>
public static class WebWeiterleitung
{
    // Bei diesen Pfaden prüft die Website keine Weiterleitungen (SeoRedirectMiddleware).
    private static readonly string[] Ausgenommen = ["/css", "/js", "/lib", "/img", "/uploads", "/favicon", "/admin", "/identity", "/fehler", "/_"];
    private static readonly string[] FesteSeiten =
        ["/", "/home", "/home/index", "/immobilien", "/immobilien/index", "/leistungen", "/aktuelles", "/kontakt", "/kontakt/index", "/widerruf", "/whatsapp/chat",
         "/legal/impressum", "/legal/agb", "/legal/datenschutz", "/robots.txt", "/sitemap.xml"];

    /// <summary>Eingabe oder kopierte Browseradresse als gespeicherter Pfad. null = nicht verwendbar.</summary>
    public static string? Von(string? eingabe, string baseUrl)
    {
        var s = OhneEigenenHost(eingabe, baseUrl);
        if (s is null || s.Contains("://") || s.Contains('\\') || s.Any(char.IsControl)) return null;
        s = s.Split('#')[0];
        var frage = s.IndexOf('?');
        // Die Website vergleicht mit dem entschlüsselten Pfad ("/über-uns"), die Abfrage bleibt, wie sie ist.
        var pfad = Uri.UnescapeDataString(frage < 0 ? s : s[..frage]);
        return WebPfad.Normalisieren(pfad + (frage < 0 ? "" : s[frage..]));
    }

    /// <summary>Ziel als sichere Adresse in ASCII (sie steht im Location-Header). null = nicht verwendbar.</summary>
    public static string? Ziel(string? eingabe, string baseUrl)
    {
        var s = OhneEigenenHost(eingabe, baseUrl);
        if (s is null || !WebStartseite.IstLink(s)) return null;
        if (s.StartsWith('/'))
            return Uri.TryCreate("https://ziel.invalid" + s, UriKind.Absolute, out var r) && r.Host == "ziel.invalid" ? r.PathAndQuery + r.Fragment : null;
        return s.StartsWith("https://") && Uri.TryCreate(s, UriKind.Absolute, out var a) && a.Host.Contains('.') && a.UserInfo.Length == 0 && a.AbsoluteUri.All(char.IsAscii) ? a.AbsoluteUri : null;
    }

    private static string? OhneEigenenHost(string? eingabe, string baseUrl)
    {
        var s = eingabe?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        var host = new Uri(baseUrl).Authority;
        foreach (var anfang in new[] { baseUrl, "http://" + host, "https://www." + host, "http://www." + host, "www." + host, host })
            if (s.StartsWith(anfang, StringComparison.OrdinalIgnoreCase) && (s.Length == anfang.Length || s[anfang.Length] is '/' or '?' or '#'))
                return s.Length == anfang.Length ? "/" : s[anfang.Length] == '/' ? s[anfang.Length..] : "/" + s[anfang.Length..];
        return s;
    }

    public static bool OhneWirkung(string von) => Ausgenommen.Any(p => von.StartsWith(p, StringComparison.Ordinal));

    /// <summary>Unter dieser Adresse gibt es eine Seite: eine Weiterleitung würde sie unerreichbar machen.</summary>
    public static async Task<bool> GibtEsAsync(this ApplicationDbContext db, string von)
    {
        if (FesteSeiten.Contains(von)) return true;
        var pfad = von.Split('?')[0];
        if (Teil(pfad, "/immobilien/details/") is { } o) return await db.Properties.AnyAsync(p => p.IstVeroeffentlicht && p.Slug.ToLower() == o);
        if (Teil(pfad, "/leistungen/") is { } l) return await db.Leistungen.AnyAsync(x => x.IstVeroeffentlicht && x.Slug.ToLower() == l);
        if (Teil(pfad, "/aktuelles/") is { } b) return await db.BlogPosts.AnyAsync(x => x.IstVeroeffentlicht && x.Slug.ToLower() == b);
        return false;
    }

    private static string? Teil(string pfad, string anfang) => pfad.StartsWith(anfang, StringComparison.Ordinal) && pfad.Length > anfang.Length ? pfad[anfang.Length..] : null;

    /// <summary>Führt das Ziel, auch über andere aktive Weiterleitungen, wieder zur alten Adresse zurück?</summary>
    public static bool IstSchleife(string von, string ziel, IReadOnlyDictionary<string, string> andere)
    {
        var gesehen = new HashSet<string>();
        while (ziel.StartsWith('/'))
        {
            var p = WebPfad.Normalisieren(Uri.UnescapeDataString(ziel.Split('#')[0]));
            var ohne = p.Split('?')[0];
            if (p == von || ohne == von) return true;
            if (!gesehen.Add(p)) return true;
            if (!andere.TryGetValue(p, out var weiter) && !andere.TryGetValue(ohne, out weiter)) return false;
            ziel = weiter;
        }
        return false;
    }
}

/// <summary>Die Angaben aus SiteSettings, die im CRM gepflegt werden. Alle anderen Schlüssel (seed.*, design.*) bleiben unberührt.</summary>
public static class WebAngaben
{
    public const string Firma = "contact.company", Strasse = "contact.street", Ort = "contact.city", OrtKurz = "contact.cityShort",
        Telefon = "contact.phone", Email = "contact.email", Zeiten = "contact.hours", Slogan = "brand.slogan", Footer = "footer.intro",
        CookieTitel = "cookie.title", CookieText = "cookie.text", CookieVersion = "cookie.version",
        WhatsAppAn = "whatsapp.enabled", WhatsAppNummer = "whatsapp.number", WhatsAppText = "whatsapp.message";

    public static readonly string[] Alle =
        [Firma, Strasse, Ort, OrtKurz, Telefon, Email, Zeiten, Slogan, Footer, CookieTitel, CookieText, WhatsAppAn, WhatsAppNummer, WhatsAppText];

    /// <summary>
    /// WhatsApp braucht die Nummer mit Landesvorwahl, ohne "+" und ohne die Null danach: "0177 838…", "+49 (0)177 838…"
    /// und "490177838…" werden zu "49177838…". Leer = keine gültige Nummer.
    /// </summary>
    public static string WhatsApp(string? eingabe)
    {
        var plus = eingabe?.TrimStart().StartsWith('+') == true;
        var z = new string((eingabe ?? "").Where(char.IsAsciiDigit).ToArray());
        if (z.StartsWith("00")) z = z[2..];
        else if (!plus && z.StartsWith('0')) z = "49" + z[1..];
        if (z.StartsWith("490")) z = "49" + z[3..];
        return z.Length is >= 8 and <= 15 && z[0] != '0' ? z : "";
    }
}
