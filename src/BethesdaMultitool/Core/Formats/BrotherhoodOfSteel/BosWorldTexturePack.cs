using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One 16 x 16-texel block of a world texture, as its block group lists it (docs/formats/bos-level-worlds.md 9.4).
/// </summary>
/// <param name="Column">The block's column in the texture's block grid.</param>
/// <param name="Row">The block's row in the texture's block grid.</param>
/// <param name="Offset">
///     Where the block's bitstream starts, relative to the CHUNK (the stored offset is relative to the descriptor).
/// </param>
internal readonly record struct BosWorldTextureBlock(int Column, int Row, int Offset);

/// <summary>
///     One block group of a world texture's data area (spec 9.4): four signed bytes naming an inclusive rectangle of
///     blocks, then one u32 block offset per block, relative to the descriptor, rows <see cref="Y0" /> to
///     <see cref="Y1" /> outer and columns inner.
/// </summary>
internal sealed class BosWorldTextureBlockGroup
{
    /// <summary>First block column.</summary>
    public required int X0 { get; init; }

    /// <summary>First block row.</summary>
    public required int Y0 { get; init; }

    /// <summary>Last block column (inclusive).</summary>
    public required int X1 { get; init; }

    /// <summary>Last block row (inclusive).</summary>
    public required int Y1 { get; init; }

    /// <summary>
    ///     The stored block offsets, relative to the descriptor, in storage order (row-major over the rectangle).
    /// </summary>
    public required IReadOnlyList<uint> BlockOffsets { get; init; }
}

/// <summary>
///     One texture descriptor of a texture pack chunk (spec 9.3), every field as stored, plus the data area it points
///     at (spec 9.4): the palette-block offset and the block groups.
///     <para>
///         Layout by console: PS2 descriptors are <c>0x40</c> bytes (u16 width, u16 height, u16 <c>+0x04</c> not
///         established, <c>+0x06</c> zero, u32 flags at <c>+0x08</c>, the TEX0 low word at <c>+0x0C</c>, u32 data
///         offset at <c>+0x10</c>, the rest zero); Xbox descriptors are <c>0x38</c> bytes (u16 width, u16 height, u32
///         flags at <c>+0x04</c>, u32 data offset at <c>+0x08</c>, the rest zero). Offsets in the data area are relative
///         to the descriptor.
///     </para>
///     <para>
///         A descriptor whose data area cannot be read carries the reason in <see cref="Problem" /> instead of
///         refusing the whole pack, so one malformed texture costs only its own element.
///     </para>
/// </summary>
internal sealed class BosWorldTextureDescriptor
{
    /// <summary>Position among the chunk's descriptors.</summary>
    public required int Index { get; init; }

    /// <summary>
    ///     Byte offset in the chunk: <c>0x40 + Index x stride</c>, the value an element stores at <c>+0x30</c>.
    /// </summary>
    public required int Offset { get; init; }

    /// <summary><c>+0x00</c>: width in texels.</summary>
    public required int Width { get; init; }

    /// <summary><c>+0x02</c>: height in texels.</summary>
    public required int Height { get; init; }

    /// <summary>
    ///     The flags word (PS2 <c>+0x08</c>, Xbox <c>+0x04</c>): <c>0x10C</c> on every retail descriptor of both discs.
    /// </summary>
    public required uint Flags { get; init; }

    /// <summary>The data offset (PS2 <c>+0x10</c>, Xbox <c>+0x08</c>), relative to the descriptor, as stored.</summary>
    public required uint DataOffset { get; init; }

    /// <summary>
    ///     PS2 <c>+0x04</c>, raw (not established, spec 9.3 [U]); 0 on the Xbox, whose <c>+0x04</c> is the flags.
    /// </summary>
    public required ushort Ps2Word04 { get; init; }

    /// <summary>PS2 <c>+0x0C</c>, raw: the TEX0 low word (PSMT8, TW = TH = 10 on retail); 0 on the Xbox.</summary>
    public required uint Ps2Tex0 { get; init; }

    /// <summary>
    ///     True when the bytes the spec calls zero are zero (PS2 <c>+0x06</c> and <c>+0x14..+0x3F</c>, Xbox
    ///     <c>+0x0C..+0x37</c>), as on every retail descriptor. Reported, not refused.
    /// </summary>
    public required bool ReservedBytesZero { get; init; }

    /// <summary>The descriptor's own bytes (one stride), raw.</summary>
    public required ReadOnlyMemory<byte> Raw { get; init; }

    /// <summary>
    ///     The u32 at the data area: the palette block's offset relative to the descriptor, as stored (0 when unread).
    /// </summary>
    public required uint PaletteOffset { get; init; }

    /// <summary>The block groups in storage order (empty when the data area could not be read).</summary>
    public required IReadOnlyList<BosWorldTextureBlockGroup> Groups { get; init; }

    /// <summary>Every listed block, in storage order, with its chunk offset.</summary>
    public required IReadOnlyList<BosWorldTextureBlock> Blocks { get; init; }

    /// <summary>One past the group list's <c>0xFF</c> terminator, relative to the chunk (0 when unread).</summary>
    public required int DataEnd { get; init; }

    /// <summary>Why the data area could not be read, or null when it is well formed.</summary>
    public required string? Problem { get; init; }

    /// <summary>Columns of 16 x 16 blocks: <c>ceil(Width / 16)</c>.</summary>
    public int BlockColumns => (Width + BosWorldTextureCodec.BlockSide - 1) / BosWorldTextureCodec.BlockSide;

    /// <summary>Rows of 16 x 16 blocks: <c>ceil(Height / 16)</c>.</summary>
    public int BlockRows => (Height + BosWorldTextureCodec.BlockSide - 1) / BosWorldTextureCodec.BlockSide;

    /// <summary>Grid blocks the groups do not list; never sampled (spec 9.4), decoded as index 0 and uncovered.</summary>
    public int MissingBlocks => Problem is null ? BlockColumns * BlockRows - Blocks.Count : 0;

    /// <summary>The palette block's offset relative to the chunk.</summary>
    public long PaletteBlockOffset => (long)Offset + PaletteOffset;
}

/// <summary>
///     One cell's chunk of a texture pack (spec 9.2, 9.3): <c>+0x00</c> u32 descriptor count K, <c>+0x04..+0x3F</c>
///     zero, then K descriptors at the console's stride; palette blocks, block bitstreams and data areas follow.
/// </summary>
internal sealed class BosWorldTextureChunk
{
    /// <summary>The texture cell number (row x 100 + column).</summary>
    public required int CellNumber { get; init; }

    /// <summary>Byte offset of the chunk in the pack.</summary>
    public required int PackOffset { get; init; }

    /// <summary>The chunk's bytes; every offset below is relative to its start.</summary>
    public required ReadOnlyMemory<byte> Bytes { get; init; }

    /// <summary>The console the chunk was read as.</summary>
    public required BosPlatform Platform { get; init; }

    /// <summary>True when <c>+0x04..+0x3F</c> is zero, as on every retail chunk. Reported, not refused.</summary>
    public required bool HeaderReservedZero { get; init; }

    /// <summary>
    ///     The descriptors in storage order (K of them; 0 on the 632 PS2 and 606 Xbox retail chunks with none).
    /// </summary>
    public required IReadOnlyList<BosWorldTextureDescriptor> Descriptors { get; init; }

    /// <summary>Bytes of the chunk.</summary>
    public int Length => Bytes.Length;

    /// <summary>
    ///     The descriptor an element names by its <c>+0x30</c> byte offset, or false when the offset is not a
    ///     descriptor start of this chunk.
    /// </summary>
    public bool TryGetDescriptor(uint offset, out BosWorldTextureDescriptor descriptor)
    {
        descriptor = null!;
        var stride = BosWorldTexturePack.DescriptorStride(Platform);
        if (offset < BosWorldTexturePack.ChunkHeaderLength)
        {
            return false;
        }

        var relative = (long)offset - BosWorldTexturePack.ChunkHeaderLength;
        var index = relative / stride;
        if (relative % stride != 0 || index >= Descriptors.Count)
        {
            return false;
        }

        descriptor = Descriptors[(int)index];
        return true;
    }
}

/// <summary>
///     A level's streamed texture pack (docs/formats/bos-level-worlds.md section 9): the <c>_T</c> clump section named
///     by the long name plus <c>.tex</c> (<see cref="BosLevel.TexturePack" />), cut into one chunk per non-empty texture
///     cell of the world's cell table, each chunk read into its descriptors and their block groups. Decoding a
///     descriptor's pixels is <see cref="BosWorldTextureCodec" />.
///     <para>
///         ⚑ Measured on the retail discs (scripts/census_pack_structure.py, 2026-10-11): PS2 2,816 chunks (632 with no
///         descriptor) holding 79,449 descriptors over 54 packs; Xbox 2,696 chunks (606 empty) holding 76,342 over 53;
///         every descriptor is named by exactly one element (<c>+0x34</c> cell, <c>+0x30</c> offset) and every
///         textured element names a descriptor (764 drawable elements on each disc have cell 0 and no texture); flags
///         <c>0x10C</c> and the reserved bytes zero on all; every group lies inside the
///         <c>ceil(w / 16) x ceil(h / 16)</c> grid; 41,698 PS2 and 40,123 Xbox textures omit blocks.
///     </para>
///     <para>
///         Hostile input: a cell naming bytes outside the pack, a chunk shorter than its 0x40-byte header or whose K
///         descriptors do not fit refuse the pack; a descriptor whose dimensions are 0 or above
///         <see cref="MaxDimension" />, whose data area, palette offset or block offsets leave the chunk, whose group
///         list has no terminator, or whose groups leave the block grid or repeat a block carries a
///         <see cref="BosWorldTextureDescriptor.Problem" />. Consistency facts (the 2,048 zero bytes the pack opens with,
///         the reserved bytes) are reported, never refused.
///     </para>
/// </summary>
internal sealed class BosWorldTexturePack
{
    /// <summary>Bytes of a chunk before its first descriptor.</summary>
    public const int ChunkHeaderLength = 0x40;

    /// <summary>Zero bytes the pack opens with (spec 9.2).</summary>
    public const int LeadLength = 2048;

    /// <summary>PS2 descriptor stride.</summary>
    public const int Ps2DescriptorStride = 0x40;

    /// <summary>Xbox descriptor stride.</summary>
    public const int XboxDescriptorStride = 0x38;

    /// <summary>Where a PS2 descriptor keeps its data offset.</summary>
    public const int Ps2DataOffsetField = 0x10;

    /// <summary>Where an Xbox descriptor keeps its data offset.</summary>
    public const int XboxDataOffsetField = 0x08;

    /// <summary>
    ///     The largest width or height accepted: 1,024, the size the PS2 descriptors' TEX0 states (TW = TH = 10). The
    ///     widest retail texture is 1,023 texels (Xbox; 639 on the PS2) and the tallest 511.
    /// </summary>
    public const int MaxDimension = 1024;

    /// <summary>The first byte of a group that ends the group list.</summary>
    public const byte GroupListTerminator = 0xFF;

    private const int GroupHeaderLength = 4;
    private const int BlockOffsetLength = 4;

    private readonly Dictionary<int, BosWorldTextureChunk> _byCell;

    private BosWorldTexturePack(string name, BosPlatform platform, ReadOnlyMemory<byte> bytes,
        IReadOnlyList<BosWorldTextureChunk> chunks, bool leadingBytesZero)
    {
        Name = name;
        Platform = platform;
        Bytes = bytes;
        Chunks = chunks;
        LeadingBytesZero = leadingBytesZero;
        _byCell = chunks.ToDictionary(c => c.CellNumber);
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>The console the pack was read as.</summary>
    public BosPlatform Platform { get; }

    /// <summary>The whole pack section.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>One chunk per non-empty texture cell, in cell order.</summary>
    public IReadOnlyList<BosWorldTextureChunk> Chunks { get; }

    /// <summary>True when the pack opens with <see cref="LeadLength" /> zero bytes, as every retail pack does.</summary>
    public bool LeadingBytesZero { get; }

    /// <summary>
    ///     The descriptor stride for <paramref name="platform" />: <c>0x40</c> on the PS2, <c>0x38</c> on the Xbox.
    /// </summary>
    public static int DescriptorStride(BosPlatform platform)
    {
        return platform == BosPlatform.Ps2 ? Ps2DescriptorStride : XboxDescriptorStride;
    }

    /// <summary>Where a descriptor keeps its data offset on <paramref name="platform" />.</summary>
    public static int DataOffsetField(BosPlatform platform)
    {
        return platform == BosPlatform.Ps2 ? Ps2DataOffsetField : XboxDataOffsetField;
    }

    /// <summary>Reads the pack of <paramref name="world" />, using its texture cell table and console.</summary>
    public static bool TryRead(ReadOnlyMemory<byte> pack, BosWorldFile world, string name,
        out BosWorldTexturePack texturePack, out string error)
    {
        ArgumentNullException.ThrowIfNull(world);
        return TryRead(pack, world.TextureCells, world.Platform, name, out texturePack, out error);
    }

    /// <summary>
    ///     Reads a pack whose chunks <paramref name="cells" /> locate (the world header's cell table, spec 9.2), as
    ///     <paramref name="platform" />, reporting why rather than throwing.
    /// </summary>
    public static bool TryRead(ReadOnlyMemory<byte> pack, IReadOnlyList<BosWorldTextureCell> cells, BosPlatform platform,
        string name, out BosWorldTexturePack texturePack, out string error)
    {
        ArgumentNullException.ThrowIfNull(cells);
        texturePack = null!;
        var chunks = new List<BosWorldTextureChunk>();
        var seen = new HashSet<int>();
        foreach (var cell in cells)
        {
            if (cell.IsEmpty)
            {
                continue;
            }

            if (!seen.Add(cell.CellNumber))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: texture cell {cell.CellNumber} is listed twice.");
                return false;
            }

            if (!TryReadChunk(pack, cell, platform, name, out var chunk, out error))
            {
                return false;
            }

            chunks.Add(chunk);
        }

        var lead = pack.Span[..Math.Min(LeadLength, pack.Length)];
        var leadingZero = pack.Length >= LeadLength && !lead.ContainsAnyExcept((byte)0);
        texturePack = new BosWorldTexturePack(name, platform, pack, chunks, leadingZero);
        error = string.Empty;
        return true;
    }

    /// <summary>The chunk of texture cell <paramref name="cellNumber" />, or false when the cell has none.</summary>
    public bool TryGetChunk(int cellNumber, out BosWorldTextureChunk chunk)
    {
        return _byCell.TryGetValue(cellNumber, out chunk!);
    }

    /// <summary>
    ///     The chunk and descriptor an element names: its <c>+0x34</c> cell and its <c>+0x30</c> descriptor offset.
    ///     Always use the element's own cell: on 592 PS2 elements it is a neighbour of the cell holding the box centre
    ///     (spec 9.2). False for an untextured element (cell 0) and for a reference that names no descriptor.
    /// </summary>
    public bool TryFind(BosWorldElement element, out BosWorldTextureChunk chunk,
        out BosWorldTextureDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(element);
        chunk = null!;
        descriptor = null!;
        if (element.TextureCell == 0 || !_byCell.TryGetValue(element.TextureCell, out var found))
        {
            return false;
        }

        chunk = found;
        return found.TryGetDescriptor(element.DescriptorOffset, out descriptor);
    }

    private static bool TryReadChunk(ReadOnlyMemory<byte> pack, BosWorldTextureCell cell, BosPlatform platform,
        string name, out BosWorldTextureChunk chunk, out string error)
    {
        chunk = null!;
        if (!BosWorldFile.Fits(pack.Length, cell.Offset, cell.Size))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: texture cell {cell.CellNumber} names {cell.Size} bytes at {cell.Offset}, outside the {pack.Length}-byte pack.");
            return false;
        }

        if (cell.Size < ChunkHeaderLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: texture cell {cell.CellNumber}'s {cell.Size}-byte chunk is shorter than its {ChunkHeaderLength}-byte header.");
            return false;
        }

        var memory = pack.Slice(cell.Offset, cell.Size);
        var bytes = memory.Span;
        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        var stride = DescriptorStride(platform);
        if (ChunkHeaderLength + (long)count * stride > cell.Size)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: texture cell {cell.CellNumber}'s chunk declares {count} descriptors, which do not fit its {cell.Size} bytes.");
            return false;
        }

        var descriptors = new BosWorldTextureDescriptor[count];
        for (var i = 0; i < descriptors.Length; i++)
        {
            descriptors[i] = ReadDescriptor(memory, i, platform);
        }

        chunk = new BosWorldTextureChunk
        {
            CellNumber = cell.CellNumber,
            PackOffset = cell.Offset,
            Bytes = memory,
            Platform = platform,
            HeaderReservedZero = !bytes[4..ChunkHeaderLength].ContainsAnyExcept((byte)0),
            Descriptors = descriptors
        };
        error = string.Empty;
        return true;
    }

    private static BosWorldTextureDescriptor ReadDescriptor(ReadOnlyMemory<byte> chunk, int index, BosPlatform platform)
    {
        var stride = DescriptorStride(platform);
        var at = ChunkHeaderLength + index * stride;
        var raw = chunk.Slice(at, stride);
        var d = raw.Span;
        var width = BinaryPrimitives.ReadUInt16LittleEndian(d);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(d[2..]);
        var ps2 = platform == BosPlatform.Ps2;
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(d[(ps2 ? 0x08 : 0x04)..]);
        var dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(d[DataOffsetField(platform)..]);
        var reservedZero = ps2
            ? BinaryPrimitives.ReadUInt16LittleEndian(d[0x06..]) == 0 && !d[0x14..].ContainsAnyExcept((byte)0)
            : !d[0x0C..].ContainsAnyExcept((byte)0);
        var layout = new DescriptorLayout(index, at, width, height, dataOffset);
        var area = ReadDataArea(chunk, layout);
        return new BosWorldTextureDescriptor
        {
            Index = index,
            Offset = at,
            Width = width,
            Height = height,
            Flags = flags,
            DataOffset = dataOffset,
            Ps2Word04 = ps2 ? BinaryPrimitives.ReadUInt16LittleEndian(d[0x04..]) : (ushort)0,
            Ps2Tex0 = ps2 ? BinaryPrimitives.ReadUInt32LittleEndian(d[0x0C..]) : 0u,
            ReservedBytesZero = reservedZero,
            Raw = raw,
            PaletteOffset = area.PaletteOffset,
            Groups = area.Groups,
            Blocks = area.Blocks,
            DataEnd = area.DataEnd,
            Problem = area.Problem
        };
    }

    /// <summary>
    ///     Reads the data area (spec 9.4): the u32 palette-block offset, then block groups until one whose first byte is
    ///     <see cref="GroupListTerminator" />, which may be the chunk's last byte, so only that byte is required.
    /// </summary>
    private static DataArea ReadDataArea(ReadOnlyMemory<byte> chunk, DescriptorLayout layout)
    {
        if (layout.Width is 0 or > MaxDimension || layout.Height is 0 or > MaxDimension)
        {
            return DataArea.Failed(layout, string.Create(CultureInfo.InvariantCulture,
                $"is {layout.Width} x {layout.Height} texels, outside 1..{MaxDimension} on a side."));
        }

        var bytes = chunk.Span;
        var start = (long)layout.Offset + layout.DataOffset;
        if (!BosWorldFile.Fits(bytes.Length, start, 4))
        {
            return DataArea.Failed(layout, string.Create(CultureInfo.InvariantCulture,
                $"has its data area at {start}, outside the {bytes.Length}-byte chunk."));
        }

        var paletteOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(int)start..]);
        var palette = (long)layout.Offset + paletteOffset;
        if (palette >= bytes.Length)
        {
            return DataArea.Failed(layout, string.Create(CultureInfo.InvariantCulture,
                $"names its palette block at {palette}, outside the {bytes.Length}-byte chunk."));
        }

        return new GroupListReader(chunk, layout, (int)start + 4).Read(paletteOffset);
    }

    /// <summary>The descriptor fields the data-area reader needs.</summary>
    private readonly record struct DescriptorLayout(int Index, int Offset, int Width, int Height, uint DataOffset);

    /// <summary>What <see cref="ReadDataArea" /> found: the palette offset, the groups, the end, or a problem.</summary>
    private sealed record DataArea(
        uint PaletteOffset,
        IReadOnlyList<BosWorldTextureBlockGroup> Groups,
        IReadOnlyList<BosWorldTextureBlock> Blocks,
        int DataEnd,
        string? Problem)
    {
        public static DataArea Failed(DescriptorLayout layout, string why)
        {
            return new DataArea(0, [], [], 0, string.Create(CultureInfo.InvariantCulture,
                $"Descriptor {layout.Index} (at {layout.Offset}) {why}"));
        }
    }

    /// <summary>
    ///     Walks one descriptor's block groups, bounding every read by the chunk and refusing a group outside the block
    ///     grid or a block listed twice.
    /// </summary>
    private sealed class GroupListReader
    {
        private readonly ReadOnlyMemory<byte> _chunk;
        private readonly int _columns;
        private readonly DescriptorLayout _layout;
        private readonly bool[] _listed;
        private readonly int _rows;
        private int _at;

        public GroupListReader(ReadOnlyMemory<byte> chunk, DescriptorLayout layout, int at)
        {
            _chunk = chunk;
            _layout = layout;
            _at = at;
            _columns = (layout.Width + BosWorldTextureCodec.BlockSide - 1) / BosWorldTextureCodec.BlockSide;
            _rows = (layout.Height + BosWorldTextureCodec.BlockSide - 1) / BosWorldTextureCodec.BlockSide;
            _listed = new bool[_columns * _rows];
        }

        public DataArea Read(uint paletteOffset)
        {
            var groups = new List<BosWorldTextureBlockGroup>();
            var blocks = new List<BosWorldTextureBlock>();
            var length = _chunk.Length;
            while (true)
            {
                if (_at >= length)
                {
                    return DataArea.Failed(_layout, string.Create(CultureInfo.InvariantCulture,
                        $"has a block group list that runs off the {length}-byte chunk with no 0xFF terminator."));
                }

                if (_chunk.Span[_at] == GroupListTerminator)
                {
                    return new DataArea(paletteOffset, groups, blocks, _at + 1, null);
                }

                if (!TryReadGroup(blocks, out var group, out var why))
                {
                    return DataArea.Failed(_layout, why);
                }

                groups.Add(group);
            }
        }

        private bool TryReadGroup(List<BosWorldTextureBlock> blocks, out BosWorldTextureBlockGroup group,
            out string why)
        {
            group = null!;
            var chunk = _chunk.Span;
            if (!BosWorldFile.Fits(chunk.Length, _at, GroupHeaderLength))
            {
                why = string.Create(CultureInfo.InvariantCulture,
                    $"has a block group at {_at} that runs off the {chunk.Length}-byte chunk.");
                return false;
            }

            int x0 = (sbyte)chunk[_at];
            int y0 = (sbyte)chunk[_at + 1];
            int x1 = (sbyte)chunk[_at + 2];
            int y1 = (sbyte)chunk[_at + 3];
            if (x0 < 0 || y0 < 0 || x1 < x0 || y1 < y0 || x1 >= _columns || y1 >= _rows)
            {
                why = string.Create(CultureInfo.InvariantCulture,
                    $"has a block group ({x0}, {y0})..({x1}, {y1}) outside its {_columns} x {_rows} block grid.");
                return false;
            }

            var count = (x1 - x0 + 1) * (y1 - y0 + 1);
            var offsetsAt = _at + GroupHeaderLength;
            if (!BosWorldFile.Fits(chunk.Length, offsetsAt, (long)count * BlockOffsetLength))
            {
                why = string.Create(CultureInfo.InvariantCulture,
                    $"has a block group at {_at} whose {count} block offsets run off the {chunk.Length}-byte chunk.");
                return false;
            }

            var offsets = new uint[count];
            var k = 0;
            for (var row = y0; row <= y1; row++)
            {
                for (var column = x0; column <= x1; column++)
                {
                    var stored = BinaryPrimitives.ReadUInt32LittleEndian(chunk[(offsetsAt + k * BlockOffsetLength)..]);
                    offsets[k++] = stored;
                    var block = (long)_layout.Offset + stored;
                    if (block >= chunk.Length)
                    {
                        why = string.Create(CultureInfo.InvariantCulture,
                            $"names block ({column}, {row}) at {block}, outside the {chunk.Length}-byte chunk.");
                        return false;
                    }

                    if (_listed[row * _columns + column])
                    {
                        why = string.Create(CultureInfo.InvariantCulture, $"lists block ({column}, {row}) twice.");
                        return false;
                    }

                    _listed[row * _columns + column] = true;
                    blocks.Add(new BosWorldTextureBlock(column, row, (int)block));
                }
            }

            group = new BosWorldTextureBlockGroup { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, BlockOffsets = offsets };
            _at = offsetsAt + count * BlockOffsetLength;
            why = string.Empty;
            return true;
        }
    }
}
