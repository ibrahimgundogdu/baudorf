using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Baudorf.Auth.Services;

/// <summary>
/// Signatur- und Verschlüsselungszertifikate für OpenIddict. Werden beim ersten Start
/// selbst erzeugt und als PFX im Schlüsselordner abgelegt (NICHT im Repo, NICHT im Deploy-Ordner
/// überschreiben). Gehen sie verloren, werden alle ausgestellten Tokens ungültig → Nutzer melden
/// sich einfach neu an; kein Datenverlust. Ordner deshalb mitsichern (Backup).
/// </summary>
public static class CertificateStore
{
    public static X509Certificate2 LoadOrCreate(string directory, string name, X509KeyUsageFlags usage, string? password)
    {
        var path = Path.Combine(directory, $"{name}.pfx");
        var flags = OperatingSystem.IsWindows()
            ? X509KeyStorageFlags.UserKeySet
            : X509KeyStorageFlags.EphemeralKeySet;

        if (File.Exists(path))
            return X509CertificateLoader.LoadPkcs12FromFile(path, password, flags);

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN=Baudorf ID {name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(10));

        File.WriteAllBytes(path, cert.Export(X509ContentType.Pfx, password));
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        return X509CertificateLoader.LoadPkcs12FromFile(path, password, flags);
    }
}
