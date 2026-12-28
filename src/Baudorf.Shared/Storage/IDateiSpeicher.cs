namespace Baudorf.Shared.Storage;

/// <summary>
/// Dateispeicher für alle Baudorf-Anwendungen. Produktion: Cloudflare R2 (S3-kompatibel),
/// Entwicklung: lokaler Ordner. Schlüssel sind relative Pfade mit "/" (z. B. "berichte/3/a1b2.webp").
/// Geschützte Dateien werden nie öffentlich verlinkt, sondern von der Anwendung nach Rechteprüfung ausgeliefert.
/// </summary>
public interface IDateiSpeicher
{
    Task<string> SpeichernAsync(Stream inhalt, string schluessel, string contentType, CancellationToken ct = default);
    /// <summary>Datei zum Lesen öffnen; null, wenn sie nicht existiert.</summary>
    Task<GespeicherteDatei?> OeffnenAsync(string schluessel, CancellationToken ct = default);
    /// <summary>Wie <see cref="OeffnenAsync"/>, der Inhalt lässt sich aber ab jeder Stelle lesen. Videos brauchen das zum Abspielen und Spulen.</summary>
    Task<GespeicherteDatei?> OeffnenSuchbarAsync(string schluessel, CancellationToken ct = default) => OeffnenAsync(schluessel, ct);
    Task LoeschenAsync(string schluessel, CancellationToken ct = default);
}

public sealed record GespeicherteDatei(Stream Inhalt, string ContentType, long? Laenge) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Inhalt.DisposeAsync();
}

public static class Schluessel
{
    /// <summary>Normalisiert und lehnt Pfade ab, die aus dem Speicher hinausführen würden.</summary>
    public static string Pruefen(string schluessel)
    {
        var s = schluessel.Replace('\\', '/').TrimStart('/');
        if (s.Length == 0 || s.Split('/').Any(t => t is "" or "." or ".."))
            throw new ArgumentException("Ungültiger Speicherschlüssel.", nameof(schluessel));
        return s;
    }
}
