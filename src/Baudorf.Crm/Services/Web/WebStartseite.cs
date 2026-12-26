using System.Net;
using System.Text.RegularExpressions;
using Baudorf.Web.Models.Entities;

namespace Baudorf.Crm.Services.Web;

/// <summary>Art der Einträge eines Abschnitts; None = der Abschnitt hat keine eigene Liste auf der Website.</summary>
public enum Liste { Keine, Slides, Schritte, Namen, Zahlen, Stimmen }

/// <summary>Ein Abschnitt der Startseite: welche Felder die Website wirklich anzeigt.</summary>
public sealed record Abschnitt(string Key, string Name, string Anker, Liste Liste = Liste.Keine, bool Kopf = true, bool Titel = true, bool Text = false, bool Bild = false, bool Knopf = false, bool Knopf2 = false, string? Hinweis = null)
{
    public int Hoechstens => Liste == Liste.Zahlen ? 8 : 9;
}

public static partial class WebStartseite
{
    /// <summary>In der festen Reihenfolge der Website.</summary>
    public static readonly Abschnitt[] Alle =
    [
        new("hero", "Titelbereich", "", Liste.Slides, Kopf: false, Titel: false, Knopf: true, Knopf2: true, Hinweis: "Die Knöpfe gelten für alle Bilder des Titelbereichs."),
        new("philosophie", "Philosophie", "#philosophie", Text: true, Bild: true),
        new("leistungen", "Leistungen", "#leistungen", Text: true, Hinweis: "Die Karten kommen aus dem Menüpunkt Leistungen."),
        new("statement", "Off-Market-Band", "", Text: true, Bild: true, Knopf: true),
        new("vorgehen", "Unser Vorgehen", "#vorgehen", Liste.Schritte),
        new("klientel", "Unsere Klientel", "", Liste.Namen, Text: true),
        new("ueber-uns", "Über uns", "#ueber", Liste.Zahlen, Titel: false, Hinweis: "Name, Text und Foto kommen aus dem Menüpunkt Team."),
        new("zahlen", "Zahlen", "#bd-stats", Liste.Zahlen, Kopf: false, Titel: false),
        new("testimonial", "Kundenstimmen", "#bd-stats", Liste.Stimmen, Kopf: false, Titel: false, Hinweis: "Nur echte Stimmen, deren Verfasser der Veröffentlichung zugestimmt haben."),
        new("tippgeber", "Tippgeber", "#tippgeber", Text: true, Knopf: true),
        new("karriere", "Karriere", "#tippgeber", Text: true, Knopf: true),
        new("insights", "Markt und Insights", "#insights", Hinweis: "Die Beiträge kommen aus dem Menüpunkt Blog."),
        new("kontakt", "Kontakt", "#kontakt", Text: true, Bild: true, Knopf: true),
    ];

    public static Abschnitt? Finde(string key) => Alle.FirstOrDefault(a => a.Key == key);

    /// <summary>Seiten der Website als Vorschlag für Knöpfe.</summary>
    public static readonly (string Url, string Name)[] Ziele =
        [("/Kontakt", "Kontakt"), ("/Immobilien", "Immobilien"), ("/Leistungen", "Leistungen"), ("/Aktuelles", "Blog"), ("/#ueber", "Über uns")];

    /// <summary>Eigene Seite ("/…"), https, Telefon oder E-Mail. Alles andere ("javascript:", "//…") wird abgelehnt.</summary>
    public static bool IstLink(string s) => !s.Any(c => char.IsWhiteSpace(c) || c is '\\' or '"' or '<' or '>') &&
        ((s.StartsWith('/') && !s.StartsWith("//")) || s.StartsWith("https://") || s.StartsWith("tel:") || s.StartsWith("mailto:"));

    // ---------- Überschriften liegen als HTML in der Datenbank, im Formular steht *Gold*, **fett** und ein Zeilenumbruch

    public static string? ZuText(string? html)
    {
        if (html is null) return null;
        var t = Umbruch().Replace(html.Replace("\r\n", "\n"), "\n");
        t = Fett().Replace(t, "**$2**");
        t = Gold().Replace(t, "*$1*");
        return WebUtility.HtmlDecode(Tag().Replace(t, ""));
    }

    public static string? ZuHtml(string? text, bool absaetze = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = Sicher(text.Replace("\r\n", "\n").Trim());
        t = FettText().Replace(t, "<strong>$1</strong>");
        t = GoldText().Replace(t, "<em>$1</em>");
        // Absätze trennt die Website an der Leerzeile, ein einzelner Umbruch bleibt ein Umbruch.
        return absaetze ? string.Join("\n\n", Leerzeile().Split(t).Select(a => a.Replace("\n", "<br>"))) : t.Replace("\n", "<br>");
    }

    /// <summary>"30&lt;span class="hx-unit"&gt;+&lt;/span&gt;" → ("30", "+")</summary>
    public static (string? Zahl, string? Einheit) Zerlegen(string? html) =>
        EinheitTag().Match(html ?? "") is { Success: true } m ? (ZuText(m.Groups[1].Value)!.Trim(), ZuText(m.Groups[2].Value)!.Trim()) : (ZuText(html), null);

    public static string Zusammensetzen(string zahl, string? einheit) =>
        Sicher(zahl) + (einheit is null ? "" : $"<span class=\"hx-unit\">{(char.IsLetter(einheit[0]) || einheit[0] is '%' or '€' ? " " : "")}{Sicher(einheit)}</span>");

    private static string Sicher(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    public static bool IstVideo(string? url) => Baudorf.Web.Services.UploadValidation.IsVideoExtension((url ?? "").Split('?')[0]);

    /// <summary>Bild für die Übersicht: das des Abschnitts oder das erste Standbild der Liste.</summary>
    public static string? Vorschaubild(HomeSection s) =>
        new[] { s.BildUrl }.Concat(s.Items.OrderBy(i => i.Reihenfolge).Select(i => i.BildUrl)).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u) && !IstVideo(u));

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)] private static partial Regex Umbruch();
    [GeneratedRegex(@"<(strong|b)\b[^>]*>(.*?)</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Fett();
    [GeneratedRegex(@"<em\b[^>]*>(.*?)</em>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Gold();
    [GeneratedRegex(@"</?[a-z][^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Tag();
    [GeneratedRegex(@"\*\*(.+?)\*\*", RegexOptions.Singleline)] private static partial Regex FettText();
    [GeneratedRegex(@"\*([^*]+)\*")] private static partial Regex GoldText();
    [GeneratedRegex(@"\n\s*\n")] private static partial Regex Leerzeile();
    [GeneratedRegex("^(.*?)<span class=\"hx-unit\">(.*?)</span>$", RegexOptions.Singleline)] private static partial Regex EinheitTag();
}
