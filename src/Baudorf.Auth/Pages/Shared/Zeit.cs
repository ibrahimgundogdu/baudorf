using System.Globalization;

namespace Baudorf.Auth.Pages.Shared;

/// <summary>Zeitangaben in deutscher Ortszeit ("vor 2 Stunden", "22.12.2026").</summary>
public static class Zeit
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DateTimeOffset Lokal(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, Berlin);

    public static string Datum(DateTimeOffset t) => Lokal(t).ToString("dd.MM.yyyy", De);

    public static string DatumZeit(DateTimeOffset t) => Lokal(t).ToString("dd.MM.yyyy, HH:mm", De);

    public static string Relativ(DateTimeOffset t)
    {
        var d = DateTimeOffset.UtcNow - t;
        if (d < TimeSpan.FromMinutes(5)) return "gerade aktiv";
        if (d < TimeSpan.FromHours(1)) return $"vor {(int)d.TotalMinutes} Minuten";
        if (d < TimeSpan.FromHours(2)) return "vor 1 Stunde";
        if (d < TimeSpan.FromDays(1)) return $"vor {(int)d.TotalHours} Stunden";
        if (d < TimeSpan.FromDays(2)) return "gestern";
        if (d < TimeSpan.FromDays(14)) return $"vor {(int)d.TotalDays} Tagen";
        return "am " + Datum(t);
    }
}
