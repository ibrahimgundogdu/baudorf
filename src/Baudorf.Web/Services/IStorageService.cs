namespace Baudorf.Web.Services;

/// <summary>Kurzinfo zu einer gespeicherten Mediendatei (für die Mediathek).</summary>
public record StoredMedia(string Url, DateTimeOffset Modified, long SizeBytes);

/// <summary>
/// Medienspeicher. Entwicklung: lokale Festplatte (wwwroot/uploads, URLs "/uploads/...").
/// Produktion: eigener öffentlicher Cloudflare-R2-Bucket von baudorf.de, ausgeliefert über
/// die Mediendomain (Site:MedienUrl, URLs "https://medien.../uploads/...").
/// </summary>
public interface IStorageService
{
    /// <summary>Speichert die Datei und gibt die öffentliche URL zurück.</summary>
    Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default);

    /// <summary>Löscht die Datei hinter der URL. Fremde oder fehlende URLs werden ignoriert.</summary>
    Task DeleteAsync(string url, CancellationToken ct = default);

    /// <summary>
    /// Ersetzt den Inhalt hinter einer bestehenden URL (URL bleibt gleich), damit alle
    /// Verwendungen automatisch das neue Medium zeigen.
    /// </summary>
    Task ReplaceAsync(string url, Stream content, CancellationToken ct = default);

    /// <summary>Existiert die Datei hinter der URL?</summary>
    Task<bool> ExistsAsync(string url, CancellationToken ct = default);

    /// <summary>Alle Mediendateien des Speichers (inkl. Unterordner).</summary>
    Task<IReadOnlyList<StoredMedia>> ListAllAsync(CancellationToken ct = default);

    /// <summary>Gehört die URL zu diesem Speicher (eigene Mediathek-Datei)?</summary>
    bool IsOwnUrl(string? url);
}

/// <summary>Gemeinsame Regeln für Upload-Dateien.</summary>
public static class StorageRules
{
    public const string UploadsFolder = "uploads";

    public static readonly string[] MediaExtensions =
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".avif", ".svg",
        ".mp4", ".webm", ".ogg", ".ogv", ".mov"
    };

    public static bool IsMedia(string path) =>
        MediaExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Zufälliger, sicherer Dateiname mit Originalendung.</summary>
    public static string NewFileName(string originalName) =>
        $"{Guid.NewGuid():N}{Path.GetExtension(originalName)}".ToLowerInvariant();
}
