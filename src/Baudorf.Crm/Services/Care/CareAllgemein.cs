using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace Baudorf.Crm.Services.Care;

/// <summary>Abschnitt "Care": öffentliche Adresse der Website (Links in E-Mails) und lokaler Speicher (nur Entwicklung).</summary>
public sealed class CareOptions
{
    public const string SectionName = "Care";
    public string BaseUrl { get; set; } = "https://baudorf-propertycare.de";
    public string Telefon { get; set; } = "0177 · 838 78 98";
    public string? StoragePath { get; set; }
    /// <summary>Eigene Adresse für Links in Erinnerungen.</summary>
    public string CrmUrl { get; set; } = "https://crm.baudorf.de";
}

/// <summary>Ob der Arbeitsbereich eingerichtet ist (CARE_DB_CONNECTION). Ohne ihn läuft das CRM normal weiter.</summary>
public sealed record CareStatus(bool Aktiv);

public static class CareBenutzer
{
    /// <summary>Fotos und Berichte aus Kundenhäusern: nur Admins mit zweitem Faktor.</summary>
    public static bool DarfCare(this ClaimsPrincipal u) =>
        u.IsInRole(CrmRollen.Admin) && u.HasClaim("amr", "mfa");
}

/// <summary>Property Care speichert UTC, angezeigt und eingegeben wird deutsche Ortszeit.</summary>
public static class Ortszeit
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DateTime Lokal(DateTime utc) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Berlin), DateTimeKind.Unspecified);

    public static DateTime Utc(DateTime lokal)
    {
        var t = DateTime.SpecifyKind(lokal, DateTimeKind.Unspecified);
        if (Berlin.IsInvalidTime(t)) t = t.AddHours(1);   // Lücke bei der Umstellung auf Sommerzeit
        return TimeZoneInfo.ConvertTimeToUtc(t, Berlin);
    }
}

public static partial class CareFmt
{
    public static string Tag(DateTime lokal) => lokal.ToString(Sprache.IstEn ? "dddd, d MMMM" : "dddd, d. MMMM", Sprache.Kultur);
    public static string TagJahr(DateTime lokal) => lokal.ToString(Sprache.IstEn ? "dddd, d MMMM yyyy" : "dddd, d. MMMM yyyy", Sprache.Kultur);
    public static string Kurz(DateTime lokal) => lokal.ToString(Sprache.IstEn ? "d MMM yyyy" : "d. MMM yyyy", Sprache.Kultur);
    public static string Uhr(DateTime lokal) => lokal.ToString("HH:mm", Fmt.De);
    public static string UhrText(DateTime lokal) => Sprache.TF("{0} Uhr", Uhr(lokal));
    public static string Betrag(decimal b) => b.ToString("#,##0.00", Fmt.De) + " €";
    public static string Stand(decimal v) => v.ToString("#,##0.##", Fmt.De);
    public static string Differenz(decimal v) => (v < 0 ? "-" : "+") + Stand(Math.Abs(v));
    public static string Groesse(long b) => b < 1024 * 1024 ? $"{Math.Max(1, b / 1024)} KB" : (b / 1024d / 1024d).ToString("0.0", Fmt.De) + " MB";

    [GeneratedRegex(@"^\d{1,3}(\.\d{3})+$")] private static partial Regex Tausender();

    /// <summary>"1.209,8", "1209,8", "1209.8" und "18.471" (Tausenderpunkt). null, wenn es keine Zahl ist.</summary>
    public static decimal? Zahl(string? s)
    {
        s = (s ?? "").Replace(" ", "").Replace("\u00a0", "").Replace("€", "");
        if (s.Length == 0) return null;
        if (s.Contains(',')) s = s.Replace(".", "").Replace(',', '.');
        else if (Tausender().IsMatch(s)) s = s.Replace(".", "");
        return decimal.TryParse(s, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var d) ? d : null;
    }
}

public static class CareIntervall
{
    public static string Text(int? monate, string frei) => monate switch
    {
        null or <= 0 => frei,
        1 => Sprache.T("monatlich"),
        3 => Sprache.T("vierteljährlich"),
        6 => Sprache.T("halbjährlich"),
        12 => Sprache.T("jährlich"),
        { } m when m % 12 == 0 => Sprache.TF("alle {0} Jahre", m / 12),
        { } m => Sprache.TF("alle {0} Monate", m),
    };
}
