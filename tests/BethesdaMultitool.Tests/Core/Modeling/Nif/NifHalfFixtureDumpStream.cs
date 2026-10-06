namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Caps the tiny source-document dump before every write can grow its owned buffer.</summary>
internal sealed class NifHalfFixtureDumpStream : Stream
{
    private const int MaximumBytes = 4 * 1024 * 1024;
    private readonly MemoryStream _inner = new();

    /// <inheritdoc />
    public override bool CanRead => false;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => _inner.CanWrite;

    /// <inheritdoc />
    public override long Length => _inner.Length;

    /// <inheritdoc />
    public override long Position { get => _inner.Position; set => throw new NotSupportedException(); }

    /// <summary>Copies the already bounded complete source dump.</summary>
    internal byte[] CopyContent() => _inner.ToArray();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length > MaximumBytes - _inner.Length)
        {
            throw new InvalidDataException("Fixture source dump exceeds 4 MiB.");
        }
        _inner.Write(buffer);
    }

    /// <inheritdoc />
    public override void Flush() => _inner.Flush();

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }
        base.Dispose(disposing);
    }
}
