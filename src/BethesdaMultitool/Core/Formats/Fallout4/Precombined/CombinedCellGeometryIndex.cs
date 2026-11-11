using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The type in the low byte of a <c>.cdx</c> key: Fallout4.exe's TypeToExt (F5, Read): 0 the combined geometry
///     (ExtC, a <c>.csg</c> record), 1 BGSM, 2 BGEM, 3 and 4 textures, 5 a NIF, 6 none (the mesh keys), 7 VisID.
/// </summary>
internal enum CombinedCellGeometryEntryType : byte
{
    CombinedGeometry = 0,
    MaterialBgsm = 1,
    MaterialBgem = 2,
    Texture3 = 3,
    Texture4 = 4,
    Model = 5,
    MeshKey = 6,
    Visibility = 7,
    Other = 8
}

/// <summary>One <c>.cdx</c> value: <c>Low = (Directory &lt;&lt; 32) | File</c>.</summary>
/// <param name="Directory">The high dword: for a geometry entry, the file's stem hash.</param>
/// <param name="File">The low dword: for a geometry entry, the record's logical offset.</param>
internal readonly record struct CombinedCellGeometryEntry(uint Directory, uint File);

/// <summary>
///     A Fallout 4 <c>&lt;name&gt;.cdx</c> (FO4-PRECOMBINE rule R4; F5, Read and Measured): <c>'bcdx'</c>, u32 count n,
///     then n (u64 High, u64 Low) pairs sorted by (High, Low), exactly 8 + 16n bytes. It is the game's preload
///     manifest, not its lookup, and is on no BMT draw path (owner call 7.5); it serves inspection and tests.
/// </summary>
/// <remarks>
///     High is a cell key with the entry type in its low byte: an exterior cell
///     <c>((((world &lt;&lt; 12) | (x &amp; 0xFFF)) &lt;&lt; 12) | (y &amp; 0xFFF)) &lt;&lt; 8 | type</c>, an interior
///     <c>(cell &lt;&lt; 32) | 0x80 | type</c>. Little-endian.
/// </remarks>
internal sealed class CombinedCellGeometryIndex
{
    private const int HeaderLength = 8;
    private const int EntryLength = 16;

    private readonly ulong[] _high;
    private readonly ulong[] _low;

    private CombinedCellGeometryIndex(ulong[] high, ulong[] low)
    {
        _high = high;
        _low = low;
    }

    /// <summary>The number of entries.</summary>
    internal int Count => _high.Length;

    /// <summary>Reads and checks a <c>.cdx</c> file.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The index.</returns>
    /// <exception cref="InvalidDataException">The magic, the length or the order is refused.</exception>
    internal static CombinedCellGeometryIndex Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Parse(File.ReadAllBytes(path), Path.GetFileName(path));
    }

    /// <summary>Checks and reads <c>.cdx</c> bytes (R4).</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="name">The file name, for the refusal text.</param>
    /// <returns>The index.</returns>
    /// <exception cref="InvalidDataException">The magic, the length or the order is refused.</exception>
    internal static CombinedCellGeometryIndex Parse(ReadOnlySpan<byte> data, string name)
    {
        if (data.Length < HeaderLength || !data[..4].SequenceEqual("bcdx"u8))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name}: header at offset 0: not 'bcdx'."));
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        var expected = HeaderLength + (EntryLength * (long)count);
        if (expected != data.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name}: count at offset 4: {count} entries need {expected} bytes; the file is {data.Length}."));
        }

        var high = new ulong[count];
        var low = new ulong[count];
        for (var i = 0; i < high.Length; i++)
        {
            var entry = data.Slice(HeaderLength + (i * EntryLength), EntryLength);
            high[i] = BinaryPrimitives.ReadUInt64LittleEndian(entry);
            low[i] = BinaryPrimitives.ReadUInt64LittleEndian(entry[8..]);
            if (i > 0 && (high[i] < high[i - 1] || (high[i] == high[i - 1] && low[i] < low[i - 1])))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{name}: entry {i} at offset {HeaderLength + ((long)i * EntryLength)}: not sorted by (High, Low)."));
            }
        }

        return new CombinedCellGeometryIndex(high, low);
    }

    /// <summary>The key of an exterior cell, its type byte 0.</summary>
    /// <param name="world">The worldspace FormID.</param>
    /// <param name="x">The cell grid X.</param>
    /// <param name="y">The cell grid Y.</param>
    /// <returns><c>((((world &lt;&lt; 12) | (x &amp; 0xFFF)) &lt;&lt; 12) | (y &amp; 0xFFF)) &lt;&lt; 8</c>.</returns>
    internal static ulong ExteriorKey(uint world, int x, int y)
    {
        var withX = ((ulong)world << 12) | (uint)(x & 0xFFF);
        var withY = (withX << 12) | (uint)(y & 0xFFF);
        return withY << 8;
    }

    /// <summary>The key of an interior cell, its type byte 0.</summary>
    /// <param name="cell">The CELL FormID.</param>
    /// <returns><c>(cell &lt;&lt; 32) | 0x80</c>.</returns>
    internal static ulong InteriorKey(uint cell) => ((ulong)cell << 32) | 0x80;

    /// <summary>The entries stored under one cell key and type, in stored order.</summary>
    /// <param name="cellKey">A key from <see cref="ExteriorKey" /> or <see cref="InteriorKey" />.</param>
    /// <param name="type">The entry type ORed into the key's low byte.</param>
    /// <returns>The entries; empty when the key is absent.</returns>
    internal IReadOnlyList<CombinedCellGeometryEntry> GetEntries(ulong cellKey, CombinedCellGeometryEntryType type)
    {
        var key = cellKey | (byte)type;
        var first = LowerBound(key);
        var end = first;
        while (end < _high.Length && _high[end] == key)
        {
            end++;
        }

        var entries = new CombinedCellGeometryEntry[end - first];
        for (var i = first; i < end; i++)
        {
            entries[i - first] = new CombinedCellGeometryEntry((uint)(_low[i] >> 32), (uint)_low[i]);
        }

        return entries;
    }

    private int LowerBound(ulong key)
    {
        var lo = 0;
        var hi = _high.Length;
        while (lo < hi)
        {
            var mid = lo + ((hi - lo) / 2);
            if (_high[mid] < key)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}
