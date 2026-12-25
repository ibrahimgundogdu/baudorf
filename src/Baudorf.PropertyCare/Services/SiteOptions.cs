namespace Baudorf.PropertyCare.Services;

/// <summary>Öffentliche Kontaktdaten und Medien (appsettings "Site").</summary>
public class SiteOptions
{
    public const string SectionName = "Site";

    public string BaseUrl { get; set; } = "https://baudorf-propertycare.de";
    public string Telefon { get; set; } = "0177 · 838 78 98";
    public string TelefonLink { get; set; } = "+491778387898";
    public string WhatsApp { get; set; } = "491778387898";
    /// <summary>Öffentliche E-Mail (Impressum, Kontakt, Kundenbereich).</summary>
    public string Email { get; set; } = "andrea.krueger@baudorf-propertycare.de";

    /// <summary>Optionales Hintergrundvideo der Startseite (stumm, Loop), z. B. "/media/hero.mp4".</summary>
    /// <summary>Öffentliche Bilder/Videos aus Cloudflare R2 (Custom Domain), z. B. https://medien.baudorf-propertycare.de. Leer: /img.</summary>
    public string? MedienUrl { get; set; }
    public string? HeroVideo { get; set; }
    /// <summary>Optionaler Film hinter "Film ansehen" (mp4). Leer = Knopf wird nicht angezeigt.</summary>
    public string? Film { get; set; }
    public string? FilmDauer { get; set; }

    /// <summary>Speicherort für geschützte Dateien (Berichtsfotos, Dokumente). Nicht unter wwwroot.</summary>
    public string? StoragePath { get; set; }
}
