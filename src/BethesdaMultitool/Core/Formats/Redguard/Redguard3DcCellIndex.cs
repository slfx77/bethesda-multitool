using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     The uniform-cube plane index RG.EXE's face query 0x34FF60 reads from a <c>.3DC</c> (C5, Read; RG-3DC 2026-10-28):
///     the one region the file's tiling leaves, at header +0x1C, its length preamble +8 (0x36D024..0x36D036 sums
///     0x12 + 6n into it). Built by 0x351265 (cell size max((radius x 0x4CCC + 0x8000) &gt;&gt; 16, 0x5000)) and fixed up
///     by 0x36D2A5, which subtracts the plane-list offset from each entry; 0x36D067 zeroes header +0x1C/+0x20 and
///     0x36D081 restores +0x1C only, so <see cref="DeclaredCount" /> (header +0x20) is the record count on 82 retail
///     files and 0 on 64, where the query's loop runs zero times (<c>jle</c> 0x3500CA).
/// </summary>
/// <remarks>
///     Descriptive only: the index is decoded into a native row and never drawn, and the acceptance stays the tiling, so
///     <see cref="TryRead" /> never refuses a file: a region that does not decode yields null and the reason.
/// </remarks>
/// <param name="Offset">Header +0x1C: where the region starts.</param>
/// <param name="Length">Preamble +8: the region's length.</param>
/// <param name="DeclaredCount">Header +0x20: the record count the face query reads (0 = it reads none).</param>
/// <param name="Cells">The records, in stored order.</param>
internal sealed record Redguard3DcCellIndex(int Offset, int Length, int DeclaredCount,
    IReadOnlyList<Redguard3DcCell> Cells)
{
    /// <summary>Bytes in a record header: int32 x, y, z and size, then a u16 entry count.</summary>
    public const int RecordHeaderLength = 0x12;

    /// <summary>Bytes in one entry: an int32 plane-list offset and a u16 (0..3,520 on retail, multiples of 4, meaning Open).</summary>
    public const int EntryLength = 6;

    /// <summary>Whether the face query reads the records (header +0x20 is not 0).</summary>
    public bool IsQueried => DeclaredCount > 0;

    /// <summary>
    ///     Decodes the region: records of <see cref="RecordHeaderLength" /> + 6n bytes walked to exactly
    ///     <paramref name="length" />, every entry naming a plane start (relative to the plane list). Null with the
    ///     reason when the file declares no region, when header +0x1C is not where the tiling's one gap starts, or when
    ///     the walk does not tile the region or an entry names no plane start.
    /// </summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="offset">Header +0x1C.</param>
    /// <param name="length">Preamble +8.</param>
    /// <param name="declaredCount">Header +0x20.</param>
    /// <param name="gapStart">Where the tiling's one gap starts, or -1 when the tiling leaves none.</param>
    /// <param name="planeStarts">Every plane's start, relative to the plane list.</param>
    /// <param name="reason">Why the result is null, or null.</param>
    /// <returns>The index, or null.</returns>
    public static Redguard3DcCellIndex? TryRead(ReadOnlySpan<byte> bytes, int offset, int length, int declaredCount,
        int gapStart, IReadOnlySet<int> planeStarts, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(planeStarts);
        var culture = CultureInfo.InvariantCulture;
        if (length == 0)
        {
            reason = "the file declares no cell index (preamble +8 is 0, as on the retail BEAMA001 alone)";
            return null;
        }

        if (offset != gapStart || offset < 0 || (long)offset + length > bytes.Length)
        {
            reason = string.Create(culture,
                $"header +0x1C names {offset}, not the {length}-byte region the tiling leaves at {gapStart}");
            return null;
        }

        var cells = new List<Redguard3DcCell>();
        var position = offset;
        var end = offset + length;
        while (position < end)
        {
            if (position + RecordHeaderLength > end)
            {
                reason = string.Create(culture,
                    $"record {cells.Count} at {position} runs past the region's end at {end}");
                return null;
            }

            var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(position + 16)..]);
            var recordEnd = position + RecordHeaderLength + (long)count * EntryLength;
            if (recordEnd > end)
            {
                reason = string.Create(culture,
                    $"record {cells.Count} at {position} declares {count} entries, past the region's end at {end}");
                return null;
            }

            var entries = new Redguard3DcCellEntry[count];
            for (var k = 0; k < count; k++)
            {
                var at = position + RecordHeaderLength + k * EntryLength;
                var plane = BinaryPrimitives.ReadInt32LittleEndian(bytes[at..]);
                if (!planeStarts.Contains(plane))
                {
                    reason = string.Create(culture,
                        $"record {cells.Count} entry {k} names plane-list offset {plane}, which is no plane's start");
                    return null;
                }

                entries[k] = new Redguard3DcCellEntry(plane, BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + 4)..]));
            }

            cells.Add(new Redguard3DcCell(
                BinaryPrimitives.ReadInt32LittleEndian(bytes[position..]),
                BinaryPrimitives.ReadInt32LittleEndian(bytes[(position + 4)..]),
                BinaryPrimitives.ReadInt32LittleEndian(bytes[(position + 8)..]),
                BinaryPrimitives.ReadInt32LittleEndian(bytes[(position + 12)..]),
                entries));
            position = (int)recordEnd;
        }

        reason = null;
        return new Redguard3DcCellIndex(offset, length, declaredCount, cells);
    }
}

/// <summary>One record of a <see cref="Redguard3DcCellIndex" />: a cube's corner and size, and the planes it lists.</summary>
/// <param name="X">The cube's x.</param>
/// <param name="Y">The cube's y.</param>
/// <param name="Z">The cube's z.</param>
/// <param name="Size">The cube's edge.</param>
/// <param name="Entries">The planes the cube lists, in stored order.</param>
internal sealed record Redguard3DcCell(int X, int Y, int Z, int Size, IReadOnlyList<Redguard3DcCellEntry> Entries);

/// <summary>One entry of a <see cref="Redguard3DcCell" />.</summary>
/// <param name="PlaneListOffset">A plane's start, relative to the plane list (0x36D2A5's fixup).</param>
/// <param name="Raw">The entry's u16, kept raw (its meaning is Open, O-8).</param>
internal readonly record struct Redguard3DcCellEntry(int PlaneListOffset, ushort Raw);
