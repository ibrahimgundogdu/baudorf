using Microsoft.Extensions.Options;

namespace Baudorf.PropertyCare.Services;

/// <summary>
/// Geschützter Dateispeicher für Berichtsfotos und Dokumente, bewusst NICHT unter wwwroot.
/// Ausgeliefert wird nur über <c>DateienController</c> nach Prüfung der Objektfreigabe.
/// </summary>
public class Dateiablage
{
    public string Wurzel { get; }

    public Dateiablage(IOptions<SiteOptions> site, IWebHostEnvironment env)
    {
        var p = site.Value.StoragePath;
        Wurzel = Path.GetFullPath(string.IsNullOrWhiteSpace(p) ? Path.Combine(env.ContentRootPath, "storage") : p);
        Directory.CreateDirectory(Wurzel);
    }

    /// <summary>Absoluter Pfad; null, wenn der relative Pfad aus der Ablage hinausführen würde.</summary>
    public string? Absolut(string relativ)
    {
        var voll = Path.GetFullPath(Path.Combine(Wurzel, relativ));
        return voll.StartsWith(Wurzel + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? voll : null;
    }

    public async Task<string> SpeichernAsync(Stream inhalt, string ordner, string endung, CancellationToken ct = default)
    {
        var rel = Path.Combine(ordner, $"{Guid.NewGuid():N}{endung}");
        var ziel = Absolut(rel) ?? throw new InvalidOperationException("Ungültiger Speicherpfad.");
        Directory.CreateDirectory(Path.GetDirectoryName(ziel)!);
        await using var f = File.Create(ziel);
        await inhalt.CopyToAsync(f, ct);
        return rel.Replace('\\', '/');
    }
}
