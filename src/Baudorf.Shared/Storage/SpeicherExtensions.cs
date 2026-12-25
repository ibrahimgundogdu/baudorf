using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Baudorf.Shared.Storage;

public static class SpeicherExtensions
{
    /// <summary>
    /// Registriert <see cref="IDateiSpeicher"/>: R2, wenn der Abschnitt <paramref name="abschnitt"/> vollständig ist,
    /// sonst ein lokaler Ordner. Mit <paramref name="r2Pflicht"/> (Produktion) wird ohne R2 nicht gestartet.
    /// </summary>
    public static IServiceCollection AddDateiSpeicher(this IServiceCollection services, IConfiguration config,
        string lokalerOrdner, bool r2Pflicht, string abschnitt = "R2")
    {
        var o = config.GetSection(abschnitt).Get<R2Options>() ?? new R2Options();
        if (o.Konfiguriert) services.AddSingleton<IDateiSpeicher>(new R2Speicher(o));
        else if (r2Pflicht) throw new InvalidOperationException($"R2 ist nicht konfiguriert ({abschnitt}__AccountId, __AccessKeyId, __SecretAccessKey, __Bucket).");
        else services.AddSingleton<IDateiSpeicher>(new LokalerSpeicher(lokalerOrdner));
        return services;
    }
}
