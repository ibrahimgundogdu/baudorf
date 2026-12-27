using System.Net;
using Baudorf.PropertyCare.Data;

namespace Baudorf.PropertyCare.Services;

// Regeln für alle Inhalte: keine erfundenen Referenzen, Garantien oder Reaktionszeiten; Nachlass ausschließlich
// immobilienbezogen; kein 24-Stunden-Notdienst; keine Bauabnahme; keine Personenpflege.

public record Leistung(
    string Slug, string Nummer, string Kennung, Txt Titel, Txt Claim, Txt Intro, Txt Kurz,
    Txt Tag, Txt[] FuerWen, Txt[] Punkte, Txt? Grenze, Bild Bild)
{
    /// <summary>Schlüssel der Auswahl im Anfrageformular.</summary>
    public string Anliegen { get; init; } = "";
}

public record MandatInfo(string Name, Txt Fuer, Txt Text, Txt[] Punkte, Txt Abschluss, bool Hervorgehoben)
{
    public string Anker => "modell-" + string.Concat(Name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-'));
}

public record Frage(Txt F, Txt A);

/// <summary>Html ist bereinigt (CRM) oder fester Text der Vorlage.</summary>
public record Artikel(string Slug, Txt Kategorie, Txt Titel, Txt Teaser, int Minuten, Bild Bild, Txt Html, Txt[]? Checkliste)
{
    public Artikel(string slug, Txt kategorie, Txt titel, Txt teaser, int minuten, string bild, Txt[] absaetze, Txt[]? checkliste)
        : this(slug, kategorie, titel, teaser, minuten, (Bild)bild, new Txt(AlsHtml(absaetze.Select(a => a.De)), AlsHtml(absaetze.Select(a => a.En))), checkliste) { }

    private static string AlsHtml(IEnumerable<string> absaetze) =>
        string.Join("\n", absaetze.Select(a => $"<p>{a.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")}</p>"));
}

/// <summary>Alles, was die öffentlichen Seiten zeigen, zu einem Zeitpunkt geladen (<see cref="Inhaltsdienst"/>).</summary>
public sealed record WebInhalt(
    Leistung[] Leistungen, MandatInfo[] Mandate, Frage[] Fragen, Artikel[] Ratgeber,
    IReadOnlyDictionary<string, Txt> Texte, IReadOnlyDictionary<string, Bild> Bilder, IReadOnlyDictionary<string, string> Recht,
    IReadOnlyDictionary<string, Txt> LeistungTitel, SiteOptions Kontakt)
{
    /// <summary>Fotos, die öffentlich ausgeliefert werden dürfen.</summary>
    public IReadOnlySet<Guid> Fotos { get; } =
        Leistungen.Select(l => l.Bild).Concat(Ratgeber.Select(a => a.Bild)).Concat(Bilder.Values).Where(b => b.Foto is not null).Select(b => b.Foto!.Value).ToHashSet();
}

/// <summary>Zugriff der Views auf den aktuellen Stand der Inhalte.</summary>
public static class Inhalte
{
    private static volatile WebInhalt? _stand;

    public static WebInhalt Stand { get => _stand ?? throw new InvalidOperationException("Inhalte sind noch nicht geladen."); internal set => _stand = value; }

    public static Leistung[] Leistungen => Stand.Leistungen;
    public static MandatInfo[] Mandate => Stand.Mandate;
    public static Frage[] Fragen => Stand.Fragen;
    public static Artikel[] Ratgeber => Stand.Ratgeber;

    public static Leistung? Leistung(string? slug) => Leistungen.FirstOrDefault(l => l.Slug == slug);
    public static Artikel? Artikel(string? slug) => Ratgeber.FirstOrDefault(a => a.Slug == slug);

    /// <summary>Name einer Leistung, auch wenn sie auf der Website ausgeblendet ist (Kundenbereich).</summary>
    public static string LeistungTitel(string slug) => Stand.LeistungTitel.TryGetValue(slug, out var t) ? t : slug;

    /// <summary>Text einer Seite aus dem <see cref="Textkatalog"/>, mit den Änderungen aus dem CRM.</summary>
    public static string S(string schluessel) => Stand.Texte[schluessel];

    /// <summary>Spalten eines Rasters, damit Karten auch bei anderer Anzahl gleichmäßig stehen.</summary>
    public static string Spalten(int anzahl, int hoechstens) =>
        $"--n:{(anzahl <= hoechstens ? Math.Max(anzahl, 1) : anzahl <= hoechstens * 2 ? (anzahl + 1) / 2 : hoechstens)}";

    /// <summary>Rechtstext mit den aktuellen Kontaktdaten.</summary>
    public static string Recht(string slug)
    {
        var k = Stand.Kontakt;
        string tel = WebUtility.HtmlEncode(k.Telefon), mail = WebUtility.HtmlEncode(k.Email);
        return Stand.Recht[slug].Replace("{Telefon}", $"<a href=\"tel:{k.TelefonLink}\">{tel}</a>").Replace("{E-Mail}", $"<a href=\"mailto:{mail}\">{mail}</a>");
    }

    /// <summary>Auswahl im Anfrageformular (Schlüssel wird gespeichert): alle sichtbaren Leistungen, Mandat, Sonstiges.</summary>
    public static (string Key, Txt Text)[] Anliegen
    {
        get
        {
            var modelle = string.Join(", ", Mandate.Select(m => m.Name));
            return [.. Leistungen.Select(l => (l.Anliegen, l.Titel)), ("mandat", modelle == "" ? new("Mandat", "Mandate") : new($"Mandat ({modelle})", $"Mandate ({modelle})")), ("sonstiges", new("Individuelle Anfrage", "Individual request"))];
        }
    }

    public static Txt AnliegenText(string key) =>
        Anliegen.FirstOrDefault(a => a.Key == key).Text is { De: not null } t ? t : new(key, key);
}
