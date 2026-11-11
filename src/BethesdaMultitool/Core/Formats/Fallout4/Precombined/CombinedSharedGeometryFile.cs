using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using Microsoft.Win32.SafeHandles;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     One record of a <c>* - Geometry.csg</c>: the vertices of one precombined object (stride
///     <c>(VertexDesc &amp; 0xF) x 4</c>) followed by its <c>u16</c> indices, exactly as the inflated stream holds them.
/// </summary>
/// <param name="VertexDesc">The record's own BSVertexDesc, as the index stores it.</param>
/// <param name="VertexCount">The vertex count.</param>
/// <param name="IndexCount">The index count, a multiple of 3.</param>
/// <param name="Bytes">Vertices then indices; owned by the caller.</param>
internal readonly record struct CombinedGeometryRecord(ulong VertexDesc, int VertexCount, int IndexCount, byte[] Bytes);

/// <summary>
///     A Fallout 4 combined shared geometry file, <c>&lt;name&gt; - Geometry.csg</c> (FO4-PRECOMBINE rule R2; F4, Read in
///     Fallout4.exe 1.10.155 RegisterID and Demand, Measured on the six retail files): <c>'bcsg'</c>, u32 record count R,
///     u32 page count P, a page table of P (u32 zlib size, u32 file offset), an index of R 20-byte entries (u32 logical
///     offset, u64 vertex desc, u32 vertex count, u32 index count), then zlib pages that each inflate to 65,536 bytes, the
///     last to the remainder. A record at its logical offset in the inflated stream is its vertices and then its
///     <c>u16</c> indices. Little-endian.
/// </summary>
/// <remarks>
///     <para>
///         Reads are positional (<see cref="RandomAccess" /> on one handle), so concurrent decode tasks need no stream
///         lock. The page table and the index stay resident; inflated pages are kept in a bounded cache of
///         <see cref="PageCacheCapacity" /> pages (16 MiB) under a lock, each an immutable array inflated outside it.
///     </para>
///     <para>
///         Checks BMT adds (the engine is not shown to make them): the page table tiles from the end of the index to the
///         end of the file exactly (6 of 6 retail files), each page's zlib stream ends with the Adler-32 of its inflated
///         bytes (ZLibStream stops at the end of the deflate data and ignores what follows), and a record holds at most
///         65,535 vertices and 16 MiB (the largest retail record is 1,430,156 bytes). Every refusal is an
///         <see cref="InvalidDataException" /> naming the file, the field and the offset.
///     </para>
/// </remarks>
internal sealed class CombinedSharedGeometryFile : IDisposable
{
    /// <summary>The inflated size of every page but the last.</summary>
    internal const int PageSize = 65_536;

    /// <summary>Inflated pages kept per file (D17: 475 inflations for a whole Boston cell; 64 pages need 830).</summary>
    internal const int PageCacheCapacity = 256;

    /// <summary>The most vertices a record may hold (a shape's index is a u16).</summary>
    internal const int MaximumVertexCount = 65_535;

    /// <summary>The longest record accepted, in bytes.</summary>
    internal const int MaximumRecordBytes = 16 * 1024 * 1024;

    private const int HeaderLength = 12;
    private const int PageTableEntryLength = 8;
    private const int IndexEntryLength = 20;

    private readonly int[] _indexCounts;
    private readonly ulong[] _vertexDescs;
    private readonly int[] _vertexCounts;
    private readonly uint[] _offsets;
    private readonly long[] _pageOffsets;
    private readonly uint[] _pageSizes;
    private readonly SafeFileHandle _handle;
    private readonly string _name;
    private readonly Lock _gate = new();
    private readonly Dictionary<int, (byte[] Data, LinkedListNode<int> Node)> _pages = [];
    private readonly LinkedList<int> _recency = new();
    private long _pageInflations;
    private bool _disposed;

    private CombinedSharedGeometryFile(string path, SafeFileHandle handle, uint[] pageSizes, long[] pageOffsets,
        uint[] offsets, ulong[] vertexDescs, int[] vertexCounts, int[] indexCounts, long logicalLength)
    {
        Path = path;
        _name = System.IO.Path.GetFileName(path);
        _handle = handle;
        _pageSizes = pageSizes;
        _pageOffsets = pageOffsets;
        _offsets = offsets;
        _vertexDescs = vertexDescs;
        _vertexCounts = vertexCounts;
        _indexCounts = indexCounts;
        LogicalLength = logicalLength;
    }

    /// <summary>The file's full path.</summary>
    internal string Path { get; }

    /// <summary>The number of records in the index.</summary>
    internal int RecordCount => _offsets.Length;

    /// <summary>The number of zlib pages.</summary>
    internal int PageCount => _pageSizes.Length;

    /// <summary>The inflated stream's length: 65,536 x (P - 1) plus the last page's inflated length.</summary>
    internal long LogicalLength { get; }

    /// <summary>Inflated pages currently held by the cache.</summary>
    internal int ResidentPages
    {
        get
        {
            lock (_gate)
            {
                return _pages.Count;
            }
        }
    }

    /// <summary>Pages inflated for record reads after opening; excludes the last-page validation at open.</summary>
    internal long PageInflations => Interlocked.Read(ref _pageInflations);

    /// <summary>
    ///     Opens and checks a <c>.csg</c> file (R2 steps 1 to 4 and 7). The last page is inflated once to fix the
    ///     logical length; every other page is inflated on first use.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The open file; the caller disposes it.</returns>
    /// <exception cref="InvalidDataException">The framing, the page table or the index is refused.</exception>
    internal static CombinedSharedGeometryFile Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var fullPath = System.IO.Path.GetFullPath(path);
        var name = System.IO.Path.GetFileName(fullPath);
        var handle = File.OpenHandle(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.RandomAccess);
        try
        {
            var file = Parse(fullPath, name, handle);
            return file;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Reads the record that starts exactly at <paramref name="logicalOffset" /> (R2 step 5: an exact-offset binary
    ///     search, as Demand searches). The bytes are assembled from the pages the record spans.
    /// </summary>
    /// <param name="logicalOffset">The record's logical offset, as a packed object stores it.</param>
    /// <param name="record">The record, when one starts there.</param>
    /// <returns>False when no record starts at that offset.</returns>
    /// <exception cref="InvalidDataException">A page the record spans is refused.</exception>
    internal bool TryReadRecord(uint logicalOffset, out CombinedGeometryRecord record)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        var index = Array.BinarySearch(_offsets, logicalOffset);
        if (index < 0)
        {
            record = default;
            return false;
        }

        var vertexDesc = _vertexDescs[index];
        var vertexCount = _vertexCounts[index];
        var indexCount = _indexCounts[index];
        var length = RecordLength(vertexDesc, vertexCount, indexCount);
        var bytes = new byte[length];
        long position = logicalOffset;
        var written = 0;
        while (written < length)
        {
            var page = (int)(position / PageSize);
            var within = (int)(position % PageSize);
            var data = GetPage(page);
            var take = Math.Min(length - written, data.Length - within);
            if (take <= 0)
            {
                throw Refusal(name: _name, field: string.Create(CultureInfo.InvariantCulture,
                    $"record at logical offset {logicalOffset}"), offset: position,
                    reason: "runs past the end of its page");
            }

            data.AsSpan(within, take).CopyTo(bytes.AsSpan(written));
            written += take;
            position += take;
        }

        record = new CombinedGeometryRecord(vertexDesc, vertexCount, indexCount, bytes);
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            Volatile.Write(ref _disposed, true);
            _pages.Clear();
            _recency.Clear();
        }

        _handle.Dispose();
    }

    private static CombinedSharedGeometryFile Parse(string fullPath, string name, SafeFileHandle handle)
    {
        var length = RandomAccess.GetLength(handle);
        if (length < HeaderLength)
        {
            throw Refusal(name, "header", 0, string.Create(CultureInfo.InvariantCulture,
                $"the file is {length} bytes, shorter than the 12-byte header"));
        }

        Span<byte> header = stackalloc byte[HeaderLength];
        ReadAt(handle, name, 0, header);
        if (header[..4].SequenceEqual("bpsg"u8))
        {
            throw Refusal(name, "magic", 0,
                "'bpsg' (the 8-byte header form RegisterID also accepts) is not read: no retail file uses it");
        }

        if (!header[..4].SequenceEqual("bcsg"u8))
        {
            throw Refusal(name, "magic", 0, "not 'bcsg'");
        }

        var recordCount = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        var pageCount = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        if (pageCount == 0)
        {
            throw Refusal(name, "page count", 8, "is 0");
        }

        var tableEnd = HeaderLength + (PageTableEntryLength * (long)pageCount) + (IndexEntryLength * (long)recordCount);
        if (tableEnd > length || tableEnd > int.MaxValue)
        {
            throw Refusal(name, "page table and index", HeaderLength, string.Create(
                CultureInfo.InvariantCulture,
                $"{pageCount} pages and {recordCount} records need {tableEnd} bytes; the file is {length}"));
        }

        var tables = new byte[(int)tableEnd - HeaderLength];
        ReadAt(handle, name, HeaderLength, tables);

        var pages = (int)pageCount;
        var pageSizes = new uint[pages];
        var pageOffsets = new long[pages];
        var expected = tableEnd;
        for (var i = 0; i < pages; i++)
        {
            var entry = tables.AsSpan(i * PageTableEntryLength, PageTableEntryLength);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(entry);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
            var entryOffset = HeaderLength + ((long)i * PageTableEntryLength);
            if (offset != expected)
            {
                throw Refusal(name, string.Create(CultureInfo.InvariantCulture, $"page {i}"),
                    entryOffset, string.Create(CultureInfo.InvariantCulture,
                        $"starts at file offset {offset}, but the pages must tile from {tableEnd} without a gap (expected {expected})"));
            }

            if (size < 6)
            {
                throw Refusal(name, string.Create(CultureInfo.InvariantCulture, $"page {i}"),
                    entryOffset, string.Create(CultureInfo.InvariantCulture,
                        $"zlib size {size} is shorter than a zlib header and trailer"));
            }

            pageSizes[i] = size;
            pageOffsets[i] = offset;
            expected += size;
        }

        if (expected != length)
        {
            throw Refusal(name, "page table", HeaderLength, string.Create(CultureInfo.InvariantCulture,
                $"the pages end at {expected}, but the file is {length} bytes: the page table must tile to the end of the file"));
        }

        var lastPage = InflatePage(handle, name, pages - 1, pageOffsets[pages - 1], pageSizes[pages - 1], isLast: true);
        var logicalLength = (PageSize * (long)(pages - 1)) + lastPage.Length;

        var records = (int)recordCount;
        var offsets = new uint[records];
        var descs = new ulong[records];
        var vertexCounts = new int[records];
        var indexCounts = new int[records];
        var indexStart = pages * PageTableEntryLength;
        for (var j = 0; j < records; j++)
        {
            var entry = tables.AsSpan(indexStart + (j * IndexEntryLength), IndexEntryLength);
            var entryOffset = HeaderLength + indexStart + ((long)j * IndexEntryLength);
            var field = string.Create(CultureInfo.InvariantCulture, $"record index entry {j}");
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry);
            var desc = BinaryPrimitives.ReadUInt64LittleEndian(entry[4..]);
            var vertexCount = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            var indexCount = BinaryPrimitives.ReadUInt32LittleEndian(entry[16..]);
            if (j > 0 && offset <= offsets[j - 1])
            {
                throw Refusal(name, field, entryOffset, string.Create(CultureInfo.InvariantCulture,
                    $"logical offset {offset} does not follow {offsets[j - 1]}: the offsets must be strictly ascending"));
            }

            if ((desc & 0xF) == 0)
            {
                throw Refusal(name, field, entryOffset, string.Create(CultureInfo.InvariantCulture,
                    $"vertex desc 0x{desc:X16} declares a vertex stride of 0"));
            }

            if (vertexCount > MaximumVertexCount)
            {
                throw Refusal(name, field, entryOffset, string.Create(CultureInfo.InvariantCulture,
                    $"{vertexCount} vertices exceed {MaximumVertexCount}"));
            }

            if (indexCount % 3 != 0)
            {
                throw Refusal(name, field, entryOffset, string.Create(CultureInfo.InvariantCulture,
                    $"index count {indexCount} is not a multiple of 3"));
            }

            var recordLength = ((long)vertexCount * (long)((desc & 0xF) * 4)) + (2L * indexCount);
            if (recordLength > MaximumRecordBytes)
            {
                throw Refusal(name, field, entryOffset, string.Create(CultureInfo.InvariantCulture,
                    $"the record is {recordLength} bytes, more than {MaximumRecordBytes}"));
            }

            if (offset + recordLength > logicalLength)
            {
                throw Refusal(name, field, entryOffset, string.Create(CultureInfo.InvariantCulture,
                    $"the record ends at {offset + recordLength}, past the logical length {logicalLength}"));
            }

            offsets[j] = offset;
            descs[j] = desc;
            vertexCounts[j] = (int)vertexCount;
            indexCounts[j] = (int)indexCount;
        }

        var file = new CombinedSharedGeometryFile(fullPath, handle, pageSizes, pageOffsets, offsets, descs, vertexCounts,
            indexCounts, logicalLength);
        file.Admit(pages - 1, lastPage);
        return file;
    }

    private static int RecordLength(ulong vertexDesc, int vertexCount, int indexCount) =>
        (vertexCount * (int)((vertexDesc & 0xF) * 4)) + (2 * indexCount);

    private byte[] GetPage(int page)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_pages.TryGetValue(page, out var cached))
            {
                Touch(cached.Node);
                return cached.Data;
            }
        }

        var data = InflatePage(_handle, _name, page, _pageOffsets[page], _pageSizes[page],
            isLast: page == _pageSizes.Length - 1);
        Interlocked.Increment(ref _pageInflations);
        return Admit(page, data);
    }

    private byte[] Admit(int page, byte[] data)
    {
        lock (_gate)
        {
            if (_pages.TryGetValue(page, out var existing))
            {
                Touch(existing.Node);
                return existing.Data;
            }

            if (_disposed)
            {
                return data;
            }

            var node = _recency.AddFirst(page);
            _pages[page] = (data, node);
            while (_pages.Count > PageCacheCapacity && _recency.Last is { } oldest)
            {
                _recency.RemoveLast();
                _pages.Remove(oldest.Value);
            }

            return data;
        }
    }

    private void Touch(LinkedListNode<int> node)
    {
        if (!ReferenceEquals(_recency.First, node))
        {
            _recency.Remove(node);
            _recency.AddFirst(node);
        }
    }

    private static byte[] InflatePage(SafeFileHandle handle, string name, int page, long fileOffset, uint compressedSize,
        bool isLast)
    {
        var field = string.Create(CultureInfo.InvariantCulture, $"page {page}");
        var compressed = new byte[compressedSize];
        ReadAt(handle, name, fileOffset, compressed);
        var inflated = new byte[PageSize];
        int read;
        bool overlong;
        try
        {
            using var source = new MemoryStream(compressed, writable: false);
            using var zlib = new ZLibStream(source, CompressionMode.Decompress);
            read = zlib.ReadAtLeast(inflated, PageSize, throwOnEndOfStream: false);
            overlong = read == PageSize && zlib.ReadByte() != -1;
        }
        catch (InvalidDataException failure)
        {
            throw Refusal(name, field, fileOffset, "does not inflate: " + failure.Message);
        }

        if (overlong)
        {
            throw Refusal(name, field, fileOffset, "inflates past 65,536 bytes");
        }

        if (isLast ? read == 0 : read != PageSize)
        {
            var rule = isLast
                ? "the last page must hold at least one"
                : "every page but the last must inflate to 65,536";
            throw Refusal(name, field, fileOffset, string.Create(CultureInfo.InvariantCulture,
                $"inflates to {read} bytes; {rule}"));
        }

        var trailer = BinaryPrimitives.ReadUInt32BigEndian(compressed.AsSpan(compressed.Length - 4));
        var checksum = Adler32(inflated.AsSpan(0, read));
        if (trailer != checksum)
        {
            throw Refusal(name, field, fileOffset, string.Create(CultureInfo.InvariantCulture,
                $"the zlib stream does not end with the Adler-32 of its inflated bytes (trailer 0x{trailer:X8}, Adler-32 0x{checksum:X8})"));
        }

        if (read != PageSize)
        {
            Array.Resize(ref inflated, read);
        }

        return inflated;
    }

    private static void ReadAt(SafeFileHandle handle, string name, long offset, Span<byte> destination)
    {
        var position = offset;
        while (!destination.IsEmpty)
        {
            var read = RandomAccess.Read(handle, destination, position);
            if (read <= 0)
            {
                throw Refusal(name, "file", position, "ends before the bytes the header declares");
            }

            destination = destination[read..];
            position += read;
        }
    }

    /// <summary>Adler-32 (RFC 1950 section 9), the value a zlib stream carries in its last four bytes, big-endian.</summary>
    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        const uint Modulus = 65_521;
        const int Block = 5_552;
        uint a = 1;
        uint b = 0;
        while (!data.IsEmpty)
        {
            var take = Math.Min(data.Length, Block);
            foreach (var value in data[..take])
            {
                a += value;
                b += a;
            }

            a %= Modulus;
            b %= Modulus;
            data = data[take..];
        }

        return (b << 16) | a;
    }

    private static InvalidDataException Refusal(string name, string field, long offset, string reason) =>
        new(string.Create(CultureInfo.InvariantCulture,
            $"{name}: {field} at offset {offset}: {reason}."));
}
