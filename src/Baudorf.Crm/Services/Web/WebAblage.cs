using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;

namespace Baudorf.Crm.Services.Web;

/// <summary>Dateiart, die der Inhalt belegt (nicht der Name oder die Angabe des Browsers).</summary>
public sealed record Dateiart(string Endung, string Mime)
{
    public static readonly Dateiart Jpeg = new(".jpg", "image/jpeg"), Png = new(".png", "image/png"), Mp4 = new(".mp4", "video/mp4"), Webm = new(".webm", "video/webm");

    public bool Video => Mime.StartsWith("video/");

    /// <summary>Was unter dieser Adresse liegen darf; null = Format, das hier nicht ersetzt werden kann.</summary>
    public static Dateiart? VonUrl(string url) => Path.GetExtension(url.Split('?')[0]).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => Jpeg, ".png" => Png, ".mp4" => Mp4, ".webm" => Webm, _ => null,
    };
}

/// <summary>Neue Fotos und Videos für die Website: Datei in den Medienspeicher, Eintrag in die Mediathek.</summary>
public class WebAblage(ApplicationDbContext db, IStorageService speicher)
{
    public async Task<MediaAsset> HochladenAsync(IFormFile datei, Dateiart art, string? alt, CancellationToken ct)
    {
        string url;
        await using (var s = await OeffnenAsync(datei, art, ct)) url = await speicher.SaveAsync(s, "datei" + art.Endung, art.Mime, ct);
        var name = Path.GetFileName(datei.FileName);
        var medium = new MediaAsset { Url = url, FileName = name.Length > 260 ? name[^260..] : name, ContentType = art.Mime, SizeBytes = datei.Length, Alt = alt };
        try
        {
            db.MediaAssets.Add(medium);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await speicher.DeleteAsync(url);
            throw;
        }
        return medium;
    }

    /// <summary>Neuer Inhalt unter derselben Adresse: alle Stellen der Website zeigen ihn ohne weitere Änderung.</summary>
    public async Task ErsetzenAsync(MediaAsset m, IFormFile datei, Dateiart art, CancellationToken ct)
    {
        await using (var s = await OeffnenAsync(datei, art, ct)) await speicher.ReplaceAsync(m.Url, s, ct);
        m.SizeBytes = datei.Length;
        m.ContentType = art.Mime;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>MP4 läuft über eine Zwischendatei, die geprüft und von Ortsangaben befreit wird.</summary>
    private static async Task<Stream> OeffnenAsync(IFormFile datei, Dateiart art, CancellationToken ct)
    {
        if (art != Dateiart.Mp4) return datei.OpenReadStream();
        var s = new FileStream(Path.Combine(Path.GetTempPath(), $"baudorf-{Guid.NewGuid():N}.tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await datei.CopyToAsync(s, ct);
            await WebVideo.VorbereitenAsync(s, ct);
            s.Position = 0;
            return s;
        }
        catch
        {
            await s.DisposeAsync();
            throw;
        }
    }

    /// <summary>Der Browser verkleinert jedes Foto und schickt JPEG, mit Transparenz PNG; damit gehen auch GPS-Daten verloren. null = abgelehnt.</summary>
    public static async Task<Dateiart?> ErkennenAsync(IFormFile? f, CancellationToken ct)
    {
        if (f is null || f.Length is < 100 or > UploadValidation.MaxVideoBytes) return null;
        var k = new byte[12];
        await using (var s = f.OpenReadStream()) await s.ReadExactlyAsync(k, ct);
        var art = k.AsSpan() switch
        {
            [0xFF, 0xD8, 0xFF, ..] => Dateiart.Jpeg,
            [0x89, (byte)'P', (byte)'N', (byte)'G', ..] => Dateiart.Png,
            [0x1A, 0x45, 0xDF, 0xA3, ..] => Dateiart.Webm,
            [_, _, _, _, (byte)'f', (byte)'t', (byte)'y', (byte)'p', ..] => Dateiart.Mp4,
            _ => null,
        };
        return art is { Video: false } && f.Length > UploadValidation.MaxBytes ? null : art;
    }

    public static async Task<bool> IstJpegAsync(IFormFile? f, CancellationToken ct) => await ErkennenAsync(f, ct) == Dateiart.Jpeg;
}
