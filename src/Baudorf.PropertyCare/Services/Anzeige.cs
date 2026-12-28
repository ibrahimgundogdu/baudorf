using System.Globalization;

namespace Baudorf.PropertyCare.Services;

/// <summary>Formatierung für die Anzeige: Zeiten werden in UTC gespeichert und in deutscher Ortszeit gezeigt.</summary>
public static class Anzeige
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DateTime Lokal(DateTime t) =>
        TimeZoneInfo.ConvertTimeFromUtc(t.Kind == DateTimeKind.Utc ? t : DateTime.SpecifyKind(t, DateTimeKind.Utc), Berlin);

    private static CultureInfo K => CultureInfo.CurrentCulture;

    public static string Datum(DateTime t) => Lokal(t).ToString(Sprache.IstEn ? "d MMMM yyyy" : "d. MMMM yyyy", K);
    public static string DatumKurz(DateTime t) => Lokal(t).ToString(Sprache.IstEn ? "d MMM yyyy" : "dd.MM.yyyy", K);
    public static string TagMonat(DateTime t) => Lokal(t).Day + (Sprache.IstEn ? " " : ". ") + MonatKurz(t);
    public static string DatumZeit(DateTime t) => TagMonat(t) + ", " + Uhrzeit(t);
    /// <summary>"8 Fotos, 1 Video"</summary>
    public static string Aufnahmen(int fotos, int videos)
    {
        var f = $"{fotos} {(fotos == 1 ? Sprache.T("Foto", "photo") : Sprache.T("Fotos", "photos"))}";
        var v = $"{videos} {(videos == 1 ? Sprache.T("Video", "video") : Sprache.T("Videos", "videos"))}";
        return videos == 0 ? f : fotos == 0 ? v : $"{f}, {v}";
    }

    public static string Monat(DateTime t) => Lokal(t).ToString("MMMM", K);
    public static string MonatKurz(DateTime t) => Lokal(t).ToString("MMM", K).TrimEnd('.');
    public static string Uhrzeit(DateTime t) => Lokal(t).ToString("HH:mm", K);
    public static string Wochentag(DateTime t) => Lokal(t).ToString(Sprache.IstEn ? "dddd, d MMMM" : "dddd, d. MMMM", K);

    public static string Relativ(DateTime t)
    {
        var tage = (DateTime.UtcNow.Date - t.Date).Days;
        return tage switch
        {
            0 => Sprache.T("Heute", "Today"),
            1 => Sprache.T("Gestern", "Yesterday"),
            < 7 and > 1 => Sprache.T($"vor {tage} Tagen", $"{tage} days ago"),
            _ => DatumKurz(t)
        };
    }

    public static string Euro(decimal b) => b.ToString("#,##0.00", Sprache.IstEn ? CultureInfo.GetCultureInfo("en-GB") : CultureInfo.GetCultureInfo("de-DE")) + " €";

    public static string Groesse(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024d:0} KB",
        _ => $"{bytes / 1024d / 1024d:0.0} MB"
    };

    private static string MonatJahr(DateOnly d) => d.ToString("MMM", K).TrimEnd('.') + " " + d.Year;
    public static string? Zuletzt(Data.Anlage a) => a.ZuletztAm is { } d ? MonatJahr(d) : a.Zuletzt;
    public static string? Naechste(Data.Anlage a) => a.NaechsteAm is { } d ? MonatJahr(d) : a.Naechste;

    public static string Intervall(Data.Anlage a) => a.IntervallMonate switch
    {
        null or <= 0 => a.Intervall,
        1 => Sprache.T("monatlich", "monthly"),
        3 => Sprache.T("vierteljährlich", "quarterly"),
        6 => Sprache.T("halbjährlich", "every six months"),
        12 => Sprache.T("jährlich", "yearly"),
        { } m when m % 12 == 0 => Sprache.T($"alle {m / 12} Jahre", $"every {m / 12} years"),
        { } m => Sprache.T($"alle {m} Monate", $"every {m} months"),
    };

    public static string Mandat(Data.Mandat m) => m switch
    {
        Data.Mandat.Presence => "Presence",
        Data.Mandat.Signature => "Signature",
        Data.Mandat.PrivateOffice => "Private Office",
        _ => Sprache.T("Einzelauftrag", "Single assignment")
    };

    public static string Leistung(string slug) => Inhalte.LeistungTitel(slug);
}
