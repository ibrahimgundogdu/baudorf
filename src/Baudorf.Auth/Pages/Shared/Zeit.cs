using Baudorf.Auth.Services;

namespace Baudorf.Auth.Pages.Shared;

/// <summary>Zeitangaben in deutscher Ortszeit ("vor 2 Stunden", "22.12.2026"), auf Englisch in britischer Schreibweise.</summary>
public static class Zeit
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DateTimeOffset Lokal(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, Berlin);

    public static string Datum(DateTimeOffset t) =>
        Lokal(t).ToString(Sprache.IstEn ? "dd/MM/yyyy" : "dd.MM.yyyy", Sprache.Kultur);

    public static string DatumZeit(DateTimeOffset t) =>
        Lokal(t).ToString(Sprache.IstEn ? "dd/MM/yyyy, HH:mm" : "dd.MM.yyyy, HH:mm", Sprache.Kultur);

    public static string Relativ(DateTimeOffset t)
    {
        var d = DateTimeOffset.UtcNow - t;
        if (Sprache.IstEn)
        {
            if (d < TimeSpan.FromMinutes(5)) return "active now";
            if (d < TimeSpan.FromHours(1)) return $"{(int)d.TotalMinutes} minutes ago";
            if (d < TimeSpan.FromHours(2)) return "1 hour ago";
            if (d < TimeSpan.FromDays(1)) return $"{(int)d.TotalHours} hours ago";
            if (d < TimeSpan.FromDays(2)) return "yesterday";
            if (d < TimeSpan.FromDays(14)) return $"{(int)d.TotalDays} days ago";
            return "on " + Datum(t);
        }
        if (d < TimeSpan.FromMinutes(5)) return "gerade aktiv";
        if (d < TimeSpan.FromHours(1)) return $"vor {(int)d.TotalMinutes} Minuten";
        if (d < TimeSpan.FromHours(2)) return "vor 1 Stunde";
        if (d < TimeSpan.FromDays(1)) return $"vor {(int)d.TotalHours} Stunden";
        if (d < TimeSpan.FromDays(2)) return "gestern";
        if (d < TimeSpan.FromDays(14)) return $"vor {(int)d.TotalDays} Tagen";
        return "am " + Datum(t);
    }
}
