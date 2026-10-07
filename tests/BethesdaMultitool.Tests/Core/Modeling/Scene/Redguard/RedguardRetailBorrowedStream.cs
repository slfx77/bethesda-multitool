namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>A non-owning retail stream guard proving that unselected payloads stay unread and cancellation restores position.</summary>
internal sealed class RedguardRetailBorrowedStream(Stream source, long forbiddenStart, long forbiddenLength,
    CancellationTokenSource? cancelAfterRead = null) : Stream
{
    /// <summary>Records an attempted ownership violation without disposing the caller's retail stream.</summary>
    internal bool WasDisposed { get; private set; }

    /// <inheritdoc />
    public override bool CanRead => source.CanRead;
    /// <inheritdoc />
    public override bool CanSeek => source.CanSeek;
    /// <inheritdoc />
    public override bool CanWrite => false;
    /// <inheritdoc />
    public override long Length => source.Length;
    /// <inheritdoc />
    public override long Position { get => source.Position; set => source.Position = value; }
    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (Position < forbiddenStart + forbiddenLength && Position + buffer.Length > forbiddenStart)
            throw new InvalidOperationException("An unselected retail ROB payload was read.");
        var read = source.Read(buffer);
        cancelAfterRead?.Cancel();
        return read;
    }
    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => source.Seek(offset, origin);
    /// <inheritdoc />
    public override void Flush() { }
    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();
    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <summary>Tracks wrapper disposal; the underlying source always remains owned by the test caller.</summary>
    protected override void Dispose(bool disposing)
    {
        WasDisposed = true;
        base.Dispose(disposing);
    }
}
