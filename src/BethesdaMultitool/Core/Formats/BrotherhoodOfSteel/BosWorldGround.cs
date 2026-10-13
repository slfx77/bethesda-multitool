using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One 28-byte ground record (docs/formats/bos-level-worlds.md section 12), every field as stored.</summary>
internal sealed class BosGroundRecord
{
    /// <summary>Bytes per record.</summary>
    public const int Length = 28;

    /// <summary>Flag bit 0: the local frame is mirrored (v = dx sin - dy cos; <see cref="BosGroundQuery" />).</summary>
    public const ushort MirroredFlag = 0x0001;

    /// <summary>Flag bit 1: the point query skips the record (set on no retail record).</summary>
    public const ushort DisabledFlag = 0x0002;

    /// <summary>Position among the records.</summary>
    public required int Index { get; init; }

    /// <summary><c>+0x00</c>: the record's world rectangle, lowest x.</summary>
    public required short X0 { get; init; }

    /// <summary><c>+0x02</c>: lowest y.</summary>
    public required short Y0 { get; init; }

    /// <summary><c>+0x04</c>: highest x.</summary>
    public required short X1 { get; init; }

    /// <summary><c>+0x06</c>: highest y.</summary>
    public required short Y1 { get; init; }

    /// <summary><c>+0x08</c>: the runtime query stamp, zero on disk.</summary>
    public required uint Stamp { get; init; }

    /// <summary><c>+0x0C</c>: offset of the patch.</summary>
    public required int PatchOffset { get; init; }

    /// <summary><c>+0x10</c>: flags, raw (bit 0 mirrored local frame, bit 1 disabled, bit 2 not established).</summary>
    public required ushort Flags { get; init; }

    /// <summary><c>+0x12</c>: patch origin x.</summary>
    public required short OriginX { get; init; }

    /// <summary><c>+0x14</c>: patch origin y.</summary>
    public required short OriginY { get; init; }

    /// <summary><c>+0x16</c>: base height.</summary>
    public required short BaseHeight { get; init; }

    /// <summary><c>+0x18</c>: cosine x 32767.</summary>
    public required short Cosine { get; init; }

    /// <summary><c>+0x1A</c>: sine x 32767.</summary>
    public required short Sine { get; init; }
}

/// <summary>
///     One ground patch: s32 X0, Y0, width, height (samples), s16 <c>+0x10</c> (not established), s16 <c>+0x12</c>,
///     then width x height s16 samples row-major (spec 12). Records share patches (69,938 PS2 records over 4,359
///     patches). The samples stay raw here; <see cref="BosGroundQuery" /> reads a height from them (slice S7).
/// </summary>
internal sealed class BosGroundPatch
{
    /// <summary>Bytes before the samples.</summary>
    public const int HeaderLength = 0x14;

    /// <summary>Byte offset of the patch.</summary>
    public required int Offset { get; init; }

    /// <summary><c>+0x00</c>: first sample column.</summary>
    public required int X0 { get; init; }

    /// <summary><c>+0x04</c>: first sample row.</summary>
    public required int Y0 { get; init; }

    /// <summary><c>+0x08</c>: width in samples.</summary>
    public required int Width { get; init; }

    /// <summary><c>+0x0C</c>: height in samples.</summary>
    public required int Height { get; init; }

    /// <summary><c>+0x10</c>, raw (meaning not established).</summary>
    public required short Word10 { get; init; }

    /// <summary><c>+0x12</c>, raw (the highest sample height on 4,023 of 4,289 non-empty PS2 patches).</summary>
    public required short Word12 { get; init; }

    /// <summary>The width x height samples, raw little-endian s16, row-major.</summary>
    public required ReadOnlyMemory<byte> Samples { get; init; }

    /// <summary>Bytes the patch occupies.</summary>
    public int Length => HeaderLength + Samples.Length;
}

/// <summary>
///     The world's ground tables (header <c>+0x08..+0x20</c>; docs/formats/bos-level-worlds.md section 12): the
///     columns x rows cell table of offsets, each to an s16 record-index list ended by -1, the 28-byte records and the
///     patches they point at. Every offset, list and patch is validated against the section. Cell index row x columns +
///     column holds the column floor(x / 160) - origin x and the row floor(y / 160) - origin y [C 0x001A92A8]; the
///     point query is <see cref="BosGroundQuery" /> (slice S7).
/// </summary>
internal sealed class BosWorldGround
{
    private readonly Dictionary<int, BosGroundPatch> _patchesByOffset;

    private BosWorldGround(IReadOnlyList<int> cellListOffsets, IReadOnlyList<IReadOnlyList<short>> cellLists,
        IReadOnlyList<BosGroundRecord> records, IReadOnlyList<BosGroundPatch> patches)
    {
        CellListOffsets = cellListOffsets;
        CellLists = cellLists;
        Records = records;
        Patches = patches;
        _patchesByOffset = patches.ToDictionary(static patch => patch.Offset);
    }

    /// <summary>The cell table's offsets, in stored order (columns x rows entries).</summary>
    public IReadOnlyList<int> CellListOffsets { get; }

    /// <summary>Each cell's record indices, in stored order, the -1 terminator dropped.</summary>
    public IReadOnlyList<IReadOnlyList<short>> CellLists { get; }

    /// <summary>The ground records.</summary>
    public IReadOnlyList<BosGroundRecord> Records { get; }

    /// <summary>The distinct patches, ordered by offset.</summary>
    public IReadOnlyList<BosGroundPatch> Patches { get; }

    /// <summary>The patch a record's <c>+0x0C</c> names (every record's patch was read with the tables).</summary>
    /// <param name="offset">The patch offset, <see cref="BosGroundRecord.PatchOffset" />.</param>
    /// <returns>The patch.</returns>
    /// <exception cref="KeyNotFoundException">No record names a patch at that offset.</exception>
    public BosGroundPatch PatchAt(int offset)
    {
        return _patchesByOffset[offset];
    }

    /// <summary>Reads the ground tables named by <paramref name="header" />, reporting why rather than throwing.</summary>
    public static bool TryRead(ReadOnlySpan<byte> section, ReadOnlyMemory<byte> memory, BosWorldHeader header,
        string name, out BosWorldGround ground, out string error)
    {
        ArgumentNullException.ThrowIfNull(header);
        ground = null!;
        var cells = (long)header.GroundColumns * header.GroundRows;
        if (header.GroundColumns < 0 || header.GroundRows < 0 ||
            !BosWorldFile.Fits(section.Length, header.GroundCellTableOffset, cells * 4))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: the {header.GroundColumns} x {header.GroundRows} ground cell table at {header.GroundCellTableOffset} is not inside the section.");
            return false;
        }

        if (header.GroundRecordCount < 0 ||
            !BosWorldFile.Fits(section.Length, header.GroundRecordsOffset,
                (long)header.GroundRecordCount * BosGroundRecord.Length))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: {header.GroundRecordCount} ground records at {header.GroundRecordsOffset} are not inside the section.");
            return false;
        }

        var offsets = new int[cells];
        var lists = new IReadOnlyList<short>[cells];
        for (var c = 0; c < cells; c++)
        {
            offsets[c] = BinaryPrimitives.ReadInt32LittleEndian(section[(header.GroundCellTableOffset + 4 * c)..]);
            if (!TryReadList(section, offsets[c], header.GroundRecordCount, out var list))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: ground cell {c}'s list at {offsets[c]} leaves the section or names a record past {header.GroundRecordCount}.");
                return false;
            }

            lists[c] = list;
        }

        var records = new BosGroundRecord[header.GroundRecordCount];
        var patches = new SortedDictionary<int, BosGroundPatch>();
        for (var r = 0; r < records.Length; r++)
        {
            records[r] = ReadRecord(section[(header.GroundRecordsOffset + BosGroundRecord.Length * r)..], r);
            var at = records[r].PatchOffset;
            if (patches.ContainsKey(at))
            {
                continue;
            }

            if (!TryReadPatch(section, memory, at, out var patch))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: ground record {r}'s patch at {at} is not inside the section.");
                return false;
            }

            patches[at] = patch;
        }

        ground = new BosWorldGround(offsets, lists, records, [.. patches.Values]);
        error = string.Empty;
        return true;
    }

    /// <summary>Bytes a cell list occupies, terminator included.</summary>
    public static int ListLength(IReadOnlyList<short> list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return 2 * (list.Count + 1);
    }

    private static bool TryReadList(ReadOnlySpan<byte> section, int at, int recordCount, out short[] list)
    {
        list = [];
        var items = new List<short>();
        var cursor = at;
        while (true)
        {
            if (cursor < 0 || cursor > section.Length - 2)
            {
                return false;
            }

            var value = BinaryPrimitives.ReadInt16LittleEndian(section[cursor..]);
            cursor += 2;
            if (value == -1)
            {
                break;
            }

            if (value < 0 || value >= recordCount)
            {
                return false;
            }

            items.Add(value);
        }

        list = [.. items];
        return true;
    }

    private static BosGroundRecord ReadRecord(ReadOnlySpan<byte> bytes, int index)
    {
        return new BosGroundRecord
        {
            Index = index,
            X0 = BinaryPrimitives.ReadInt16LittleEndian(bytes),
            Y0 = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x02..]),
            X1 = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x04..]),
            Y1 = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x06..]),
            Stamp = BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x08..]),
            PatchOffset = BinaryPrimitives.ReadInt32LittleEndian(bytes[0x0C..]),
            Flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x10..]),
            OriginX = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x12..]),
            OriginY = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x14..]),
            BaseHeight = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x16..]),
            Cosine = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x18..]),
            Sine = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x1A..])
        };
    }

    private static bool TryReadPatch(ReadOnlySpan<byte> section, ReadOnlyMemory<byte> memory, int at,
        out BosGroundPatch patch)
    {
        patch = null!;
        if (!BosWorldFile.Fits(section.Length, at, BosGroundPatch.HeaderLength))
        {
            return false;
        }

        var width = BinaryPrimitives.ReadInt32LittleEndian(section[(at + 8)..]);
        var height = BinaryPrimitives.ReadInt32LittleEndian(section[(at + 12)..]);
        var samples = 2L * width * height;
        if (width < 0 || height < 0 ||
            !BosWorldFile.Fits(section.Length, at + BosGroundPatch.HeaderLength, samples))
        {
            return false;
        }

        patch = new BosGroundPatch
        {
            Offset = at,
            X0 = BinaryPrimitives.ReadInt32LittleEndian(section[at..]),
            Y0 = BinaryPrimitives.ReadInt32LittleEndian(section[(at + 4)..]),
            Width = width,
            Height = height,
            Word10 = BinaryPrimitives.ReadInt16LittleEndian(section[(at + 0x10)..]),
            Word12 = BinaryPrimitives.ReadInt16LittleEndian(section[(at + 0x12)..]),
            Samples = memory.Slice(at + BosGroundPatch.HeaderLength, (int)samples)
        };
        return true;
    }
}
