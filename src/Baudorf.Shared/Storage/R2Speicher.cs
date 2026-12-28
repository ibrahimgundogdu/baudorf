using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace Baudorf.Shared.Storage;

/// <summary>Zugangsdaten für einen Cloudflare-R2-Bucket. Secrets nur über Umgebungsvariablen (z. B. R2__SecretAccessKey).</summary>
public class R2Options
{
    public string AccountId { get; set; } = "";
    public string AccessKeyId { get; set; } = "";
    public string SecretAccessKey { get; set; } = "";
    public string Bucket { get; set; } = "";
    /// <summary>Präfix innerhalb des Buckets, z. B. "propertycare/privat".</summary>
    public string Praefix { get; set; } = "";

    public bool Konfiguriert => !string.IsNullOrWhiteSpace(AccountId) && !string.IsNullOrWhiteSpace(AccessKeyId)
                               && !string.IsNullOrWhiteSpace(SecretAccessKey) && !string.IsNullOrWhiteSpace(Bucket);
}

/// <summary>Cloudflare R2 über die S3-API. Der Bucket bleibt privat; ausgeliefert wird über die Anwendung.</summary>
public sealed class R2Speicher : IDateiSpeicher, IDisposable
{
    private readonly AmazonS3Client _s3;
    private readonly R2Options _o;

    public R2Speicher(R2Options o)
    {
        _o = o;
        _s3 = ClientErstellen(o);
    }

    /// <summary>S3-Client für R2 mit den nötigen Einstellungen (auch für Anwendungen mit eigener Speicherlogik).</summary>
    public static AmazonS3Client ClientErstellen(R2Options o) =>
        new(new BasicAWSCredentials(o.AccessKeyId, o.SecretAccessKey), new AmazonS3Config
        {
            ServiceURL = $"https://{o.AccountId}.r2.cloudflarestorage.com",
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
            // R2 unterstützt die neuen Standard-Prüfsummen des SDK nicht vollständig
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        });

    private string Key(string schluessel)
    {
        var s = Schluessel.Pruefen(schluessel);
        return string.IsNullOrWhiteSpace(_o.Praefix) ? s : _o.Praefix.Trim('/') + "/" + s;
    }

    public async Task<string> SpeichernAsync(Stream inhalt, string schluessel, string contentType, CancellationToken ct = default)
    {
        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _o.Bucket, Key = Key(schluessel), InputStream = inhalt,
            ContentType = contentType, DisablePayloadSigning = true, AutoCloseStream = false,
        }, ct);
        return Schluessel.Pruefen(schluessel);
    }

    public async Task<GespeicherteDatei?> OeffnenAsync(string schluessel, CancellationToken ct = default)
    {
        try
        {
            var r = await _s3.GetObjectAsync(_o.Bucket, Key(schluessel), ct);
            return new GespeicherteDatei(r.ResponseStream, r.Headers.ContentType ?? "application/octet-stream", r.Headers.ContentLength);
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public async Task<GespeicherteDatei?> OeffnenSuchbarAsync(string schluessel, CancellationToken ct = default)
    {
        try
        {
            var m = await _s3.GetObjectMetadataAsync(_o.Bucket, Key(schluessel), ct);
            return new GespeicherteDatei(new R2Strom(_s3, _o.Bucket, Key(schluessel), m.ContentLength), m.Headers.ContentType ?? "application/octet-stream", m.ContentLength);
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public async Task LoeschenAsync(string schluessel, CancellationToken ct = default) =>
        await _s3.DeleteObjectAsync(_o.Bucket, Key(schluessel), ct);

    public void Dispose() => _s3.Dispose();
}
