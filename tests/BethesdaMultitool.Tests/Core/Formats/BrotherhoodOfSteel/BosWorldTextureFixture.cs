using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Builds texture pack chunks by hand, from the layout docs/formats/bos-level-worlds.md sections 9.3 to 9.6 state:
///     a chunk header with the descriptor count, descriptors at the console's stride with the data offset in the
///     console's field, palette blocks (colours, context table, symbols, 18 first-index and 17 largest-code entries),
///     block bitstreams packed most-significant bit first into little-endian 16-bit words, and data areas (palette
///     offset, block groups, 0xFF terminator) whose offsets are relative to the descriptor. Nothing is read back from the
///     code under test.
/// </summary>
internal static class BosWorldTextureFixture
{
    /// <summary>Flags every retail descriptor carries.</summary>
    public const uint DescriptorFlags = 0x10C;

    /// <summary>A retail PS2 TEX0 low word (PSMT8, TW = TH = 10).</summary>
    public const uint Ps2Tex0 = 0x1AA4C4;

    /// <summary>First texture cell of a hand-built pack.</summary>
    public const int FirstCell = 5050;

    /// <summary>Zero bytes a pack opens with, and the chunk alignment.</summary>
    public const int Sector = 2048;

    /// <summary>
    ///     A code giving every byte value its own 8-bit code (symbols 0..255 in order): the bitstream then carries the
    ///     texels themselves, two per 16-bit word, the first in the word's HIGH byte.
    /// </summary>
    public static Code RawByteCode { get; } = new(
        [.. Enumerable.Range(0, 256).Select(v => (ushort)v)],
        FirstIndexAt((8, 0)),
        LargestAt((8, 255)));

    /// <summary>A first-index table with the given (length, value) entries and 0 elsewhere.</summary>
    public static int[] FirstIndexAt(params (int Length, int Value)[] entries)
    {
        var table = new int[BosWorldTexturePalette.FirstIndexEntries];
        foreach (var (length, value) in entries)
        {
            table[length] = value;
        }

        return table;
    }

    /// <summary>A largest-code table with the given (length, value) entries and -1 (no code) elsewhere.</summary>
    public static int[] LargestAt(params (int Length, int Value)[] entries)
    {
        var table = Enumerable.Repeat(-1, BosWorldTexturePalette.LargestCodeEntries).ToArray();
        foreach (var (length, value) in entries)
        {
            table[length] = value;
        }

        return table;
    }

    /// <summary>
    ///     Packs codes (given as bit strings such as "1011") most-significant bit first into little-endian 16-bit words,
    ///     the last word padded with zero bits.
    /// </summary>
    public static byte[] PackBits(IEnumerable<string> codes)
    {
        var bits = string.Concat(codes);
        var words = (bits.Length + 15) / 16;
        var bytes = new byte[2 * words];
        for (var w = 0; w < words; w++)
        {
            var word = 0;
            for (var b = 0; b < 16; b++)
            {
                var at = 16 * w + b;
                word = (word << 1) | (at < bits.Length && bits[at] == '1' ? 1 : 0);
            }

            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2 * w), (ushort)word);
        }

        return bytes;
    }

    /// <summary>A block bitstream under <see cref="RawByteCode" />: the 256 texel values, high byte of each word first.</summary>
    public static byte[] RawBlock(Func<int, int> texel)
    {
        return PackBits(Enumerable.Range(0, BosWorldTextureCodec.BlockTexels)
            .Select(i => Convert.ToString(texel(i) & 0xFF, 2).PadLeft(8, '0')));
    }

    /// <summary>
    ///     A palette block: 256 stored colours, the 2,048-byte context table, S = the symbol count (at least the code's),
    ///     the symbols (zero beyond the code's), then 18 first-index and 17 largest-code entries.
    /// </summary>
    public static byte[] PaletteBlock(uint[] storedColours, byte[] context, Code code, int symbolCount = 0)
    {
        var count = Math.Max(symbolCount, code.Symbols.Length);
        var b = new byte[BosWorldTexturePalette.SymbolsOffset + 2 * count + BosWorldTexturePalette.TablesLength];
        for (var i = 0; i < BosWorldTexturePalette.ColourCount; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4 * i), storedColours[i]);
        }

        context.CopyTo(b, BosWorldTexturePalette.ContextTableOffset);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(BosWorldTexturePalette.SymbolCountOffset), count);
        for (var i = 0; i < code.Symbols.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(BosWorldTexturePalette.SymbolsOffset + 2 * i),
                code.Symbols[i]);
        }

        var tables = BosWorldTexturePalette.SymbolsOffset + 2 * count;
        for (var i = 0; i < BosWorldTexturePalette.FirstIndexEntries; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(tables + 4 * i), code.FirstIndex[i]);
        }

        for (var i = 0; i < BosWorldTexturePalette.LargestCodeEntries; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(
                b.AsSpan(tables + 4 * (BosWorldTexturePalette.FirstIndexEntries + i)), code.LargestCode[i]);
        }

        return b;
    }

    /// <summary>256 distinct stored colours: entry i is (i, 255 - i, i XOR 0x5A) with alpha <paramref name="alpha" />(i).</summary>
    public static uint[] DistinctColours(Func<int, int> alpha)
    {
        var colours = new uint[256];
        for (var i = 0; i < 256; i++)
        {
            colours[i] = (uint)i | ((uint)(255 - i) << 8) | ((uint)(i ^ 0x5A) << 16) | ((uint)alpha(i) << 24);
        }

        return colours;
    }

    /// <summary>
    ///     A pack: <see cref="Sector" /> zero bytes, then each chunk at the next 2,048-byte boundary, and the cell table
    ///     entries that locate them (cells <see cref="FirstCell" /> onward, one empty cell after the last chunk).
    /// </summary>
    public static (byte[] Pack, BosWorldTextureCell[] Cells) Pack(params byte[][] chunks)
    {
        var bytes = new List<byte>(new byte[Sector]);
        var cells = new List<BosWorldTextureCell>();
        for (var i = 0; i < chunks.Length; i++)
        {
            while (bytes.Count % Sector != 0)
            {
                bytes.Add(0);
            }

            cells.Add(new BosWorldTextureCell(FirstCell + i, bytes.Count, chunks[i].Length));
            bytes.AddRange(chunks[i]);
        }

        cells.Add(new BosWorldTextureCell(FirstCell + chunks.Length, 0, 0));
        return ([.. bytes], [.. cells]);
    }

    /// <summary>An 80-byte world element naming texture cell <paramref name="cell" /> and descriptor offset <paramref name="offset" />.</summary>
    public static BosWorldElement Element(short cell, uint offset)
    {
        var b = new byte[BosWorldElement.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x30), offset);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(0x34), cell);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0x3C), BosWorldElement.CosineSineFlag);
        return BosWorldElement.Read(b, 0);
    }

    /// <summary>Reads a one-chunk pack built from <paramref name="chunk" /> and returns its chunk.</summary>
    public static BosWorldTextureChunk ReadSingleChunk(byte[] chunk, BosPlatform platform)
    {
        var (pack, cells) = Pack(chunk);
        Assert.True(BosWorldTexturePack.TryRead(pack, cells, platform, "SYNTH", out var read, out var error), error);
        return Assert.Single(read.Chunks);
    }

    /// <summary>A canonical code: the symbol table in code order and the two tables indexed by code length.</summary>
    internal sealed class Code(ushort[] symbols, int[] firstIndex, int[] largestCode)
    {
        public ushort[] Symbols { get; } = symbols;

        public int[] FirstIndex { get; } = firstIndex;

        public int[] LargestCode { get; } = largestCode;
    }

    /// <summary>One block group: an inclusive rectangle and the chunk offsets of its blocks, rows outer, columns inner.</summary>
    internal sealed class Group
    {
        public Group(int x0, int y0, int x1, int y1, params int[] blockOffsets)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
            BlockOffsets = blockOffsets;
        }

        public int X0 { get; }

        public int Y0 { get; }

        public int X1 { get; }

        public int Y1 { get; }

        public int[] BlockOffsets { get; }
    }

    /// <summary>Lays out one chunk: header, descriptors, then appended parts at chosen alignments.</summary>
    internal sealed class ChunkBuilder
    {
        private readonly List<byte> _bytes;
        private readonly BosPlatform _platform;
        private readonly int _stride;

        public ChunkBuilder(BosPlatform platform, int descriptors)
        {
            _platform = platform;
            _stride = BosWorldTexturePack.DescriptorStride(platform);
            _bytes = new List<byte>(new byte[BosWorldTexturePack.ChunkHeaderLength + descriptors * _stride]);
            WriteU32(0, (uint)descriptors);
        }

        /// <summary>Where descriptor <paramref name="index" /> starts.</summary>
        public int DescriptorOffset(int index)
        {
            return BosWorldTexturePack.ChunkHeaderLength + index * _stride;
        }

        /// <summary>Appends <paramref name="data" /> at the next multiple of <paramref name="align" /> and returns its offset.</summary>
        public int Append(byte[] data, int align = 4)
        {
            while (_bytes.Count % align != 0)
            {
                _bytes.Add(0);
            }

            var at = _bytes.Count;
            _bytes.AddRange(data);
            return at;
        }

        /// <summary>Writes descriptor <paramref name="index" />'s width, height, flags and (PS2) the +0x04 word and TEX0.</summary>
        public void SetDescriptor(int index, int width, int height)
        {
            var at = DescriptorOffset(index);
            WriteU16(at, (ushort)width);
            WriteU16(at + 2, (ushort)height);
            if (_platform == BosPlatform.Ps2)
            {
                WriteU16(at + 4, 0x38);
                WriteU32(at + 8, DescriptorFlags);
                WriteU32(at + 0x0C, Ps2Tex0);
            }
            else
            {
                WriteU32(at + 4, DescriptorFlags);
            }
        }

        /// <summary>
        ///     Appends descriptor <paramref name="index" />'s data area (palette offset, groups, 0xFF), pointing the
        ///     descriptor's data-offset field at it, and returns where it starts. Offsets are made descriptor-relative.
        /// </summary>
        public int AppendDataArea(int index, int paletteAt, params Group[] groups)
        {
            var descriptor = DescriptorOffset(index);
            var area = new List<byte>();
            AddU32(area, (uint)(paletteAt - descriptor));
            foreach (var group in groups)
            {
                area.AddRange([(byte)(sbyte)group.X0, (byte)(sbyte)group.Y0, (byte)(sbyte)group.X1, (byte)(sbyte)group.Y1]);
                foreach (var block in group.BlockOffsets)
                {
                    AddU32(area, (uint)(block - descriptor));
                }
            }

            area.Add(BosWorldTexturePack.GroupListTerminator);
            var at = Append([.. area]);
            WriteU32(descriptor + BosWorldTexturePack.DataOffsetField(_platform), (uint)(at - descriptor));
            return at;
        }

        /// <summary>Overwrites four bytes at <paramref name="at" />.</summary>
        public void WriteU32(int at, uint value)
        {
            var b = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(b, value);
            for (var i = 0; i < 4; i++)
            {
                _bytes[at + i] = b[i];
            }
        }

        /// <summary>The chunk's bytes.</summary>
        public byte[] Build()
        {
            return [.. _bytes];
        }

        private void WriteU16(int at, ushort value)
        {
            _bytes[at] = (byte)value;
            _bytes[at + 1] = (byte)(value >> 8);
        }

        private static void AddU32(List<byte> list, uint value)
        {
            list.AddRange([(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)]);
        }
    }
}
