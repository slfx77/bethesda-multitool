using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One entry of the texture cell table (spec 9.2): an offset and size into the level's texture pack.</summary>
/// <param name="CellNumber">The cell number, row x 100 + column.</param>
/// <param name="Offset">Offset of the cell's chunk in the pack.</param>
/// <param name="Size">Bytes of the chunk; 0 = no chunk for this cell.</param>
internal readonly record struct BosWorldTextureCell(int CellNumber, int Offset, int Size)
{
    /// <summary>True when the cell has no chunk.</summary>
    public bool IsEmpty => Size == 0;

    /// <summary>One past the chunk's last byte in the pack.</summary>
    public long End => (long)Offset + Size;
}

/// <summary>
///     The world section (DDF slot 0, type 5) of a Fallout: Brotherhood of Steel level, on either console
///     (docs/formats/bos-level-worlds.md sections 3, 4, 10, 11, 12, 13): the header, the 80-byte elements and their
///     payloads, the kd-tree, the ground tables, the texture cell table, the raw tables the spec does not settle, and a
///     region census over all of them.
///     <para>
///         ⚑ Every offset is resolved relative to the section and VALIDATED against the section length before it is
///         used, so a hostile section is refused with a reason rather than read out of bounds: a header offset or table
///         past the end, a count that cannot fit, a payload outside the section, a kd-tree that cannot be walked, an
///         unterminated ground list. Consistency facts (kd membership and bounds, reserved bytes, the census) are
///         REPORTED and never refused.
///     </para>
///     <para>
///         ⚑ Measured on the retail discs (scripts/census_worlds.py, 2026-10-11): 54 PS2 worlds holding 81,291 elements
///         (1,078 water) and 53 Xbox worlds holding 78,167 (1,061 water); 69,938 / 67,088 ground records over 4,359 /
///         4,268 patches; 6,505 distinct VIF packets / 6,392 distinct mesh records; every census clean. The platform is
///         the caller's choice (see <see cref="BosPlatform" /> and <see cref="TryDetectPlatform" />).
///     </para>
///     <para>
///         ⚠ Kept raw or unsized: the region at <c>0xB8</c> (<see cref="RegionB8" />, [U]); the shadow mask's bits
///         (<see cref="ShadowMask" />); the automap (<see cref="Automap" />; its extent comes from the texture header
///         rules BMT's own readers use: a PS2 <c>.tex</c> is its GIF offset at <c>+0x10</c> plus 16 x the qwords at
///         <c>+6</c> (<see cref="BosTexture" />), an Xbox P8 texture its data offset plus 1,024 plus width x height
///         (<see cref="BosXboxTexture" />); measured to end exactly where the next region starts on 54 / 53 worlds);
///         the element groups (<see cref="Groups" />, count 0 on every retail world); every reserved field.
///     </para>
/// </summary>
internal sealed class BosWorldFile
{
    /// <summary>Bytes per element-group record.</summary>
    public const int GroupLength = 24;

    /// <summary>Bytes per texture cell table entry.</summary>
    public const int TextureCellEntryLength = 8;

    /// <summary>Bytes per neighbour-mask cell (a u16 grid).</summary>
    public const int NeighbourMaskCellLength = 2;

    /// <summary>Bytes of an Xbox automap header before its data offset may point (BosXboxTexture's header).</summary>
    private const int XboxTextureHeaderLength = BosXboxTexture.HeaderLength;

    /// <summary>Bytes of a PS2 <c>.tex</c> header read for its extent: through the GIF offset at <c>+0x10</c>.</summary>
    private const int Ps2TextureExtentFieldsLength = 0x14;

    /// <summary>Bytes of an Xbox P8 header read for its extent: through the data offset at <c>+8</c>.</summary>
    private const int XboxTextureExtentFieldsLength = 0x0C;

    private BosWorldFile(string name, BosPlatform platform, ReadOnlyMemory<byte> section, BosWorldHeader header,
        IReadOnlyList<BosWorldElement> elements, BosWorldPayloads payloads)
    {
        Name = name;
        Platform = platform;
        Section = section;
        Header = header;
        Elements = elements;
        Payloads = payloads;
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>The console the section was read as.</summary>
    public BosPlatform Platform { get; }

    /// <summary>The whole world section.</summary>
    public ReadOnlyMemory<byte> Section { get; }

    /// <summary>The header.</summary>
    public BosWorldHeader Header { get; }

    /// <summary>The elements, in array order.</summary>
    public IReadOnlyList<BosWorldElement> Elements { get; }

    /// <summary>The distinct element payloads (PS2 packets or Xbox mesh records, and water records).</summary>
    public BosWorldPayloads Payloads { get; }

    /// <summary>The kd-tree.</summary>
    public required BosWorldKdTree KdTree { get; init; }

    /// <summary>The ground tables.</summary>
    public required BosWorldGround Ground { get; init; }

    /// <summary>The texture cell table, one entry per cell number from the lowest to the highest.</summary>
    public required IReadOnlyList<BosWorldTextureCell> TextureCells { get; init; }

    /// <summary>The element-group records, raw, 24 bytes each (count 0 on every retail world).</summary>
    public required IReadOnlyList<ReadOnlyMemory<byte>> Groups { get; init; }

    /// <summary>The shadow mask's bytes, raw (width x height / 8; empty when either dimension is 0).</summary>
    public required ReadOnlyMemory<byte> ShadowMask { get; init; }

    /// <summary>The automap's bytes, raw; empty when there is none or its header gives no extent that fits.</summary>
    public required ReadOnlyMemory<byte> Automap { get; init; }

    /// <summary>The region census, built once every region is known.</summary>
    public BosWorldRegionCensus Census { get; private set; } = null!;

    /// <summary>The region at <c>0xB8</c>, raw, from <c>0xB8</c> to the next region the census found.</summary>
    public ReadOnlyMemory<byte> RegionB8
    {
        get
        {
            foreach (var region in Census.Regions)
            {
                if (region.Kind == BosWorldRegionKind.RegionB8)
                {
                    return Section.Slice(region.Start, region.Length);
                }
            }

            return ReadOnlyMemory<byte>.Empty;
        }
    }

    /// <summary>True when <c>[offset, offset + length)</c> lies inside a section of <paramref name="sectionLength" /> bytes.</summary>
    public static bool Fits(int sectionLength, long offset, long length)
    {
        return offset >= 0 && length >= 0 && offset <= sectionLength && length <= sectionLength - offset;
    }

    /// <summary>
    ///     Chooses the console from the elements' <c>+0x08</c> word: every non-water element 1 is the Xbox, every one 2
    ///     or more is the PS2 (spec 4: the PS2 packet length in qwords; measured 14 or more on all 80,213 PS2 drawable
    ///     elements and 1 on all 77,106 Xbox ones). A world with no drawable element, or whose elements disagree, is not
    ///     decided.
    /// </summary>
    public static bool TryDetectPlatform(ReadOnlySpan<byte> section, out BosPlatform platform, out string error)
    {
        platform = default;
        if (section.Length < BosWorldHeader.AreaLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{section.Length} bytes is shorter than the {BosWorldHeader.AreaLength}-byte world header.");
            return false;
        }

        var count = BinaryPrimitives.ReadInt32LittleEndian(section);
        var at = BinaryPrimitives.ReadInt32LittleEndian(section[0x24..]);
        if (count < 0 || !Fits(section.Length, at, (long)count * BosWorldElement.Length))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{count} elements at {at} are not inside the {section.Length}-byte section.");
            return false;
        }

        var ones = 0;
        var more = 0;
        var other = 0;
        for (var i = 0; i < count; i++)
        {
            var element = section.Slice(at + i * BosWorldElement.Length, BosWorldElement.Length);
            if ((BinaryPrimitives.ReadUInt16LittleEndian(element[0x3C..]) & BosWorldElement.WaterFlag) != 0)
            {
                continue;
            }

            var word = BinaryPrimitives.ReadUInt32LittleEndian(element[0x08..]);
            if (word == 1)
            {
                ones++;
            }
            else if (word >= 2)
            {
                more++;
            }
            else
            {
                other++;
            }
        }

        if (ones > 0 && more == 0 && other == 0)
        {
            platform = BosPlatform.Xbox;
        }
        else if (more > 0 && ones == 0 && other == 0)
        {
            platform = BosPlatform.Ps2;
        }
        else
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the drawable elements' +0x08 words do not decide the console ({ones} read 1, {more} read 2 or more, {other} read 0).");
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>Parses a world section, throwing <see cref="InvalidDataException" /> when it does not fit.</summary>
    public static BosWorldFile Parse(ReadOnlyMemory<byte> section, BosPlatform platform, string name)
    {
        if (!TryParse(section, platform, name, out var world, out var error))
        {
            throw new InvalidDataException(error);
        }

        return world;
    }

    /// <summary>Parses a world section as <paramref name="platform" />, reporting why rather than throwing.</summary>
    public static bool TryParse(ReadOnlyMemory<byte> section, BosPlatform platform, string name,
        out BosWorldFile world, out string error)
    {
        world = null!;
        var bytes = section.Span;
        if (bytes.Length < BosWorldHeader.AreaLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: {bytes.Length} bytes is shorter than the {BosWorldHeader.AreaLength}-byte world header.");
            return false;
        }

        var header = BosWorldHeader.Read(bytes);
        if (!TryCheckHeader(bytes.Length, header, name, out error))
        {
            return false;
        }

        var elements = new BosWorldElement[header.ElementCount];
        for (var i = 0; i < elements.Length; i++)
        {
            elements[i] = BosWorldElement.Read(bytes.Slice(header.ElementsOffset + i * BosWorldElement.Length,
                BosWorldElement.Length), i);
        }

        if (!BosWorldPayloads.TryRead(bytes, section, platform, elements, name, out var payloads, out error) ||
            !BosWorldKdTree.TryRead(bytes, header.KdRootOffset, elements, name, out var tree, out error) ||
            !BosWorldGround.TryRead(bytes, section, header, name, out var ground, out error) ||
            !TryReadTextureCells(bytes, header, name, out var cells, out error))
        {
            return false;
        }

        var groups = new ReadOnlyMemory<byte>[header.GroupCount];
        for (var i = 0; i < groups.Length; i++)
        {
            groups[i] = section.Slice(header.GroupsOffset + i * GroupLength, GroupLength);
        }

        var automapLength = AutomapLength(bytes, header, platform);
        world = new BosWorldFile(name, platform, section, header, elements, payloads)
        {
            KdTree = tree,
            Ground = ground,
            TextureCells = cells,
            Groups = groups,
            ShadowMask = section.Slice(header.ShadowMaskOffset, (int)ShadowMaskLength(header)),
            Automap = section.Slice(automapLength == 0 ? 0 : header.AutomapOffset, automapLength)
        };
        world.Census = BosWorldRegionCensus.Check(bytes, world.CollectRegions());
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     Every region the reader found, before the census closes and sorts them (see
    ///     <see cref="BosWorldRegionCensus" /> for how they are formed). Exposed so a check can be rerun on a changed
    ///     region set, as the census controls do.
    /// </summary>
    public IEnumerable<BosWorldRegion> CollectRegions()
    {
        var h = Header;
        yield return new BosWorldRegion(BosWorldRegionKind.Header, 0, BosWorldHeader.AreaLength, false);
        yield return new BosWorldRegion(BosWorldRegionKind.RegionB8, BosWorldHeader.AreaLength,
            BosWorldHeader.AreaLength, true);
        var neighbour = (long)h.NeighbourMaskWidth * h.NeighbourMaskHeight * NeighbourMaskCellLength;
        yield return Sized(BosWorldRegionKind.NeighbourMask, h.NeighbourMaskOffset, neighbour);
        yield return Sized(BosWorldRegionKind.ShadowMask, h.ShadowMaskOffset, ShadowMask.Length);
        yield return Sized(BosWorldRegionKind.Automap, h.AutomapOffset, Automap.Length);
        foreach (var patch in Ground.Patches)
        {
            yield return Sized(BosWorldRegionKind.GroundPatch, patch.Offset, patch.Length);
        }

        yield return Sized(BosWorldRegionKind.GroundRecords, h.GroundRecordsOffset,
            (long)h.GroundRecordCount * BosGroundRecord.Length);
        var lists = new HashSet<int>();
        for (var c = 0; c < Ground.CellListOffsets.Count; c++)
        {
            if (lists.Add(Ground.CellListOffsets[c]))
            {
                yield return Sized(BosWorldRegionKind.GroundCellList, Ground.CellListOffsets[c],
                    BosWorldGround.ListLength(Ground.CellLists[c]));
            }
        }

        yield return Sized(BosWorldRegionKind.GroundCellTable, h.GroundCellTableOffset,
            4L * h.GroundColumns * h.GroundRows);
        yield return new BosWorldRegion(BosWorldRegionKind.KdTree, KdTree.Start, KdTree.End, false);
        yield return Sized(BosWorldRegionKind.Elements, h.ElementsOffset, (long)h.ElementCount * BosWorldElement.Length);
        yield return Sized(BosWorldRegionKind.Groups, h.GroupsOffset, (long)h.GroupCount * GroupLength);
        foreach (var region in PayloadRegions())
        {
            yield return region;
        }

        yield return Sized(BosWorldRegionKind.TextureCellTable, h.TextureCellTableOffset,
            h.TextureCellCount * TextureCellEntryLength);
    }

    /// <summary>
    ///     The furthest chunk end over the non-empty cells, or -1 unless every non-empty chunk starts on a 2,048-byte
    ///     boundary at or past 2,048 (the pack opens with 2,048 zero bytes, spec 9.2). The pack section is the one whose
    ///     length equals this (the plan's fallback when no long name verifies; unique and equal to the named pack on
    ///     54 of 54 PS2 and 53 of 53 Xbox levels, census_pack_and_record.py).
    /// </summary>
    public long PackLengthFromCells()
    {
        long end = 0;
        foreach (var cell in TextureCells)
        {
            if (cell.IsEmpty)
            {
                continue;
            }

            if (cell.Offset < BosClumpFile.SectorLength || cell.Offset % BosClumpFile.SectorLength != 0)
            {
                return -1;
            }

            end = Math.Max(end, cell.End);
        }

        return end;
    }

    private static BosWorldRegion Sized(BosWorldRegionKind kind, int offset, long length)
    {
        return new BosWorldRegion(kind, offset, (int)(offset + length), false);
    }

    private IEnumerable<BosWorldRegion> PayloadRegions()
    {
        foreach (var packet in Payloads.Packets)
        {
            yield return Sized(BosWorldRegionKind.Ps2Packet, packet.Offset, packet.Length);
        }

        foreach (var water in Payloads.WaterRecords)
        {
            yield return Sized(BosWorldRegionKind.WaterRecord, water.Offset, BosWorldWaterRecord.Length);
        }

        var blocks = new HashSet<int>();
        var buffers = new HashSet<(int, int)>();
        foreach (var mesh in Payloads.MeshRecords)
        {
            yield return Sized(BosWorldRegionKind.XboxMeshRecord, mesh.Offset, BosWorldPayloads.XboxMeshRecordLength);
            if (blocks.Add(mesh.VertexBlockOffset))
            {
                yield return Sized(BosWorldRegionKind.XboxVertexBlock, mesh.VertexBlockOffset, mesh.VertexBlockLength);
            }

            if (buffers.Add((mesh.IndexBufferOffset, mesh.IndexCount)))
            {
                yield return Sized(BosWorldRegionKind.XboxIndexBuffer, mesh.IndexBufferOffset, mesh.IndexBufferLength);
            }
        }
    }

    /// <summary>Every header offset and table extent the parse relies on, checked before anything is read.</summary>
    private static bool TryCheckHeader(int length, BosWorldHeader h, string name, out string error)
    {
        var checks = new (string Field, bool Ok)[]
        {
            ("+0x24 elements", h.ElementCount >= 0 &&
                               Fits(length, h.ElementsOffset, (long)h.ElementCount * BosWorldElement.Length)),
            ("+0x04 kd-tree root", h.KdRootOffset >= 0 && h.KdRootOffset < length),
            ("+0x18 ground cell table", Fits(length, h.GroundCellTableOffset, 0)),
            ("+0x20 ground records", Fits(length, h.GroundRecordsOffset, 0)),
            ("+0x38 neighbour mask", h.NeighbourMaskWidth >= 0 && h.NeighbourMaskHeight >= 0 &&
                                     Fits(length, h.NeighbourMaskOffset,
                                         (long)h.NeighbourMaskWidth * h.NeighbourMaskHeight * NeighbourMaskCellLength)),
            ("+0x4C shadow mask", h.ShadowMaskWidth >= 0 && h.ShadowMaskHeight >= 0 &&
                                  Fits(length, h.ShadowMaskOffset, ShadowMaskLength(h))),
            ("+0x54 element groups", h.GroupCount >= 0 &&
                                     Fits(length, h.GroupsOffset, (long)h.GroupCount * GroupLength)),
            ("+0x64 texture cell table", h.TextureCellCount >= 0 &&
                                         Fits(length, h.TextureCellTableOffset,
                                             h.TextureCellCount * TextureCellEntryLength)),
            ("+0x6C automap", h.AutomapOffset >= 0 && h.AutomapOffset < length)
        };

        foreach (var (field, ok) in checks)
        {
            if (!ok)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: header {field} does not lie inside the {length}-byte section.");
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    private static long ShadowMaskLength(BosWorldHeader h)
    {
        return ((long)Math.Max(h.ShadowMaskWidth, 0) * Math.Max(h.ShadowMaskHeight, 0) + 7) / 8;
    }

    /// <summary>The automap's extent from its own header, or 0 when there is none or the header gives none that fits.</summary>
    private static int AutomapLength(ReadOnlySpan<byte> section, BosWorldHeader h, BosPlatform platform)
    {
        var at = h.AutomapOffset;
        if (at == 0)
        {
            return 0;
        }

        long extent;
        if (platform == BosPlatform.Ps2)
        {
            if (!Fits(section.Length, at, Ps2TextureExtentFieldsLength))
            {
                return 0;
            }

            var qwords = BinaryPrimitives.ReadUInt16LittleEndian(section[(at + 6)..]);
            var gif = BinaryPrimitives.ReadUInt32LittleEndian(section[(at + 0x10)..]);
            extent = gif == 0 || qwords == 0 ? 0 : gif + 16L * qwords;
        }
        else
        {
            if (!Fits(section.Length, at, XboxTextureExtentFieldsLength))
            {
                return 0;
            }

            var width = BinaryPrimitives.ReadUInt16LittleEndian(section[at..]);
            var height = BinaryPrimitives.ReadUInt16LittleEndian(section[(at + 2)..]);
            var data = BinaryPrimitives.ReadUInt32LittleEndian(section[(at + 8)..]);
            extent = data < XboxTextureHeaderLength ? 0 : data + BosXboxTexture.PaletteLength + (long)width * height;
        }

        return extent > 0 && Fits(section.Length, at, extent) ? (int)extent : 0;
    }

    private static bool TryReadTextureCells(ReadOnlySpan<byte> section, BosWorldHeader h, string name,
        out IReadOnlyList<BosWorldTextureCell> cells, out string error)
    {
        var list = new BosWorldTextureCell[h.TextureCellCount];
        for (var i = 0; i < list.Length; i++)
        {
            var at = h.TextureCellTableOffset + i * TextureCellEntryLength;
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(section[at..]);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(section[(at + 4)..]);
            if (offset > int.MaxValue || size > int.MaxValue)
            {
                cells = [];
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: texture cell {h.LowestTextureCell + i} names {size} bytes at {offset}, past any pack.");
                return false;
            }

            list[i] = new BosWorldTextureCell(h.LowestTextureCell + i, (int)offset, (int)size);
        }

        cells = list;
        error = string.Empty;
        return true;
    }
}
