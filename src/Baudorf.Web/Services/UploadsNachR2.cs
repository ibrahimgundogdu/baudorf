using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Baudorf.Web.Services;

/// <summary>
/// Einmaliger Umzug: lädt alle Dateien aus wwwroot/uploads in den R2-Bucket und schreibt
/// alle Verweise "/uploads/..." in der Datenbank (auch in HTML-Texten) auf die Mediendomain um.
/// Mehrfach ausführbar: vorhandene Objekte gleicher Größe werden übersprungen, bereits
/// umgeschriebene URLs bleiben unverändert.
/// Aufruf: dotnet Baudorf.Web.dll --uploads-nach-r2 [--dry-run]
/// </summary>
public static class UploadsNachR2
{
    // Relativer Verweis: "/uploads/" am Anfang oder nach einem Zeichen, das nicht zu einer URL gehört
    // (Anführungszeichen, Klammer, Leerzeichen, "=", ","). Absolute URLs bleiben so unberührt.
    private const string RelativMuster = "(^|[^A-Za-z0-9._~%/-])/uploads/";
    private const string EigeneDomainMuster = "https?://(www\\.)?baudorf\\.de/uploads/";

    // Protokoll- und Weiterleitungstabellen werden nicht umgeschrieben.
    private static readonly Type[] Ausgenommen =
        [typeof(NotFoundHit), typeof(Redirect), typeof(LoginEvent), typeof(PropertyView), typeof(ConsentLog), typeof(WhatsAppClick)];

    public static async Task<int> RunAsync(IServiceProvider services, IWebHostEnvironment env, bool dryRun)
    {
        using var scope = services.CreateScope();
        if (scope.ServiceProvider.GetRequiredService<IStorageService>() is not R2StorageService r2)
        {
            Console.Error.WriteLine("R2 ist nicht konfiguriert (R2__AccountId, R2__AccessKeyId, R2__SecretAccessKey, R2__Bucket, Site__MedienUrl).");
            return 1;
        }
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var modus = dryRun ? "Probelauf (keine Änderungen)" : "Ausführung";
        Console.WriteLine($"Uploads nach R2: {modus}");

        // 1) Dateien hochladen
        var wurzel = Path.Combine(env.WebRootPath, StorageRules.UploadsFolder);
        int neu = 0, vorhanden = 0, fehler = 0;
        if (Directory.Exists(wurzel))
        {
            foreach (var pfad in Directory.EnumerateFiles(wurzel, "*", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(pfad);
                if (name.StartsWith('.')) continue;
                var rel = Path.GetRelativePath(wurzel, pfad).Replace(Path.DirectorySeparatorChar, '/');
                var key = r2.KeyFor(rel);
                var groesse = new FileInfo(pfad).Length;
                try
                {
                    if (await r2.SizeOfAsync(key) == groesse) { vorhanden++; continue; }
                    if (!dryRun)
                    {
                        await using var f = File.OpenRead(pfad);
                        await r2.PutAsync(key, f, "");
                    }
                    neu++;
                    Console.WriteLine($"  {(dryRun ? "würde hochladen" : "hochgeladen")}: {key} ({groesse / 1024} KB)");
                }
                catch (Exception e)
                {
                    fehler++;
                    Console.Error.WriteLine($"  Fehler bei {key}: {e.Message}");
                }
            }
        }
        Console.WriteLine($"Dateien: {neu} {(dryRun ? "zu laden" : "geladen")}, {vorhanden} schon in R2, {fehler} Fehler.");
        if (fehler > 0)
        {
            Console.Error.WriteLine("Abbruch: Datenbank wird erst umgeschrieben, wenn alle Dateien in R2 sind.");
            return 1;
        }

        // 2) Verweise in der Datenbank umschreiben (alle Textspalten außer Identity und Protokollen)
        var ziel = r2.UrlFor(r2.KeyFor("x"))[..^1]; // ".../uploads/"
        var summe = 0;
        foreach (var et in db.Model.GetEntityTypes())
        {
            if (Ausgenommen.Contains(et.ClrType)) continue;
            var tabelle = et.GetTableName();
            if (tabelle is null || tabelle.StartsWith("AspNet", StringComparison.Ordinal)) continue;
            var store = StoreObjectIdentifier.Table(tabelle, et.GetSchema());
            var tab = et.GetSchema() is { } s ? $"\"{s}\".\"{tabelle}\"" : $"\"{tabelle}\"";

            foreach (var p in et.GetProperties().Where(p => p.ClrType == typeof(string)))
            {
                var spalte = p.GetColumnName(store);
                if (spalte is null) continue;
                var c = $"\"{spalte}\"";
                var wo = $"{c} ~ '{RelativMuster}' OR {c} ~ '{EigeneDomainMuster}'";
                // Tabellen- und Spaltennamen stammen aus dem EF-Modell, die Ziel-URL geht als Parameter.
                int n;
                if (dryRun)
                {
                    var zaehlen = "SELECT count(*)::int AS \"Value\" FROM " + tab + " WHERE " + wo;
                    n = await db.Database.SqlQueryRaw<int>(zaehlen).SingleAsync();
                }
                else
                {
                    var update = "UPDATE " + tab + " SET " + c + " = regexp_replace(regexp_replace(" + c + ", '" + RelativMuster
                                 + "', '\\1' || {0}, 'g'), '" + EigeneDomainMuster + "', {0}, 'g') WHERE " + wo;
                    n = await db.Database.ExecuteSqlRawAsync(update, ziel);
                }
                if (n > 0) Console.WriteLine($"  {tabelle}.{spalte}: {n} Zeile(n) {(dryRun ? "betroffen" : "umgeschrieben")}");
                summe += n;
            }
        }
        Console.WriteLine($"Datenbank: {summe} Zeile(n) {(dryRun ? "würden umgeschrieben" : "umgeschrieben")}. Ziel: {ziel}");
        return 0;
    }
}
