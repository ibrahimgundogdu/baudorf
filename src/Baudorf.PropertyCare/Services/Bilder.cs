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

/// <summary>Ein Bild der Website: eigenes Foto aus dem CRM oder ein mitgeliefertes Bild.</summary>
public sealed record Bild(string Standard, Guid? Foto = null, int Breite = 0)
{
    public static implicit operator Bild(string standard) => new(standard);

    public static Bild Von(string standard, Data.WebFoto? f) => new(standard, f?.Id, f?.Breite ?? 0);

    /// <summary>Foto eines festen Platzes (<see cref="Data.WebFotoPlatz"/>).</summary>
    public static Bild Platz(string schluessel) => Inhalte.Stand.Bilder[schluessel];

    private static string Url(Guid foto, int groesse) => $"/img/foto/{foto:N}/{groesse}.jpg";

    public string Src(int? breite = null)
    {
        if (Foto is not Guid f) return Bilder.Src(Standard, breite);
        var g = Data.WebFoto.Groessen;
        return Url(f, breite is int x ? g.Where(v => v >= x).DefaultIfEmpty(g[^1]).First() : g[^1]);
    }

    public string Srcset() => Foto is Guid f
        ? string.Join(", ", Data.WebFoto.Groessen.Select(g => (g, w: Math.Min(g, Breite))).DistinctBy(x => x.w).Select(x => $"{Url(f, x.g)} {x.w}w"))
        : Bilder.Srcset(Standard);

    /// <summary>Absolute URL (für og:image, JSON-LD).</summary>
    public string Absolut(int breite, string siteUrl) =>
        Src(breite) is var u && u.StartsWith('/') ? siteUrl.TrimEnd('/') + u : u;
}
