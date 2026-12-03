namespace BethesdaMultitool.Core.Formats.InstallShield;

/// <summary>
///     A read-only, seekable view of one file of an InstallShield 6/9 set. A compressed file is located by chunk:
///     every chunk but the last inflates to 32,768 bytes (measured on the Morrowind and Oblivion discs), so byte p
///     lies in chunk p / 32,768. The chunk index (each chunk's stored position) is walked lazily, one 2-byte read per
///     chunk, up to the chunk a read needs; one decoded chunk is cached. The MD5 cannot be checked under random
///     access; each chunk's size is. A read returns at most the rest of one chunk. Not thread-safe: one stream per
///     caller, as <c>IArchiveBackend.OpenRead</c> documents.
/// </summary>
internal sealed class InstallShieldSetStream : Stream
{
    private readonly byte[] _chunk;
    private readonly List<long> _chunkStarts = [];
    private readonly long[]? _indexedStarts;
    private readonly InstallShieldSet.StoredReader _stored;
    private readonly byte[] _storedChunk;
    private int _chunkIndex = -1;
    private bool _disposed;
    private readonly IDisposable? _owner;
    private int _chunkLength;
    private long _nextChunkStart;
    private long _position;

    internal InstallShieldSetStream(InstallShieldSet.StoredReader stored, long[]? indexedStarts = null, IDisposable? owner = null)
    {
        ArgumentNullException.ThrowIfNull(stored);
        _stored = stored;
        _owner = owner;
        _indexedStarts = indexedStarts;
        Length = stored.File.ExpandedSize;
        var compressed = stored.File.IsCompressed;
        _storedChunk = compressed ? new byte[ushort.MaxValue] : Array.Empty<byte>();
        _chunk = compressed ? new byte[InstallShieldSet.ChunkSize] : Array.Empty<byte>();
    }

    public override bool CanRead => !_disposed;

    public override bool CanSeek => !_disposed;

    public override bool CanWrite => false;

    /// <summary>The expanded size of the file.</summary>
    public override long Length { get; }

    public override long Position
    {
        get => _position;
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.Length == 0 || _position >= Length)
        {
            return 0;
        }

        if (!_stored.File.IsCompressed)
        {
            var stored = (int)Math.Min(buffer.Length, Length - _position);
            _stored.Read(_position, buffer[..stored]);
            _position += stored;
            return stored;
        }

        var index = (int)(_position / InstallShieldSet.ChunkSize);
        LoadChunk(index);
        var within = (int)(_position - ((long)index * InstallShieldSet.ChunkSize));
        var count = Math.Min(buffer.Length, _chunkLength - within);
        _chunk.AsSpan(within, count).CopyTo(buffer);
        _position += count;
        return count;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        if (target < 0)
        {
            throw new IOException("An attempt was made to move the position before the beginning of the stream.");
        }

        _position = target;
        return _position;
    }

    public override void Flush()
    {
    }

    /// <summary>Marks the stream disposed: a later read, seek or position change throws, as Stream requires.</summary>
    protected override void Dispose(bool disposing)
    {
        if (!_disposed && disposing)
        {
            _owner?.Dispose();
        }
        _disposed = true;
        base.Dispose(disposing);
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException("An InstallShield entry stream is read-only.");
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("An InstallShield entry stream is read-only.");
    }

    /// <summary>
    ///     Decodes chunk <paramref name="index" /> into the cache: walks the length words up to it (each checked as
    ///     the sequential copy checks them), then inflates it with the same expected-size rule.
    /// </summary>
    private void LoadChunk(int index)
    {
        if (index == _chunkIndex)
        {
            return;
        }

        while (_indexedStarts is null && _chunkStarts.Count <= index)
        {
            var length = InstallShieldSet.ReadChunkLength(_stored, _nextChunkStart, _chunkStarts.Count);
            _chunkStarts.Add(_nextChunkStart);
            _nextChunkStart += sizeof(ushort) + length;
        }

        var start = _indexedStarts is null ? _chunkStarts[index] : _indexedStarts[index];
        var end = _indexedStarts is not null ? _indexedStarts[index + 1]
            : index + 1 < _chunkStarts.Count ? _chunkStarts[index + 1] : _nextChunkStart;
        var storedLength = (int)(end - start - sizeof(ushort));

        // A failure below leaves no chunk cached, never a half-written one under the old index.
        _chunkIndex = -1;
        _stored.Read(start + sizeof(ushort), _storedChunk.AsSpan(0, storedLength));
        _chunkLength = InstallShieldSet.InflateChunk(_storedChunk, storedLength, _chunk, _stored.File, index);
        _chunkIndex = index;
    }
}
