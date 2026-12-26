using Baudorf.Crm.Models;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Storage;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services.Care;

/// <summary>Dokumente im privaten Speicher ablegen und löschen.</summary>
public class CareDokumente(PcDbContext db, IDateiSpeicher speicher, ILogger<CareDokumente> logger)
{
    public const int MaxBytes = 15 * 1024 * 1024;

    public static string? Kuerzen(string? s, int max)
    {
        s = s is null ? null : new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length <= max ? s : s[..max].TrimEnd();
    }

    /// <summary>Prüft und speichert die Datei. Das Dokument ist danach vorgemerkt, gespeichert wird mit dem nächsten SaveChanges.</summary>
    public async Task<Dokument> AblegenAsync(int objektId, IFormFile? datei, string? titel, string kategorie, bool sichtbar, CancellationToken ct)
    {
        if (!DokumentKategorien.Alle.Contains(kategorie) || kategorie == DokumentKategorien.VonIhnen) throw new CareEingabeException("Bitte eine Kategorie wählen.");
        if (datei is null || datei.Length == 0 || datei.Length > MaxBytes || await BerichtService.TypAsync(datei) is not { } typ || typ.Endung == ".webp")
            throw new CareEingabeException("Bitte eine PDF-, JPG- oder PNG-Datei bis 15 MB wählen.");
        await using var s = datei.OpenReadStream();
        var pfad = await speicher.SpeichernAsync(s, $"objekte/{objektId}/dokumente/{Guid.NewGuid():N}{typ.Endung}", typ.Typ, ct);
        var d = new Dokument
        {
            ObjektId = objektId, Titel = Kuerzen(titel, 160) ?? Kuerzen(Path.GetFileNameWithoutExtension(datei.FileName), 160) ?? kategorie,
            Kategorie = kategorie, Pfad = pfad, ContentType = typ.Typ, Groesse = datei.Length, Veroeffentlicht = sichtbar,
        };
        db.Dokumente.Add(d);
        return d;
    }

    /// <summary>Angebote zu einem Hinweis gehören zum Bericht und werden nur dort geändert.</summary>
    public Task<bool> IstAngebotAsync(int id) => db.Hinweise.AnyAsync(h => h.AngebotDokumentId == id);

    public async Task LoeschenAsync(Dokument d)
    {
        db.Dokumente.Remove(d);
        await db.SaveChangesAsync();
        try { await speicher.LoeschenAsync(d.Pfad); }
        catch (Exception e) { logger.LogWarning(e, "Datei {Pfad} konnte nicht gelöscht werden.", d.Pfad); }
    }
}

public static class CareAbfragen
{
    public static async Task<List<CareObjektWahl>> WahlAsync(this PcDbContext db) =>
        await db.Objekte.AsNoTracking().OrderByDescending(o => o.Aktiv).ThenBy(o => o.Ort).ThenBy(o => o.Id)
            .Select(o => new CareObjektWahl(o.Id, o.Bezeichnung + ", " + o.Ort, o.Aktiv)).ToListAsync();
}
