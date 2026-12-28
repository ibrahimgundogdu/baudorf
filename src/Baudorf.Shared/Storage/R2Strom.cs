using Amazon.S3;
using Amazon.S3.Model;

namespace Baudorf.Shared.Storage;

/// <summary>Datei in R2 als Stream mit wählbarer Stelle: geladen wird erst beim Lesen und nur ab dort.</summary>
internal sealed class R2Strom(IAmazonS3 s3, string bucket, string key, long laenge) : Stream
{
    private GetObjectResponse? _teil;
    private long _stelle;

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => laenge;
    public override long Position { get => _stelle; set => Seek(value, SeekOrigin.Begin); }

    public override long Seek(long offset, SeekOrigin origin)
    {
        var neu = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => _stelle + offset, _ => laenge + offset };
        ArgumentOutOfRangeException.ThrowIfNegative(neu, nameof(offset));
        if (neu != _stelle) Schliessen();
        return _stelle = neu;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_stelle >= laenge || buffer.Length == 0) return 0;
        _teil ??= await s3.GetObjectAsync(new GetObjectRequest { BucketName = bucket, Key = key, ByteRange = new ByteRange(_stelle, laenge - 1) }, cancellationToken);
        var n = await _teil.ResponseStream.ReadAsync(buffer, cancellationToken);
        _stelle += n;
        return n;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    private void Schliessen()
    {
        _teil?.Dispose();
        _teil = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Schliessen();
        base.Dispose(disposing);
    }

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
