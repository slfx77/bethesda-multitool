namespace BethesdaMultitool.Core.Formats.DiscImage;

/// <summary>
///     A read-only, seekable <see cref="Stream" /> over one file of a disc image whose sectors carry no subheaders (a plain
///     <c>.iso</c>, a DVD-shaped <c>.chd</c>), read where the file lies: byte <c>p</c> of the stream is byte
///     <c>p mod 2,048</c> of sector <c>ExtentLba + p / 2,048</c>, exactly the bytes <see cref="DiscImageBackend.Extract" />
///     copies out, read only when asked for (<see cref="DiscImageBackend.ReadFileAt" />). Made by
///     <see cref="DiscImageBackend.OpenRead" />.
/// </summary>
/// <remarks>
///     <para>
///         An ISO 9660 file is one extent of whole sectors, so a window reads the same bytes an extraction writes; the
///         part of the last sector past the file's size is never returned (a read stops at <see cref="Length" />). A
///         retail Oblivion PSP pack is 216,336,504 bytes, and its readers need its tables and one entry at a time.
///     </para>
///     <para>
///         Each stream keeps its own position, and the backend serialises the sector reads, so streams over one image may
///         be read from several threads, one stream per thread. The stream does not own the backend: dispose every
///         stream before the backend, which closes the image.
///     </para>
/// </remarks>
internal sealed class DiscImageFileStream : Stream
{
    private readonly DiscImageBackend _backend;
    private readonly DiscFileEntry _file;
    private bool _disposed;
    private long _position;

    /// <summary>Opens the window over <paramref name="file" />, positioned at its first byte.</summary>
    /// <param name="backend">The image the file belongs to; it must have no raw sectors.</param>
    /// <param name="file">A file of the image's filesystem.</param>
    internal DiscImageFileStream(DiscImageBackend backend, DiscFileEntry file)
    {
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(file);
        _backend = backend;
        _file = file;
    }

    /// <inheritdoc />
    public override bool CanRead => !_disposed;

    /// <inheritdoc />
    public override bool CanSeek => !_disposed;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <summary>The file's size.</summary>
    public override long Length => _file.Size;

    /// <inheritdoc />
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.IsEmpty || _position >= _file.Size)
        {
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, _file.Size - _position);
        _backend.ReadFileAt(_file, _position, buffer[..count]);
        _position += count;
        return count;
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _file.Size + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };
        if (target < 0)
        {
            throw new IOException("Cannot seek before the start of the file.");
        }

        _position = target;
        return _position;
    }

    /// <inheritdoc />
    public override void Flush()
    {
        // Read-only: nothing is ever buffered for writing.
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException("A file of a disc image is read-only.");
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("A file of a disc image is read-only.");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        _disposed = true;
        base.Dispose(disposing);
    }
}
