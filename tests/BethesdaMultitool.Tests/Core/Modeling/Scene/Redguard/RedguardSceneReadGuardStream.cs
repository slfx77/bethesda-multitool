namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>A borrowed source that rejects forbidden payload reads or cancels after the first read.</summary>
internal sealed class RedguardSceneReadGuardStream : MemoryStream
{
    private readonly long _forbiddenStart;
    private readonly long _forbiddenEnd;
    private readonly CancellationTokenSource? _cancellation;
    private readonly bool _seekable;

    /// <summary>Creates a guard over literal bytes; a negative interval disables the payload guard.</summary>
    internal RedguardSceneReadGuardStream(byte[] bytes, long forbiddenStart, long forbiddenEnd,
        CancellationTokenSource? cancellation = null, bool seekable = true) : base(bytes)
    {
        _forbiddenStart = forbiddenStart;
        _forbiddenEnd = forbiddenEnd;
        _cancellation = cancellation;
        _seekable = seekable;
    }

    /// <inheritdoc />
    public override bool CanSeek => _seekable && base.CanSeek;

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (_forbiddenStart >= 0 && Position < _forbiddenEnd && Position + buffer.Length > _forbiddenStart)
        {
            throw new InvalidOperationException("A payload was read before bounded directory admission.");
        }

        // MemoryStream's Span fallback for subclasses may call the virtual array overload.
        // Use its nonvirtual base array implementation to avoid recursing through this guard.
        var temporary = new byte[Math.Min(buffer.Length, 65536)];
        var read = base.Read(temporary, 0, temporary.Length);
        temporary.AsSpan(0, read).CopyTo(buffer);
        _cancellation?.Cancel();
        return read;
    }
}
