using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using BethesdaMultitool.Core.Formats.Zip;

namespace BethesdaMultitool.Core.Imaging;

/// <summary>
///     Writes an 8-bit RGBA image as a PNG (color type 6) row strip by row strip, so an image of any size streams through
///     a bounded buffer (design section 10, P7): the signature, <c>IHDR</c>, <c>IDAT</c> chunks of at most
///     <see cref="MaximumChunkBytes" /> fed by the strips, and <c>IEND</c>, each chunk closed by its CRC-32
///     (<see cref="PkZipParser.ComputeCrc32" />), as <see cref="TruecolorPngEncoder" /> writes them.
/// </summary>
/// <remarks>
///     <para>
///         <b>Filters.</b> Filter None, as <see cref="TruecolorPngEncoder" /> measured on dithered textures, except filter
///         Up (2) for a row byte-identical to the row above (DR9): at 128 pixels a voxel every second row repeats, and a
///         64-voxel level's row is then 32,769 bytes, beyond deflate's 32 KiB window, so filter None could not reach the
///         repeat while Up turns it into zeros. The first row has no row above it and is always None.
///     </para>
///     <para>
///         <b>Compression.</b> <see cref="CompressionLevel.Fastest" /> above <see cref="FastestAbovePixels" /> pixels,
///         <see cref="CompressionLevel.Optimal" /> otherwise; one zlib stream for the whole image.
///     </para>
/// </remarks>
internal sealed class TruecolorPngStreamWriter : IDisposable
{
    /// <summary>The most data bytes one <c>IDAT</c> chunk carries.</summary>
    public const int MaximumChunkBytes = 1024 * 1024;

    /// <summary>The pixel count above which the image is compressed at the fastest level.</summary>
    public const long FastestAbovePixels = 16L * 1024 * 1024;

    /// <summary>PNG filter type None.</summary>
    public const byte FilterNone = 0;

    /// <summary>PNG filter type Up.</summary>
    public const byte FilterUp = 2;

    private const int BytesPerPixel = 4;

    private readonly IdatStream _chunks;
    private readonly byte[] _filtered;
    private readonly int _height;
    private readonly byte[] _previous;
    private readonly int _rowBytes;
    private readonly ZLibStream _zlib;
    private bool _completed;
    private bool _disposed;
    private int _rowsWritten;

    /// <summary>Writes the signature and <c>IHDR</c> and opens the image data.</summary>
    /// <param name="output">The stream the PNG is written to; left open.</param>
    /// <param name="width">The positive width in pixels.</param>
    /// <param name="height">The positive height in pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">A side is not positive or a row exceeds the array limit.</exception>
    public TruecolorPngStreamWriter(Stream output, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, (int.MaxValue - 1) / BytesPerPixel);
        _height = height;
        _rowBytes = width * BytesPerPixel;
        _previous = new byte[_rowBytes];
        _filtered = new byte[_rowBytes + 1];
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = TruecolorPngEncoder.BitDepth;
        header[9] = TruecolorPngEncoder.RgbaColorType;
        output.Write(Signature);
        WriteChunk(output, "IHDR"u8, header);
        _chunks = new IdatStream(output);
        _zlib = new ZLibStream(_chunks,
            (long)width * height > FastestAbovePixels ? CompressionLevel.Fastest : CompressionLevel.Optimal,
            leaveOpen: true);
    }

    /// <summary>The 8-byte PNG signature.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Appends whole rows, top to bottom (see the type remarks for the filter each row takes).</summary>
    /// <param name="rows">Straight RGBA rows, row-major, a whole number of rows.</param>
    /// <exception cref="ArgumentException">The bytes are not whole rows.</exception>
    /// <exception cref="InvalidOperationException">More rows than the image holds, or the image is complete.</exception>
    public void WriteRows(ReadOnlySpan<byte> rows)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed)
        {
            throw new InvalidOperationException("The PNG is complete.");
        }

        if (rows.Length % _rowBytes != 0)
        {
            throw new ArgumentException("The bytes are not whole rows.", nameof(rows));
        }

        var count = rows.Length / _rowBytes;
        if (_rowsWritten + count > _height)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The image holds {_height} rows; {_rowsWritten + count} were written."));
        }

        for (var row = 0; row < count; row++)
        {
            var source = rows.Slice(row * _rowBytes, _rowBytes);
            if (_rowsWritten > 0 && source.SequenceEqual(_previous))
            {
                _filtered[0] = FilterUp;
                Array.Clear(_filtered, 1, _rowBytes);
            }
            else
            {
                _filtered[0] = FilterNone;
                source.CopyTo(_filtered.AsSpan(1));
            }

            _zlib.Write(_filtered, 0, _filtered.Length);
            source.CopyTo(_previous);
            _rowsWritten++;
        }
    }

    /// <summary>Ends the image data, writes the last <c>IDAT</c> and <c>IEND</c>.</summary>
    /// <exception cref="InvalidOperationException">Fewer rows were written than the image holds.</exception>
    public void Complete()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed)
        {
            return;
        }

        if (_rowsWritten != _height)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The image holds {_height} rows; only {_rowsWritten} were written."));
        }

        _zlib.Dispose();
        _chunks.FlushChunk();
        WriteChunk(_chunks.Output, "IEND"u8, ReadOnlySpan<byte>.Empty);
        _completed = true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _zlib.Dispose();
        _chunks.Dispose();
    }

    /// <summary>Writes one chunk: big-endian length, type, data, and the CRC-32 of type and data.</summary>
    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var body = new byte[4 + data.Length];
        type.CopyTo(body);
        data.CopyTo(body.AsSpan(4));
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        output.Write(word);
        output.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(word, PkZipParser.ComputeCrc32(body));
        output.Write(word);
    }

    /// <summary>A write-only stream that cuts the zlib stream into <c>IDAT</c> chunks of at most the maximum size.</summary>
    private sealed class IdatStream(Stream output) : Stream
    {
        private readonly byte[] _buffer = new byte[MaximumChunkBytes];
        private int _count;

        public Stream Output { get; } = output;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                var take = Math.Min(buffer.Length, _buffer.Length - _count);
                buffer[..take].CopyTo(_buffer.AsSpan(_count));
                _count += take;
                buffer = buffer[take..];
                if (_count == _buffer.Length)
                {
                    FlushChunk();
                }
            }
        }

        /// <summary>Writes the buffered bytes as one <c>IDAT</c> chunk, when there are any.</summary>
        public void FlushChunk()
        {
            if (_count == 0)
            {
                return;
            }

            WriteChunk(Output, "IDAT"u8, _buffer.AsSpan(0, _count));
            _count = 0;
        }

        public override void Flush()
        {
            // Chunks are cut by size and at the end of the image, never by a zlib flush.
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }
}
