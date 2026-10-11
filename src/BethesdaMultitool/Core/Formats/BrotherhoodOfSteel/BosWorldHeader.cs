using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The header of a world section (type 5), as docs/formats/bos-level-worlds.md section 3.1 tabulates it. The fields
///     sit at the same offsets on both consoles; the PS2 header is <c>0xB8</c> bytes with <c>0x70..0xB7</c> zero, the
///     Xbox header <c>0x80</c> bytes with <c>0x80..0xB7</c> zero, so both reserve <see cref="AreaLength" /> bytes.
///     Offsets are relative to the section start; <see cref="BosWorldFile" /> validates every one against the section.
///     <para>
///         ⚠ Kept raw (spec [U]): <see cref="RegionB8OriginX" /> and <see cref="RegionB8OriginY" /> (a measured relation
///         to the region at <c>0xB8</c> only). The shadow-mask fields at <c>+0x3C..+0x48</c> are named by their measured
///         relation to the ground grid (both origins are negative where the ground origin is, and both extents scale with
///         the ground grid's, x with x); the spec states only that <c>+0x3C..+0x4C</c> is the shadow mask, and this
///         package uses nothing but the product of the two extents (one bit per 12-unit cell in 16 x 16-cell tiles of 32
///         bytes, spec 13.1, so the mask is width x height / 8 bytes).
///     </para>
/// </summary>
internal sealed class BosWorldHeader
{
    /// <summary>Bytes reserved for the header on both consoles; the region at <c>0xB8</c> starts here.</summary>
    public const int AreaLength = 0xB8;

    /// <summary>Offset of the first byte past the stored fields (the runtime words and the zero tail start here).</summary>
    public const int RuntimeWordsOffset = 0x70;

    /// <summary><c>+0x00</c>: element count N.</summary>
    public required int ElementCount { get; init; }

    /// <summary><c>+0x04</c>: offset of the kd-tree root (section 11).</summary>
    public required int KdRootOffset { get; init; }

    /// <summary><c>+0x08</c>: ground-grid origin x, in 160-unit cells.</summary>
    public required int GroundOriginX { get; init; }

    /// <summary><c>+0x0C</c>: ground-grid origin y, in 160-unit cells.</summary>
    public required int GroundOriginY { get; init; }

    /// <summary><c>+0x10</c>: ground-grid columns.</summary>
    public required int GroundColumns { get; init; }

    /// <summary><c>+0x14</c>: ground-grid rows.</summary>
    public required int GroundRows { get; init; }

    /// <summary><c>+0x18</c>: offset of the ground cell table (columns x rows u32 offsets).</summary>
    public required int GroundCellTableOffset { get; init; }

    /// <summary><c>+0x1C</c>: ground record count.</summary>
    public required int GroundRecordCount { get; init; }

    /// <summary><c>+0x20</c>: offset of the 28-byte ground records.</summary>
    public required int GroundRecordsOffset { get; init; }

    /// <summary><c>+0x24</c>: offset of the N x 80-byte element array.</summary>
    public required int ElementsOffset { get; init; }

    /// <summary><c>+0x28</c>, raw [U]: an origin related to the region at <c>0xB8</c>.</summary>
    public required int RegionB8OriginX { get; init; }

    /// <summary><c>+0x2C</c>, raw [U].</summary>
    public required int RegionB8OriginY { get; init; }

    /// <summary><c>+0x30</c>: neighbour-mask grid width (0 on every world of both discs).</summary>
    public required int NeighbourMaskWidth { get; init; }

    /// <summary><c>+0x34</c>: neighbour-mask grid height (0 on every world of both discs).</summary>
    public required int NeighbourMaskHeight { get; init; }

    /// <summary><c>+0x38</c>: neighbour-mask grid offset (<c>0xB8</c> on every world; no code walks an empty grid).</summary>
    public required int NeighbourMaskOffset { get; init; }

    /// <summary><c>+0x3C</c>: shadow-mask origin x, in 12-unit cells.</summary>
    public required int ShadowMaskOriginX { get; init; }

    /// <summary><c>+0x40</c>: shadow-mask origin y, in 12-unit cells.</summary>
    public required int ShadowMaskOriginY { get; init; }

    /// <summary><c>+0x44</c>: shadow-mask width in cells (a multiple of 16 on every retail world).</summary>
    public required int ShadowMaskWidth { get; init; }

    /// <summary><c>+0x48</c>: shadow-mask height in cells (a multiple of 16 on every retail world).</summary>
    public required int ShadowMaskHeight { get; init; }

    /// <summary><c>+0x4C</c>: offset of the shadow mask (section 13.1).</summary>
    public required int ShadowMaskOffset { get; init; }

    /// <summary><c>+0x50</c>: element-group count (0 on every retail world).</summary>
    public required int GroupCount { get; init; }

    /// <summary><c>+0x54</c>: offset of the 24-byte element-group records.</summary>
    public required int GroupsOffset { get; init; }

    /// <summary><c>+0x58</c>: lowest texture cell number.</summary>
    public required int LowestTextureCell { get; init; }

    /// <summary><c>+0x5C</c>: highest texture cell number.</summary>
    public required int HighestTextureCell { get; init; }

    /// <summary><c>+0x60</c>: streamed-texture buffers to allocate, 128 KiB each.</summary>
    public required int StreamBufferCount { get; init; }

    /// <summary><c>+0x64</c>: offset of the texture cell table (section 9.2).</summary>
    public required int TextureCellTableOffset { get; init; }

    /// <summary>
    ///     <c>+0x68</c>: texture cell size as stored, f32; 720.0 on every retail world. The engine substitutes 960.0
    ///     for 0.0, which this property does not.
    /// </summary>
    public required float TextureCellSize { get; init; }

    /// <summary><c>+0x6C</c>: offset of the automap texture, or 0 for none (present on every retail world).</summary>
    public required int AutomapOffset { get; init; }

    /// <summary><c>+0x70</c>: a runtime buffer pointer, zero on disk.</summary>
    public required uint RuntimeWord70 { get; init; }

    /// <summary><c>+0x74</c>: a runtime buffer pointer, zero on disk.</summary>
    public required uint RuntimeWord74 { get; init; }

    /// <summary>Bytes of <c>0x70..0xB7</c> that are not zero: 0 on every world of both discs. Reported, not refused.</summary>
    public required int NonZeroReservedBytes { get; init; }

    /// <summary>Entries in the texture cell table: highest minus lowest plus one.</summary>
    public long TextureCellCount => (long)HighestTextureCell - LowestTextureCell + 1;

    /// <summary>Reads the header from the first <see cref="AreaLength" /> bytes; the caller has checked the length.</summary>
    public static BosWorldHeader Read(ReadOnlySpan<byte> section)
    {
        if (section.Length < AreaLength)
        {
            throw new ArgumentException("A world header needs 0xB8 bytes.", nameof(section));
        }

        var nonZero = 0;
        foreach (var b in section[RuntimeWordsOffset..AreaLength])
        {
            if (b != 0)
            {
                nonZero++;
            }
        }

        return new BosWorldHeader
        {
            ElementCount = I32(section, 0x00),
            KdRootOffset = I32(section, 0x04),
            GroundOriginX = I32(section, 0x08),
            GroundOriginY = I32(section, 0x0C),
            GroundColumns = I32(section, 0x10),
            GroundRows = I32(section, 0x14),
            GroundCellTableOffset = I32(section, 0x18),
            GroundRecordCount = I32(section, 0x1C),
            GroundRecordsOffset = I32(section, 0x20),
            ElementsOffset = I32(section, 0x24),
            RegionB8OriginX = I32(section, 0x28),
            RegionB8OriginY = I32(section, 0x2C),
            NeighbourMaskWidth = I32(section, 0x30),
            NeighbourMaskHeight = I32(section, 0x34),
            NeighbourMaskOffset = I32(section, 0x38),
            ShadowMaskOriginX = I32(section, 0x3C),
            ShadowMaskOriginY = I32(section, 0x40),
            ShadowMaskWidth = I32(section, 0x44),
            ShadowMaskHeight = I32(section, 0x48),
            ShadowMaskOffset = I32(section, 0x4C),
            GroupCount = I32(section, 0x50),
            GroupsOffset = I32(section, 0x54),
            LowestTextureCell = I32(section, 0x58),
            HighestTextureCell = I32(section, 0x5C),
            StreamBufferCount = I32(section, 0x60),
            TextureCellTableOffset = I32(section, 0x64),
            TextureCellSize = BinaryPrimitives.ReadSingleLittleEndian(section[0x68..]),
            AutomapOffset = I32(section, 0x6C),
            RuntimeWord70 = BinaryPrimitives.ReadUInt32LittleEndian(section[0x70..]),
            RuntimeWord74 = BinaryPrimitives.ReadUInt32LittleEndian(section[0x74..]),
            NonZeroReservedBytes = nonZero
        };
    }

    private static int I32(ReadOnlySpan<byte> section, int at)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(section[at..]);
    }
}
