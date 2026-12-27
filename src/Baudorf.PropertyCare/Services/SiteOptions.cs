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

    public string Strasse { get; set; } = "Auf der Egge 68";
    public string Plz { get; set; } = "42555";
    public string Ort { get; set; } = "Velbert";
    /// <summary>Servicezeiten für Google (täglich), "09:00" bis "18:00".</summary>
    public string ZeitVon { get; set; } = "09:00";
    public string ZeitBis { get; set; } = "18:00";

    /// <summary>Optionales Hintergrundvideo der Startseite (stumm, Loop), z. B. "/media/hero.mp4".</summary>
    /// <summary>Öffentliche Bilder/Videos aus Cloudflare R2 (Custom Domain), z. B. https://medien.baudorf-propertycare.de. Leer: /img.</summary>
    public string? MedienUrl { get; set; }
    public string? HeroVideo { get; set; }
    /// <summary>Optionaler Film hinter "Film ansehen" (mp4). Leer = Knopf wird nicht angezeigt.</summary>
    public string? Film { get; set; }
    public string? FilmDauer { get; set; }

    /// <summary>Speicherort für geschützte Dateien (Berichtsfotos, Dokumente). Nicht unter wwwroot.</summary>
    public string? StoragePath { get; set; }

    /// <summary>Kopie mit den Angaben aus dem CRM (<see cref="Data.WebAngabe"/>).</summary>
    public SiteOptions Mit(IReadOnlyDictionary<string, string> angaben)
    {
        var s = (SiteOptions)MemberwiseClone();
        string Wert(string schluessel, string sonst) => angaben.TryGetValue(schluessel, out var w) && !string.IsNullOrWhiteSpace(w) ? w : sonst;
        s.Telefon = Wert(Data.WebAngabe.Telefon, Telefon);
        s.TelefonLink = angaben.ContainsKey(Data.WebAngabe.Telefon) ? Data.WebAngabe.AlsLink(s.Telefon) ?? TelefonLink : TelefonLink;
        s.WhatsApp = angaben.TryGetValue(Data.WebAngabe.WhatsApp, out var wa) ? Data.WebAngabe.AlsLink(wa)?.TrimStart('+') ?? WhatsApp : WhatsApp;
        s.Email = Wert(Data.WebAngabe.Email, Email);
        s.Strasse = Wert(Data.WebAngabe.Strasse, Strasse);
        s.Plz = Wert(Data.WebAngabe.Plz, Plz);
        s.Ort = Wert(Data.WebAngabe.Ort, Ort);
        s.ZeitVon = Wert(Data.WebAngabe.ZeitVon, ZeitVon);
        s.ZeitBis = Wert(Data.WebAngabe.ZeitBis, ZeitBis);
        return s;
    }
}
