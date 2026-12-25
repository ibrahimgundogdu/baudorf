using Microsoft.AspNetCore.StaticFiles;

namespace Baudorf.Shared.Storage;

/// <summary>Lokaler Ordner (Entwicklung oder Fallback ohne R2-Konfiguration).</summary>
public sealed class LokalerSpeicher(string wurzel) : IDateiSpeicher
{
    private static readonly FileExtensionContentTypeProvider Typen = new();
    private readonly string _wurzel = Path.GetFullPath(wurzel);

    private string Pfad(string schluessel)
    {
        var voll = Path.GetFullPath(Path.Combine(_wurzel, Schluessel.Pruefen(schluessel)));
        if (!voll.StartsWith(_wurzel + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("Ungültiger Speicherschlüssel.", nameof(schluessel));
        return voll;
    }

    public async Task<string> SpeichernAsync(Stream inhalt, string schluessel, string contentType, CancellationToken ct = default)
    {
        var ziel = Pfad(schluessel);
        Directory.CreateDirectory(Path.GetDirectoryName(ziel)!);
        await using var f = File.Create(ziel);
        await inhalt.CopyToAsync(f, ct);
        return Schluessel.Pruefen(schluessel);
    }

    public Task<GespeicherteDatei?> OeffnenAsync(string schluessel, CancellationToken ct = default)
    {
        var p = Pfad(schluessel);
        if (!File.Exists(p)) return Task.FromResult<GespeicherteDatei?>(null);
        if (!Typen.TryGetContentType(p, out var typ)) typ = "application/octet-stream";
        var s = File.OpenRead(p);
        return Task.FromResult<GespeicherteDatei?>(new GespeicherteDatei(s, typ, s.Length));
    }

    public Task LoeschenAsync(string schluessel, CancellationToken ct = default)
    {
        var p = Pfad(schluessel);
        if (File.Exists(p)) File.Delete(p);
        return Task.CompletedTask;
    }
}
