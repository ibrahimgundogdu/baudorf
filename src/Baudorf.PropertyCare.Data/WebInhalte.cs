using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.PropertyCare.Data;

// ---------------------------------------------------------------------------
// Inhalte der öffentlichen Website, gepflegt im CRM (/care/website/…).
// Deutsch ist Pflicht, leere englische Felder zeigen den deutschen Text.
// Listen stehen zeilenweise in einem Feld: Zeile 3 deutsch gehört zu Zeile 3 englisch.
// ---------------------------------------------------------------------------

public abstract class WebEintrag
{
    public int Id { get; set; }
    public int Reihenfolge { get; set; }
    public bool Aktiv { get; set; }
    public DateTime GeaendertAm { get; set; } = DateTime.UtcNow;
    [MaxLength(120)] public string? GeaendertVon { get; set; }
}

public class WebLeistung : WebEintrag
{
    /// <summary>Adresse der Seite. Bleibt nach dem Anlegen fest: Objekte und Banner verweisen darauf.</summary>
    [MaxLength(40)] public string Slug { get; set; } = "";
    /// <summary>Schlüssel im Anfrageformular (Anfrage.Anliegen), ebenfalls fest.</summary>
    [MaxLength(40)] public string Anliegen { get; set; } = "";
    [MaxLength(60)] public string Kennung { get; set; } = "";
    [MaxLength(80)] public string TitelDe { get; set; } = "";
    [MaxLength(80)] public string? TitelEn { get; set; }
    [MaxLength(160)] public string ClaimDe { get; set; } = "";
    [MaxLength(160)] public string? ClaimEn { get; set; }
    [MaxLength(600)] public string IntroDe { get; set; } = "";
    [MaxLength(600)] public string? IntroEn { get; set; }
    [MaxLength(300)] public string KurzDe { get; set; } = "";
    [MaxLength(300)] public string? KurzEn { get; set; }
    [MaxLength(40)] public string TagDe { get; set; } = "";
    [MaxLength(40)] public string? TagEn { get; set; }
    [MaxLength(1000)] public string FuerWenDe { get; set; } = "";
    [MaxLength(1000)] public string? FuerWenEn { get; set; }
    [MaxLength(4000)] public string PunkteDe { get; set; } = "";
    [MaxLength(4000)] public string? PunkteEn { get; set; }
    [MaxLength(600)] public string? GrenzeDe { get; set; }
    [MaxLength(600)] public string? GrenzeEn { get; set; }
    /// <summary>Mitgeliefertes Bild (hero, interior, neubau), solange kein eigenes Foto gewählt ist.</summary>
    [MaxLength(20)] public string Standardbild { get; set; } = "interior";
    public Guid? FotoId { get; set; }
    public WebFoto? Foto { get; set; }
}

public class WebMandat : WebEintrag
{
    [MaxLength(40)] public string Name { get; set; } = "";
    [MaxLength(80)] public string FuerDe { get; set; } = "";
    [MaxLength(80)] public string? FuerEn { get; set; }
    [MaxLength(300)] public string TextDe { get; set; } = "";
    [MaxLength(300)] public string? TextEn { get; set; }
    [MaxLength(2000)] public string PunkteDe { get; set; } = "";
    [MaxLength(2000)] public string? PunkteEn { get; set; }
    [MaxLength(80)] public string AbschlussDe { get; set; } = "";
    [MaxLength(80)] public string? AbschlussEn { get; set; }
    public bool Hervorgehoben { get; set; }
}

public class WebFrage : WebEintrag
{
    [MaxLength(200)] public string FrageDe { get; set; } = "";
    [MaxLength(200)] public string? FrageEn { get; set; }
    [MaxLength(2000)] public string AntwortDe { get; set; } = "";
    [MaxLength(2000)] public string? AntwortEn { get; set; }
}

public class WebArtikel : WebEintrag
{
    [MaxLength(120)] public string Slug { get; set; } = "";
    [MaxLength(40)] public string KategorieDe { get; set; } = "";
    [MaxLength(40)] public string? KategorieEn { get; set; }
    [MaxLength(160)] public string TitelDe { get; set; } = "";
    [MaxLength(160)] public string? TitelEn { get; set; }
    [MaxLength(300)] public string TeaserDe { get; set; } = "";
    [MaxLength(300)] public string? TeaserEn { get; set; }
    public int Minuten { get; set; } = 3;
    /// <summary>Bereinigtes HTML aus dem Editor.</summary>
    public string TextDe { get; set; } = "";
    public string? TextEn { get; set; }
    [MaxLength(2000)] public string? ChecklisteDe { get; set; }
    [MaxLength(2000)] public string? ChecklisteEn { get; set; }
    [MaxLength(20)] public string Standardbild { get; set; } = "hero";
    public Guid? FotoId { get; set; }
    public WebFoto? Foto { get; set; }
}

/// <summary>Geänderter Text einer Seite. Ohne Zeile gilt der ursprüngliche Text aus <see cref="Textkatalog"/>.</summary>
public class WebText
{
    [Key, MaxLength(60)] public string Schluessel { get; set; } = "";
    [MaxLength(Textkatalog.MaxLaenge)] public string De { get; set; } = "";
    [MaxLength(Textkatalog.MaxLaenge)] public string? En { get; set; }
    public DateTime GeaendertAm { get; set; } = DateTime.UtcNow;
    [MaxLength(120)] public string? GeaendertVon { get; set; }
}

/// <summary>Impressum, Datenschutz, Vertragsbedingungen: feste Seiten, nur Deutsch (rechtlich maßgeblich).</summary>
public class WebRecht
{
    [Key, MaxLength(30)] public string Slug { get; set; } = "";
    /// <summary>Bereinigtes HTML. {Telefon} und {E-Mail} ersetzt die Website durch die aktuellen Kontaktdaten.</summary>
    public string Html { get; set; } = "";
    public DateTime GeaendertAm { get; set; } = DateTime.UtcNow;
    [MaxLength(120)] public string? GeaendertVon { get; set; }
}

/// <summary>Hochgeladenes Foto der Website in drei Größen (privater Speicher, ausgeliefert über /img/foto).</summary>
public class WebFoto
{
    public static readonly int[] Groessen = [480, 960, 1600];
    public const int MinBreite = 700;
    public static string Pfad(Guid id, int groesse) => $"website/{id:N}/{groesse}.jpg";

    public Guid Id { get; set; }
    /// <summary>Echte Breite der größten Datei; kleine Originale werden nicht vergrößert.</summary>
    public int Breite { get; set; }
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
}

/// <summary>Foto auf einem festen Platz der Website. Ohne Zeile gilt das mitgelieferte Bild.</summary>
public class WebFotoPlatz
{
    /// <summary>Plätze mit mitgeliefertem Bild.</summary>
    public static readonly (string Schluessel, string Standardbild)[] Alle =
        [("andrea", "andrea"), ("interior", "interior"), ("schwerpunkt", "interior"), ("hero", "hero"), ("detail1", "detail1"), ("detail2", "detail2"), ("detail3", "detail3")];

    [Key, MaxLength(20)] public string Schluessel { get; set; } = "";
    public Guid FotoId { get; set; }
    public WebFoto? Foto { get; set; }
    public DateTime GeaendertAm { get; set; } = DateTime.UtcNow;
    [MaxLength(120)] public string? GeaendertVon { get; set; }
}

/// <summary>Kontaktdaten. Fehlt eine Angabe, gilt die Konfiguration der Website (Abschnitt "Site").</summary>
public class WebAngabe
{
    public const string Telefon = "telefon", WhatsApp = "whatsapp", Email = "email", Strasse = "strasse", Plz = "plz", Ort = "ort",
        ZeitVon = "zeit-von", ZeitBis = "zeit-bis";
    /// <summary>Merker: die ursprünglichen Inhalte wurden einmal in die Datenbank übernommen.</summary>
    public const string Uebernommen = "inhalte-uebernommen";

    [Key, MaxLength(40)] public string Schluessel { get; set; } = "";
    [MaxLength(300)] public string Wert { get; set; } = "";
    public DateTime GeaendertAm { get; set; } = DateTime.UtcNow;
    [MaxLength(120)] public string? GeaendertVon { get; set; }

    /// <summary>"0177 · 838 78 98" → "+491778387898". null, wenn es keine vollständige Nummer ist.</summary>
    public static string? AlsLink(string? nummer)
    {
        var roh = (nummer ?? "").Replace("(0)", "").Trim();
        var z = new string(roh.Where(char.IsAsciiDigit).ToArray());
        if (z.StartsWith("00")) z = z[2..];
        else if (z.StartsWith('0')) z = "49" + z[1..];
        else if (!roh.StartsWith('+')) return null;
        return z.Length is >= 8 and <= 15 ? "+" + z : null;
    }
}

public static class WebInhaltModell
{
    public static void AddWebInhalte(this ModelBuilder b)
    {
        b.Entity<WebLeistung>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<WebArtikel>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<WebLeistung>().HasOne(x => x.Foto).WithMany().HasForeignKey(x => x.FotoId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<WebArtikel>().HasOne(x => x.Foto).WithMany().HasForeignKey(x => x.FotoId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<WebFotoPlatz>().HasOne(x => x.Foto).WithMany().HasForeignKey(x => x.FotoId).OnDelete(DeleteBehavior.Restrict);
    }
}
