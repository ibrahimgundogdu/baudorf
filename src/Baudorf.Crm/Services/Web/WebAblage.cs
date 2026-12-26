using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;

namespace Baudorf.Crm.Services.Web;

/// <summary>Neue Fotos für die Website: Datei in den Medienspeicher, Eintrag in die Mediathek.</summary>
public class WebAblage(ApplicationDbContext db, IStorageService speicher)
{
    public async Task<MediaAsset> HochladenAsync(IFormFile foto, string? alt, CancellationToken ct)
    {
        string url;
        await using (var s = foto.OpenReadStream()) url = await speicher.SaveAsync(s, "foto.jpg", "image/jpeg", ct);
        var name = Path.GetFileName(foto.FileName);
        var medium = new MediaAsset { Url = url, FileName = name.Length > 260 ? name[^260..] : name, ContentType = "image/jpeg", SizeBytes = foto.Length, Alt = alt };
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

    /// <summary>Der Browser verkleinert jedes Foto und schickt JPEG, damit gehen auch GPS-Daten verloren. Anderes wird abgelehnt.</summary>
    public static async Task<bool> IstJpegAsync(IFormFile? f, CancellationToken ct)
    {
        if (f is null || f.Length is < 1000 or > 10 * 1024 * 1024) return false;
        var k = new byte[3];
        await using var s = f.OpenReadStream();
        return await s.ReadAtLeastAsync(k, 3, false, ct) == 3 && k[0] == 0xFF && k[1] == 0xD8 && k[2] == 0xFF;
    }
}
