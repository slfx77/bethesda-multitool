using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     A palette block of a texture pack chunk (docs/formats/bos-level-worlds.md 9.5), shared by the descriptors of its
///     chunk that name it: 256 colours of 4 bytes (R, G, B, A) at <c>+0x000</c>, a 2,048-byte context table (8 bytes per
///     previous index value) at <c>+0x400</c>, a u32 symbol count S at <c>+0xC00</c>, S u16 symbols, then the canonical
///     code tables: 18 i32 first-index entries and the largest-code entries, both indexed by code length.
///     <para>
///         ⚑ Measured (scripts/census_pack_structure.py, 2026-10-11): the structure after a palette block starts exactly
///         140 bytes after its tables on every retail palette block (44,126 PS2, 43,195 Xbox), so the block stores 18
///         first-index entries and 17 largest-code entries (lengths 0..16); the spec's eighteenth largest-code entry is
///         the first word of whatever follows. Control: the split read the other way (17 + 18) decodes none of the 3,003
///         PS2 and 3,146 Xbox descriptors of the five paired levels (scripts/census_rival_readings.py). The decoder
///         consults lengths 1..16 only (spec 9.5: lengths 1..16 occur), and <see cref="Length" /> is
///         <c>0xC04 + 2 S + 140</c>. Every retail S is even (270, 262, 268, 264, 266), so whether an odd S would pad the
///         tables to 4 bytes is not exercised; the tables are read straight after the symbols, as the spec states.
///     </para>
///     <para>
///         Colour order: the PS2 stores the 256 colours in GS CSM1 order and logical index i is at stored position
///         <see cref="BosGsLayout.Csm1ClutIndex" />(i) (spec 9.7, [C 0x001A0CC0]); the Xbox stores and reads them
///         linearly. <see cref="Colours" /> is always LOGICAL order, <see cref="StoredColours" /> as stored. Alpha is raw
///         (PS2 0..0x80, Xbox 0..255); what it means is not established (spec 17.2), so no polarity is applied.
///     </para>
/// </summary>
internal sealed class BosWorldTexturePalette
{
    /// <summary>Colours in a palette block.</summary>
    public const int ColourCount = 256;

    /// <summary>Offset of the context table.</summary>
    public const int ContextTableOffset = 0x400;

    /// <summary>Bytes of the context table: 8 per previous index value.</summary>
    public const int ContextTableLength = 0x800;

    /// <summary>Offset of the u32 symbol count.</summary>
    public const int SymbolCountOffset = 0xC00;

    /// <summary>Offset of the first symbol.</summary>
    public const int SymbolsOffset = 0xC04;

    /// <summary>First-index entries stored (code lengths 0..17).</summary>
    public const int FirstIndexEntries = 18;

    /// <summary>Largest-code entries stored (code lengths 0..16).</summary>
    public const int LargestCodeEntries = 17;

    /// <summary>Bytes of the two code tables after the symbols.</summary>
    public const int TablesLength = (FirstIndexEntries + LargestCodeEntries) * 4;

    /// <summary>The longest code the decoder tries.</summary>
    public const int MaxCodeLength = 16;

    private BosWorldTexturePalette(int offset, int symbolCount, uint[] stored, uint[] colours, byte[] context,
        ushort[] symbols, CodeTables tables)
    {
        Offset = offset;
        SymbolCount = symbolCount;
        StoredColours = stored;
        Colours = colours;
        ContextTable = context;
        Symbols = symbols;
        FirstIndex = tables.FirstIndex;
        LargestCode = tables.LargestCode;
    }

    /// <summary>Offset of the block in its chunk.</summary>
    public int Offset { get; }

    /// <summary>S: the symbols stored.</summary>
    public int SymbolCount { get; }

    /// <summary>Bytes of the block: <c>0xC04 + 2 S + 140</c>.</summary>
    public int Length => SymbolsOffset + 2 * SymbolCount + TablesLength;

    /// <summary>The 256 colours as stored, packed <c>R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24</c>.</summary>
    public uint[] StoredColours { get; }

    /// <summary>
    ///     The 256 colours in LOGICAL order (PS2 un-swizzled through the CSM1 mapping, Xbox as stored), packed the same
    ///     way.
    /// </summary>
    public uint[] Colours { get; }

    /// <summary>
    ///     The 2,048-byte context table: entry <c>c + 8 x previous</c> is the texel context symbol c yields.
    /// </summary>
    public byte[] ContextTable { get; }

    /// <summary>The S symbols, in canonical code order.</summary>
    public ushort[] Symbols { get; }

    /// <summary>
    ///     First-index entries by code length (0..17): a code a of length L names symbol <c>a + FirstIndex[L]</c>.
    /// </summary>
    public int[] FirstIndex { get; }

    /// <summary>Largest-code entries by code length (0..16); negative when no code has that length.</summary>
    public int[] LargestCode { get; }

    /// <summary>
    ///     Reads the palette block at <paramref name="offset" /> of a chunk, bounding every table by the chunk.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> chunk, long offset, BosPlatform platform,
        out BosWorldTexturePalette palette, out string error)
    {
        palette = null!;
        if (!BosWorldFile.Fits(chunk.Length, offset, SymbolsOffset))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the palette block at {offset} does not fit its {SymbolsOffset}-byte head in the {chunk.Length}-byte chunk.");
            return false;
        }

        var at = (int)offset;
        var count = BinaryPrimitives.ReadUInt32LittleEndian(chunk[(at + SymbolCountOffset)..]);
        if (!BosWorldFile.Fits(chunk.Length, at, SymbolsOffset + 2L * count + TablesLength))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the palette block at {offset} declares {count} symbols, whose tables do not fit the {chunk.Length}-byte chunk.");
            return false;
        }

        var stored = new uint[ColourCount];
        for (var i = 0; i < ColourCount; i++)
        {
            stored[i] = BinaryPrimitives.ReadUInt32LittleEndian(chunk[(at + 4 * i)..]);
        }

        var colours = platform == BosPlatform.Ps2
            ? BosGsLayout.ReadClut256(chunk.Slice(at, ColourCount * 4))
            : (uint[])stored.Clone();
        var symbols = new ushort[count];
        for (var i = 0; i < symbols.Length; i++)
        {
            symbols[i] = BinaryPrimitives.ReadUInt16LittleEndian(chunk[(at + SymbolsOffset + 2 * i)..]);
        }

        var tables = at + SymbolsOffset + 2 * symbols.Length;
        var first = new int[FirstIndexEntries];
        for (var i = 0; i < first.Length; i++)
        {
            first[i] = BinaryPrimitives.ReadInt32LittleEndian(chunk[(tables + 4 * i)..]);
        }

        var largest = new int[LargestCodeEntries];
        for (var i = 0; i < largest.Length; i++)
        {
            largest[i] = BinaryPrimitives.ReadInt32LittleEndian(chunk[(tables + 4 * (FirstIndexEntries + i))..]);
        }

        var context = chunk.Slice(at + ContextTableOffset, ContextTableLength).ToArray();
        palette = new BosWorldTexturePalette(at, symbols.Length, stored, colours, context, symbols,
            new CodeTables(first, largest));
        error = string.Empty;
        return true;
    }

    /// <summary>The two code tables, passed together.</summary>
    private sealed record CodeTables(int[] FirstIndex, int[] LargestCode);
}

/// <summary>
///     One decoded world texture: an 8-bit index image cropped to the descriptor's width x height, row-major, and the
///     256-entry palette in LOGICAL order (docs/formats/bos-level-worlds.md 9.6, 9.7). Texels of blocks the groups omit
///     are index 0 and uncovered (<see cref="IsCovered" />; alpha 0 in <see cref="ToRgba" />); the game never samples
///     them (spec 9.4).
/// </summary>
internal sealed class BosWorldTextureImage
{
    /// <summary>The PS2 alpha scale: the GS alpha field reaches 0x80 at full scale.</summary>
    public const int Ps2AlphaScale = 0x80;

    /// <summary>The Xbox alpha scale: a full byte.</summary>
    public const int XboxAlphaScale = 0xFF;

    /// <summary>Creates an image; the codec validates every argument.</summary>
    public BosWorldTextureImage(int width, int height, BosPlatform platform, byte[] indices,
        BosWorldTexturePalette palette, BlockCoverage coverage)
    {
        ArgumentNullException.ThrowIfNull(indices);
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(coverage);
        Width = width;
        Height = height;
        Platform = platform;
        Indices = indices;
        Palette = palette.Colours;
        PaletteOffset = palette.Offset;
        BlockColumns = coverage.Columns;
        BlockRows = coverage.Rows;
        BlockPresent = coverage.Present;
        BlockEnds = coverage.Ends;
    }

    /// <summary>Width in texels.</summary>
    public int Width { get; }

    /// <summary>Height in texels.</summary>
    public int Height { get; }

    /// <summary>The console the texture was decoded as.</summary>
    public BosPlatform Platform { get; }

    /// <summary>Row-major palette indices, <see cref="Width" /> x <see cref="Height" /> of them.</summary>
    public byte[] Indices { get; }

    /// <summary>
    ///     The 256 colours in LOGICAL order, packed <c>R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24</c>, alpha raw.
    /// </summary>
    public uint[] Palette { get; }

    /// <summary>Offset of the palette block in its chunk.</summary>
    public int PaletteOffset { get; }

    /// <summary>
    ///     The value raw alpha reaches at full scale: <see cref="Ps2AlphaScale" /> on the PS2 (every retail PS2 palette
    ///     lies in 0..0x80), <see cref="XboxAlphaScale" /> on the Xbox (stored as 0 or 2a - 1 of the PS2 value). What
    ///     alpha MEANS, opacity or transparency, is not established (spec 17.2): no polarity is applied anywhere here.
    /// </summary>
    public int AlphaScale => Platform == BosPlatform.Ps2 ? Ps2AlphaScale : XboxAlphaScale;

    /// <summary>Block columns, <c>ceil(Width / 16)</c>.</summary>
    public int BlockColumns { get; }

    /// <summary>Block rows, <c>ceil(Height / 16)</c>.</summary>
    public int BlockRows { get; }

    /// <summary>Per block, row-major: true when the block groups list it.</summary>
    public IReadOnlyList<bool> BlockPresent { get; }

    /// <summary>
    ///     Per block, row-major: one past the last 16-bit word its bitstream consumed (chunk offset), or -1 when
    ///     missing.
    /// </summary>
    public IReadOnlyList<int> BlockEnds { get; }

    /// <summary>Blocks the groups omit, decoded as index 0 and uncovered.</summary>
    public int MissingBlocks => BlockPresent.Count(present => !present);

    /// <summary>True when texel (<paramref name="x" />, <paramref name="y" />) lies in a listed block.</summary>
    public bool IsCovered(int x, int y)
    {
        return (uint)x < (uint)Width && (uint)y < (uint)Height &&
               BlockPresent[y / BosWorldTextureCodec.BlockSide * BlockColumns + x / BosWorldTextureCodec.BlockSide];
    }

    /// <summary>
    ///     Row-major RGBA8 through the logical palette, alpha RAW (see <see cref="AlphaScale" />); uncovered texels are
    ///     (0, 0, 0, 0). No Xbox saturation boost: these are the disc's colors (spec 9.7), the decode. The level scene
    ///     draws an Xbox texture through the loader's boost (<see cref="BosXboxTexture.BoostPaletteEntry" />, applied to
    ///     every logical entry before the vertex color and the alpha rule; <c>bmt.bos.level.xbox-saturation/2</c>).
    /// </summary>
    public byte[] ToRgba()
    {
        var rgba = new byte[Indices.Length * 4];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (!IsCovered(x, y))
                {
                    continue;
                }

                var texel = y * Width + x;
                var colour = Palette[Indices[texel]];
                rgba[texel * 4] = (byte)colour;
                rgba[texel * 4 + 1] = (byte)(colour >> 8);
                rgba[texel * 4 + 2] = (byte)(colour >> 16);
                rgba[texel * 4 + 3] = (byte)(colour >> 24);
            }
        }

        return rgba;
    }

    /// <summary>The indices as a bitmap.</summary>
    public IndexedBitmap ToIndexedBitmap()
    {
        return new IndexedBitmap(Width, Height, Indices);
    }

    /// <summary>Which blocks a decode filled, and where each one's bitstream ended.</summary>
    /// <param name="Columns">Block columns.</param>
    /// <param name="Rows">Block rows.</param>
    /// <param name="Present">Per block, row-major: listed by the groups.</param>
    /// <param name="Ends">Per block, row-major: one past the last consumed word, or -1.</param>
    internal sealed record BlockCoverage(int Columns, int Rows, bool[] Present, int[] Ends);
}

/// <summary>
///     The world-texture block codec (docs/formats/bos-level-worlds.md 9.6, [C 0x001A0CC0; C Xbox 0x00084710]), the same
///     on both consoles: each listed 16 x 16 block is a Huffman bitstream of 256 symbols, read most-significant bit first
///     from consecutive little-endian 16-bit words starting at the block offset. A code is the shortest length L whose
///     next L bits, as an unsigned number a, do not exceed the largest code for L; it names symbol
///     <c>Symbols[a + FirstIndex[L]]</c>. A symbol below 0x100 is a palette index; 0x100..0x104 copy the texel 1, 16, 17,
///     15 or 2 positions earlier IN THIS BLOCK; 0x105 and above yield context-table byte
///     <c>(symbol - 0x105) + 8 x previous</c>, previous being the last texel decoded in this block (0 at its start).
///     Block (bx, by) texel i lands at (<c>16 bx + i mod 16</c>, <c>16 by + i div 16</c>), row-major, cropped to the
///     texture.
///     <para>
///         Hostile input: every read is bounded by the chunk, a code must resolve within 16 bits to a symbol inside the
///         table, a back-copy reaching before the block start is refused (spec [U]: treated as malformed), and a
///         context symbol above 0x10C is refused (it would leave its 8-byte context row; the largest retail symbol is
///         0x10C).
///     </para>
///     <para>
///         ⚑ Measured with the reference decoder (scripts/census_decode_all.py, 2026-10-11): every one of the 79,449
///         PS2 and 76,342 Xbox retail descriptors decodes; code lengths 1..16 all occur. Rival readings fail on the five
///         paired levels (scripts/census_rival_readings.py): bits taken through the bytes in file order decode 136 of
///         3,003 PS2 descriptors, least-significant bit first 128, the copy distances in ascending order 614. The
///         pairing oracle across the consoles (scripts/census_cross_platform.py): on BAR, CRTR_B, DCKS_B, FACL_B and
///         t_gaz, 2,675 descriptors pair by (cell, descriptor index, size); the Xbox palette equals the PS2 palette read
///         through the CSM1 mapping on 2,643 of them (read linearly: 50) and the index images are byte-identical on
///         2,623.
///     </para>
/// </summary>
internal static class BosWorldTextureCodec
{
    /// <summary>Texels on a block side.</summary>
    public const int BlockSide = 16;

    /// <summary>Texels in a block.</summary>
    public const int BlockTexels = BlockSide * BlockSide;

    /// <summary>The first back-copy symbol.</summary>
    public const int FirstCopySymbol = 0x100;

    /// <summary>The first context symbol.</summary>
    public const int FirstContextSymbol = 0x105;

    /// <summary>Context-table bytes per previous index value.</summary>
    public const int ContextsPerValue = 8;

    /// <summary>
    ///     How far back symbols 0x100..0x104 copy: the signed byte table at PS2 VA 0x20ADA0 and Xbox VA 0x000FA6C4 holds
    ///     -1, -16, -17, -15, -2 (spec 9.6).
    /// </summary>
    private static readonly int[] CopyDistances = [1, 16, 17, 15, 2];

    /// <summary>Decodes one descriptor of <paramref name="chunk" />, reporting why rather than throwing.</summary>
    public static bool TryDecode(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor,
        out BosWorldTextureImage image, out string error)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(descriptor);
        image = null!;
        if (descriptor.Problem is { } problem)
        {
            error = problem;
            return false;
        }

        var bytes = chunk.Bytes.Span;
        if (!BosWorldTexturePalette.TryRead(bytes, descriptor.PaletteBlockOffset, chunk.Platform, out var palette,
                out var why))
        {
            error = Prefix(descriptor, why);
            return false;
        }

        var width = descriptor.Width;
        var height = descriptor.Height;
        var columns = descriptor.BlockColumns;
        var indices = new byte[width * height];
        var present = new bool[columns * descriptor.BlockRows];
        var ends = new int[present.Length];
        Array.Fill(ends, -1);
        Span<byte> texels = stackalloc byte[BlockTexels];
        foreach (var block in descriptor.Blocks)
        {
            if (!TryDecodeBlock(bytes, block.Offset, palette, texels, out var end, out why))
            {
                error = Prefix(descriptor, string.Create(CultureInfo.InvariantCulture,
                    $"block ({block.Column}, {block.Row}) at {block.Offset}: {why}"));
                return false;
            }

            Place(texels, block, width, height, indices);
            present[block.Row * columns + block.Column] = true;
            ends[block.Row * columns + block.Column] = end;
        }

        image = new BosWorldTextureImage(width, height, chunk.Platform, indices, palette,
            new BosWorldTextureImage.BlockCoverage(columns, descriptor.BlockRows, present, ends));
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     Decodes the 256 texels of the block whose bitstream starts at <paramref name="offset" /> of
    ///     <paramref name="chunk" /> into <paramref name="texels" /> (block order, row-major), and reports one past the
    ///     last 16-bit word the stream consumed.
    /// </summary>
    public static bool TryDecodeBlock(ReadOnlySpan<byte> chunk, int offset, BosWorldTexturePalette palette,
        Span<byte> texels, out int end, out string error)
    {
        ArgumentNullException.ThrowIfNull(palette);
        if (texels.Length < BlockTexels)
        {
            throw new ArgumentException("A block needs 256 texels.", nameof(texels));
        }

        end = offset;
        if (offset < 0 || offset >= chunk.Length)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the bitstream at {offset} is outside the {chunk.Length}-byte chunk.");
            return false;
        }

        var words = (chunk.Length - offset) / 2;
        var reader = new BitReader(chunk.Slice(offset, 2 * words));
        var symbols = palette.Symbols;
        var context = palette.ContextTable;
        var previous = 0;
        for (var i = 0; i < BlockTexels; i++)
        {
            if (!TryReadSymbol(ref reader, palette, out var symbolIndex, out error))
            {
                return false;
            }

            int symbol = symbols[symbolIndex];
            int value;
            if (symbol < FirstCopySymbol)
            {
                value = symbol;
            }
            else if (symbol < FirstContextSymbol)
            {
                var distance = CopyDistances[symbol - FirstCopySymbol];
                if (i < distance)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"texel {i} copies the texel {distance} earlier, before the block start (malformed; spec 9.6 [U]).");
                    return false;
                }

                value = texels[i - distance];
            }
            else
            {
                var slot = symbol - FirstContextSymbol;
                if (slot >= ContextsPerValue)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"texel {i} uses context symbol 0x{symbol:X}, outside the 8 contexts of a previous value.");
                    return false;
                }

                value = context[previous * ContextsPerValue + slot];
            }

            texels[i] = (byte)value;
            previous = value;
        }

        end = offset + 2 * reader.WordsConsumed;
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     Reads one code: the shortest length L in 1..16 whose next L bits do not exceed the largest code for L, then
    ///     the symbol index <c>a + FirstIndex[L]</c>, which must lie inside the symbol table.
    /// </summary>
    private static bool TryReadSymbol(ref BitReader reader, BosWorldTexturePalette palette, out int symbolIndex,
        out string error)
    {
        symbolIndex = 0;
        var window = reader.Peek16();
        var largest = palette.LargestCode;
        for (var length = 1; length <= BosWorldTexturePalette.MaxCodeLength; length++)
        {
            var code = window >> (16 - length);
            if (code > largest[length])
            {
                continue;
            }

            if (!reader.TryConsume(length))
            {
                error = "the bitstream runs off the chunk.";
                return false;
            }

            var index = (long)code + palette.FirstIndex[length];
            if (index < 0 || index >= palette.SymbolCount)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"code 0x{code:X} of length {length} names symbol {index}, outside the {palette.SymbolCount}-symbol table.");
                return false;
            }

            symbolIndex = (int)index;
            error = string.Empty;
            return true;
        }

        error = "no code of 16 bits or fewer matches the bitstream.";
        return false;
    }

    /// <summary>Places a decoded block row-major at its grid position, cropped to the texture.</summary>
    private static void Place(ReadOnlySpan<byte> texels, BosWorldTextureBlock block, int width, int height,
        byte[] indices)
    {
        var x0 = block.Column * BlockSide;
        var columns = Math.Min(BlockSide, width - x0);
        for (var row = 0; row < BlockSide; row++)
        {
            var y = block.Row * BlockSide + row;
            if (y >= height)
            {
                break;
            }

            texels.Slice(row * BlockSide, columns).CopyTo(indices.AsSpan(y * width + x0, columns));
        }
    }

    private static string Prefix(BosWorldTextureDescriptor descriptor, string why)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Descriptor {descriptor.Index} (at {descriptor.Offset}): {why}");
    }

    /// <summary>
    ///     Reads bits most-significant first from consecutive little-endian 16-bit words. Past the last whole word it
    ///     supplies zeros so a window can always be formed, but consuming any of them fails.
    /// </summary>
    private ref struct BitReader
    {
        private readonly ReadOnlySpan<byte> _words;
        private uint _buffer;
        private int _buffered;
        private long _consumed;
        private int _next;

        public BitReader(ReadOnlySpan<byte> words)
        {
            _words = words;
        }

        /// <summary>Whole 16-bit words the consumed bits touch.</summary>
        public readonly int WordsConsumed => (int)((_consumed + 15) / 16);

        /// <summary>The next 16 bits, without consuming them.</summary>
        public int Peek16()
        {
            if (_buffered < 16)
            {
                uint word = _next + 2 <= _words.Length ? BinaryPrimitives.ReadUInt16LittleEndian(_words[_next..]) : 0u;
                _next += 2;
                _buffer = (_buffer << 16) | word;
                _buffered += 16;
            }

            return (int)((_buffer >> (_buffered - 16)) & 0xFFFF);
        }

        /// <summary>Consumes <paramref name="bits" /> bits, failing when they reach past the last whole word.</summary>
        public bool TryConsume(int bits)
        {
            _consumed += bits;
            if (_consumed > 8L * _words.Length)
            {
                return false;
            }

            _buffered -= bits;
            _buffer &= (1u << _buffered) - 1;
            return true;
        }
    }
}
