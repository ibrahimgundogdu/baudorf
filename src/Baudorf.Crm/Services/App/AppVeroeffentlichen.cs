using System.Text.Json;

namespace Baudorf.Crm.Services.App;

/// <summary>
/// Befehl auf dem Server für eine neue Version der App. Die Angaben stehen in einer JSON-Datei:
/// { "code": 6, "name": "1.5.0", "neuDe": ["…"], "neuEn": ["…"] }
/// </summary>
public static class AppVeroeffentlichen
{
    private sealed record Angaben(int Code, string Name, string[] NeuDe, string[] NeuEn);

    public static async Task<int> AusfuehrenAsync(IServiceProvider dienste, string[] args)
    {
        if (args is not [var apk, var json] || !File.Exists(apk) || !File.Exists(json))
        {
            Console.Error.WriteLine("Aufruf: app-version <datei.apk> <angaben.json>");
            return 2;
        }
        var a = JsonSerializer.Deserialize<Angaben>(await File.ReadAllTextAsync(json), JsonSerializerOptions.Web)!;
        using var scope = dienste.CreateScope();
        await using var datei = File.OpenRead(apk);
        try
        {
            var v = await scope.ServiceProvider.GetRequiredService<TelefonDienst>().VeroeffentlichenAsync(datei, a.Code, a.Name, a.NeuDe ?? [], a.NeuEn ?? []);
            Console.WriteLine($"Version {v.Name} ({v.Code}) veröffentlicht: {v.Groesse} Bytes, SHA-256 {v.Sha256}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
