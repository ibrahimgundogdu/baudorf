using System.Globalization;
using System.Security.Claims;
using System.Text;
using Baudorf.Crm.Data;

namespace Baudorf.Crm.Services;

/// <summary>Rollen der Anwendung "crm" in Baudorf ID.</summary>
public static class CrmRollen
{
    public const string Admin = "Admin";
    public const string Vertrieb = "Vertrieb";
    public const string Mitarbeiter = "Mitarbeiter";
    public static readonly string[] Alle = [Admin, Vertrieb, Mitarbeiter];

    public const string PolicyZugang = "CrmZugang";
    public const string PolicyBearbeiten = "CrmBearbeiten";
    public const string PolicyAdmin = "CrmAdmin";
    /// <summary>Arbeitsbereich Property Care (Berichte und Fotos aus Kundenhäusern).</summary>
    public const string PolicyCare = "CrmCare";
    /// <summary>Arbeitsbereich baudorf.de (Inhalte der Website).</summary>
    public const string PolicyWeb = "CrmWeb";
}

public static class BenutzerExtensions
{
    public static string Anzeigename(this ClaimsPrincipal u) =>
        u.FindFirstValue("name") is { Length: > 0 } n ? n : u.FindFirstValue("email") ?? "Unbekannt";

    public static string Vorname(this ClaimsPrincipal u) =>
        u.FindFirstValue("given_name") is { Length: > 0 } v ? v : u.Anzeigename().Split(' ')[0];

    public static bool KannBearbeiten(this ClaimsPrincipal u) =>
        u.IsInRole(CrmRollen.Admin) || u.IsInRole(CrmRollen.Vertrieb);

    public static string RolleText(this ClaimsPrincipal u) =>
        u.IsInRole(CrmRollen.Admin) ? "Admin" : Sprache.T(u.IsInRole(CrmRollen.Vertrieb) ? "Vertrieb" : "Mitarbeiter");
}

/// <summary>Ortszeit Deutschland — das Schema speichert Zeitstempel ohne Zeitzone.</summary>
public static class Zeit
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DateTime Jetzt =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Berlin), DateTimeKind.Unspecified)
            .AddTicks(-(DateTime.UtcNow.Ticks % TimeSpan.TicksPerSecond));

    public static DateOnly Heute => DateOnly.FromDateTime(Jetzt);
}

/// <summary>Anzeigeformate: Zahlen immer de-DE, Wörter und Monatsnamen in der gewählten Sprache.</summary>
public static class Fmt
{
    public static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static string Euro(decimal? v) => v is null ? "–" : v.Value.ToString("#,##0", De) + " €";

    public static string EuroKurz(decimal? v)
    {
        if (v is null) return "–";
        var x = v.Value;
        if (x >= 1_000_000) return (x / 1_000_000m).ToString("0.#", De) + Sprache.T(" Mio. €");
        if (x >= 10_000) return (x / 1_000m).ToString("#,##0", De) + Sprache.T(" Tsd. €");
        return Euro(x);
    }

    public static string Preis(Objekt o) =>
        o.PreisAufAnfrage || o.Kaufpreis is null ? Sprache.T("Preis auf Anfrage") : Euro(o.Kaufpreis);

    public static string Qm(decimal? v) => v is null ? "–" : v.Value.ToString("#,##0.##", De) + " m²";
    public static string Zahl(decimal? v, string format = "0.##") => v is null ? "–" : v.Value.ToString(format, De);
    public static string Prozent(decimal? v) => v is null ? "–" : v.Value.ToString("0.0#", De) + " %";

    public static string Datum(DateOnly? d) => d?.ToString("dd.MM.yyyy", De) ?? "–";
    public static string Datum(DateTime? d) => d?.ToString("dd.MM.yyyy", De) ?? "–";
    public static string DatumZeit(DateTime? d) => d is { Year: > 1900 } ? d.Value.ToString("dd.MM.yyyy, HH:mm", De) : "–";

    /// <summary>"vor 5 Min.", "gestern", "12. Dez." …</summary>
    public static string Relativ(DateTime? d)
    {
        if (d is null || d.Value.Year < 1900) return "";   // Altdaten ohne Zeitstempel
        var diff = Zeit.Jetzt - d.Value;
        if (diff.TotalSeconds < -60) return Faellig(d);   // timestamp(0) rundet ggf. in die Zukunft
        if (diff.TotalMinutes < 1) return Sprache.T("gerade eben");
        if (diff.TotalMinutes < 60) return Sprache.TF("vor {0} Min.", (int)diff.TotalMinutes);
        if (diff.TotalHours < 24 && d.Value.Date == Zeit.Jetzt.Date) return Sprache.TF("vor {0} Std.", (int)diff.TotalHours);
        if (d.Value.Date == Zeit.Jetzt.Date.AddDays(-1)) return Sprache.T("gestern");
        if (diff.TotalDays < 7) return Sprache.TF("vor {0} Tagen", (int)Math.Ceiling(diff.TotalDays));
        return d.Value.Year == Zeit.Jetzt.Year ? d.Value.ToString(Sprache.IstEn ? "d MMM" : "d. MMM", Sprache.Kultur) : d.Value.ToString(Sprache.IstEn ? "d MMM yyyy" : "d. MMM yyyy", Sprache.Kultur);
    }

    /// <summary>Fälligkeit: "Heute", "Morgen", "Überfällig · 3 Tage", "Fr., 19. Dez."</summary>
    public static string Faellig(DateTime? d)
    {
        if (d is null) return Sprache.T("Ohne Termin");
        var tage = (d.Value.Date - Zeit.Jetzt.Date).Days;
        var zeit = d.Value.TimeOfDay == TimeSpan.Zero ? "" : ", " + d.Value.ToString("HH:mm", De);
        return tage switch
        {
            0 => Sprache.T("Heute") + zeit,
            1 => Sprache.T("Morgen") + zeit,
            -1 => Sprache.T("Gestern"),
            >= -30 and < -1 => Sprache.TF("Überfällig · {0} Tage", -tage),
            < -30 => Sprache.TF("Überfällig seit {0}", d.Value.ToString(d.Value.Year != Zeit.Jetzt.Year ? "MMM yyyy" : Sprache.IstEn ? "d MMM" : "d. MMM", Sprache.Kultur)),
            < 7 => d.Value.ToString("dddd", Sprache.Kultur) + zeit,
            _ => d.Value.ToString(Sprache.IstEn ? "ddd, d MMM" : "ddd, d. MMM", Sprache.Kultur)
        };
    }

    public static string Initialen(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";
        var teile = name.Split([' ', '-', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length > 1 && !t.EndsWith('.') && t is not ("Dr" or "Prof" or "GmbH" or "AG" or "KG" or "mbH" or "Co"))
            .ToList();
        if (teile.Count == 0) return name.Trim()[..1].ToUpperInvariant();
        return teile.Count == 1
            ? teile[0][..1].ToUpperInvariant()
            : (teile[0][..1] + teile[^1][..1]).ToUpperInvariant();
    }

    /// <summary>Stabile Avatarfarbe (0–5) aus dem Namen.</summary>
    public static int Farbe(string? s)
    {
        var h = 0;
        foreach (var c in s ?? "") h = (h * 31 + c) & 0x7fffffff;
        return h % 6;
    }

    public static string Adresse(Objekt o)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(o.Strasse)) sb.Append(o.Strasse).Append(o.Hausnummer is null ? "" : " " + o.Hausnummer);
        var ort = string.Join(' ', new[] { o.Plz, o.Ort }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (ort.Length > 0) sb.Append(sb.Length > 0 ? ", " : "").Append(ort);
        return sb.Length > 0 ? sb.ToString() : "Ohne Adresse";
    }

    /// <summary>Farbton des Objektstatus (Tag-Klasse).</summary>
    public static string StatusTon(string? status) => status switch
    {
        "Aktiv" => "green",
        "Reserviert" => "amber",
        "Verkauft" => "violet",
        "Vorbereitung" => "blue",
        "Vermietung" => "blue",
        _ => "gray"
    };

    public static string PhaseTon(Dealphase p) =>
        p.IstAbschluss ? "green" : p.IstVerloren ? "red" : p.Sortierung >= 5 ? "amber" : "blue";
}
