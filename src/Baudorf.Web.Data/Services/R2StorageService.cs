using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Baudorf.Shared.Storage;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;

namespace Baudorf.Web.Services;

/// <summary>
/// Medienspeicher in Cloudflare R2 (eigener, öffentlich lesbarer Bucket von baudorf.de).
/// Objektschlüssel: "[Praefix/]uploads/&lt;name&gt;", öffentliche URL: "{MedienUrl}/{Schlüssel}".
/// Hochgeladene Dateien sind dieselben, die bisher unter wwwroot/uploads lagen, also öffentlich;
/// vertrauliche Off-Market-Medien werden wie bisher nur nicht verlinkt (Gating in den Views).
/// </summary>
public sealed class R2StorageService : IStorageService, IDisposable
{
    private static readonly FileExtensionContentTypeProvider Types = new();
    private const string CacheControl = "public, max-age=3600";

    private readonly AmazonS3Client _s3;
    private readonly R2Options _o;
    private readonly string _medienUrl;
    private readonly string _prefix;
    private readonly ILogger<R2StorageService> _logger;

    public R2StorageService(R2Options options, string medienUrl, ILogger<R2StorageService> logger)
    {
        _o = options;
        _medienUrl = medienUrl.TrimEnd('/');
        _prefix = string.IsNullOrWhiteSpace(options.Praefix) ? "" : options.Praefix.Trim('/') + "/";
        _logger = logger;
        _s3 = R2Speicher.ClientErstellen(options);
    }

    /// <summary>Schlüssel für eine Datei unter uploads/ (relativer Pfad wie "video/hero01.mp4").</summary>
    public string KeyFor(string relativeUnderUploads) =>
        _prefix + StorageRules.UploadsFolder + "/" + Schluessel.Pruefen(relativeUnderUploads);

    public string UrlFor(string key) => $"{_medienUrl}/{key}";

    public bool IsOwnUrl(string? url) => KeyFromUrl(url) is not null;

    /// <summary>URL (eigene Mediendomain oder alter Pfad "/uploads/...") in Objektschlüssel übersetzen.</summary>
    private string? KeyFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var u = url.Split('?')[0];
        string rest;
        if (u.StartsWith(_medienUrl + "/", StringComparison.OrdinalIgnoreCase)) rest = u[(_medienUrl.Length + 1)..];
        else if (u.StartsWith("/")) rest = _prefix + u.TrimStart('/');
        else return null;

        rest = Uri.UnescapeDataString(rest);
        if (!rest.StartsWith(_prefix + StorageRules.UploadsFolder + "/", StringComparison.OrdinalIgnoreCase)) return null;
        try { return Schluessel.Pruefen(rest); }
        catch (ArgumentException) { return null; }
    }

    private static string TypeOf(string name, string? given = null)
    {
        if (!string.IsNullOrWhiteSpace(given) && given != "application/octet-stream") return given;
        return Types.TryGetContentType(name, out var t) ? t : "application/octet-stream";
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct = default) =>
        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _o.Bucket, Key = key, InputStream = content, ContentType = TypeOf(key, contentType),
            Headers = { CacheControl = CacheControl }, DisablePayloadSigning = true, AutoCloseStream = false,
        }, ct);

    public async Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        var key = KeyFor(StorageRules.NewFileName(fileName));
        await PutAsync(key, content, contentType, ct);
        _logger.LogInformation("Stored upload {Key} in R2", key);
        return UrlFor(key);
    }

    public async Task DeleteAsync(string url, CancellationToken ct = default)
    {
        var key = KeyFromUrl(url);
        if (key is null) return;
        await _s3.DeleteObjectAsync(_o.Bucket, key, ct);
        _logger.LogInformation("Deleted upload {Key} from R2", key);
    }

    public async Task ReplaceAsync(string url, Stream content, CancellationToken ct = default)
    {
        var key = KeyFromUrl(url) ?? throw new InvalidOperationException("Ungültige Ziel-URL.");
        await PutAsync(key, content, TypeOf(key), ct);
        _logger.LogInformation("Replaced upload {Key} in R2", key);
    }

    public async Task<bool> ExistsAsync(string url, CancellationToken ct = default)
    {
        var key = KeyFromUrl(url);
        return key is not null && await SizeOfAsync(key, ct) is not null;
    }

    /// <summary>Größe des Objekts oder null, wenn es nicht existiert.</summary>
    public async Task<long?> SizeOfAsync(string key, CancellationToken ct = default)
    {
        try { return (await _s3.GetObjectMetadataAsync(_o.Bucket, key, ct)).ContentLength; }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public async Task<IReadOnlyList<StoredMedia>> ListAllAsync(CancellationToken ct = default)
    {
        var result = new List<StoredMedia>();
        var req = new ListObjectsV2Request { BucketName = _o.Bucket, Prefix = _prefix + StorageRules.UploadsFolder + "/" };
        ListObjectsV2Response resp;
        do
        {
            resp = await _s3.ListObjectsV2Async(req, ct);
            foreach (var o in resp.S3Objects ?? [])
            {
                if (!StorageRules.IsMedia(o.Key)) continue;
                result.Add(new StoredMedia(UrlFor(o.Key), o.LastModified ?? DateTime.UtcNow, o.Size ?? 0));
            }
            req.ContinuationToken = resp.NextContinuationToken;
        } while (resp.IsTruncated == true);
        return result;
    }

    public void Dispose() => _s3.Dispose();
}
