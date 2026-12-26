namespace Baudorf.PropertyCare.Services;

/// <summary>Responsive Bildquellen (WebP in festen Breiten unter /img).</summary>
public static class Bilder
{
    /// <summary>Basis-URL der öffentlichen Bilder: Produktion R2 (Site:MedienUrl, z. B. https://medien.baudorf-propertycare.de), sonst "/img".</summary>
    public static string Basis { get; set; } = "/img";

    public static string Url(string datei) => $"{Basis}/{datei}";

    /// <summary>Absolute URL (für og:image, JSON-LD).</summary>
    public static string Absolut(string datei, string siteUrl) =>
        Basis.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? Url(datei) : siteUrl.TrimEnd('/') + Url(datei);

    private static readonly Dictionary<string, int[]> Breiten = new()
    {
        ["hero"] = [800, 1200, 1672],
        ["interior"] = [640, 1000, 1536],
        ["neubau"] = [640, 1000, 1536],
        ["andrea"] = [500, 900],
        ["detail1"] = [360, 700],
        ["detail2"] = [360, 700],
        ["detail3"] = [360, 700],
    };

    public static string Src(string name, int? breite = null)
    {
        var b = Breiten[name];
        var w = breite is int x ? b.Where(v => v >= x).DefaultIfEmpty(b[^1]).First() : b[^1];
        return Url($"{name}-{w}.webp");
    }

    public static string Srcset(string name) => string.Join(", ", Breiten[name].Select(w => $"{Url($"{name}-{w}.webp")} {w}w"));
}
