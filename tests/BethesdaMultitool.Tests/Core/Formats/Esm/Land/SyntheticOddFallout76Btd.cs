using System.IO.Compression;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Land;

/// <summary>
///     A small Fallout 76 terrain file (<c>.btd</c>, version 6) with an ODD cell count, laid out by the GAME's rule:
///     cell c starts at file sample res/2 + 128c on each axis (Fallout76.exe 0x073A245, 0x0735C2D, 0x074F350;
///     FO76-CLIPMAP VERDICT row 4), so the gap D = res/2 + 128 x CellMin is 576 - 512 = 64, as on Appalachia (201
///     cells). The other Fallout 76 fixtures that read samples (SyntheticFallout76Btd, BtdFileTests' 2 x 2 header) have
///     D = 0 and cannot tell the two origins apart; the header-only TerrainLodRingPlanTests.HeaderOnlyBtd (D = 192) and
///     TerrainLodSelectionTests.HeaderOnlyBtd (D = 0 on x, 128 on y) read no samples. FO76-BTD-ORIGIN design 6.1.
///     <list type="bullet">
///         <item>
///             9 x 9 cells, (-4, -4) to (4, 4), res 1,152 on both axes. File samples 0..63 on each axis lie under no
///             cell (cell -5's east half), and the outer half of every cell with x = 4 or y = 4 lies past the file.
///             Tiles of 8 x 8 file blocks: tile 0 = blocks 0..7 (samples 0..1,023), tile 1 = block 8 only.
///         </item>
///         <item>
///             Every value is a function of the FILE sample (x, y), 0..1,151: height raw H = 23 x + 31 y + 1 (never 0 in
///             the file, at most 62,155 at (1,151, 1,151)); MinHeight -700 and MaxHeight 32,067.5, so a raw unit is
///             exactly 0.5 and a height is -700 + raw / 2 in float32 without rounding.
///         </item>
///         <item>
///             Land-texture word, decoded: (QX &amp; 7) | (QY &amp; 7) &lt;&lt; 3 | (QX &gt;&gt; 3) &lt;&lt; 6 |
///             (QY &gt;&gt; 3) &lt;&lt; 9 with QX = x &gt;&gt; 6, QY = y &gt;&gt; 6, stored with its five 3-bit
///             groups reversed (the inverse of <c>GetCellLandTexture</c>'s shuffle: stored 0x1248 decodes to 0x0249).
///         </item>
///         <item>
///             Ground cover, decoded: ((x &gt;&gt; 6) &amp; 1) &lt;&lt; 7 | ((y &gt;&gt; 6) &amp; 1) &lt;&lt; 6 | 1,
///             stored bit-reversed (<c>GetCellGroundCover</c> reverses the byte). Bit 0 is set everywhere and no
///             quadrant entry makes it valid, so a correct mask clears it; a mask unmasked by an invented entry keeps
///             it.
///         </item>
///         <item>
///             Color at level-2 position (X2, Y2): (X2 &gt;&gt; 4) | (Y2 &gt;&gt; 4) &lt;&lt; 5; level-2 positions
///             0..287 are in the file ((1,152 + 3) &gt;&gt; 2 = 288).
///         </item>
///         <item>
///             20 land textures (FormID 0x000A0001 + 0x10 i) and 20 ground covers (0x000B0001 + 0x10 i). Quadrant entry
///             (QX, QY) of the 18 x 18 maps: land-texture layer slot 0 = QX, slot 1 = QY, base 19 (bytes 4, 3 and 7,
///             each stored as count - index; bytes 0, 1, 2, 5, 6 are 0, "none"); ground cover byte 0 = QX, byte 1 = QY,
///             bytes 2..7 = 0xFF (invalid, so they add no mask bit).
///         </item>
///         <item>
///             Per-cell (min, max): the min and max of the cell's 129 x 129 level-0 window at res/2 + 128c, in-file
///             samples only (as Appalachia's border cells store it). The field rises with x and y, so
///             min = H(OX, OY) and max = H(min(OX + 128, 1,151), min(OY + 128, 1,151)).
///         </item>
///         <item>
///             Sentinels: every block position past the file holds height 0xBEEF (raw 48,879 = 23,739.5), land texture
///             0x7FFF or color 0x7FFF. Only level 1 to 3 blocks reach past the file (the last block of each ends at
///             level-0 1,279 / 1,535 / 2,047; level-2 color 383 / 511). Level-0 blocks end at 1,151 and the level-4 base
///             loop stops at CellMax, so their past-file positions are never written and a fresh tile reads 0 there with
///             or without the reader's zero fill; ground cover is level 0 only, so it can hold no sentinel.
///         </item>
///     </list>
///     Header arithmetic, as the <c>BtdFile</c> constructor walks it (notes/s2_literals.py): land-texture IDs 0x2C, cell
///     min/max 0x7C (81 x 8), land-texture map 0x304 (324 entries x 8 = 2,592), ground-cover count 0xD24, IDs 0xD28,
///     map 0xD78, level-4 base heights 0x1798, land textures 0x4018, colors 0x6898 (72 x 72 u16 each, 10,368 bytes),
///     block tables L3 0x9118 (2 x 2 blocks x 2 = 8 entries), L2 0x9158 (3 x 3 x 2 = 18), L1 0x91E8 (5 x 5 = 25), L0
///     0x92B0 (81 heights + 81 ground covers = 162), block data 0x97C0. All levels are written. Built once and shared;
///     <c>BtdFile(byte[])</c> only reads it.
///     <para>
///         <see cref="WideBytes" />: a second file by the same rules on 17 x 17 cells, (-8, -8) to (8, 8), res 2,176,
///         so D = 1,088 - 1,024 = 64 again, with raw H = 13 x + 17 y + 1 (at most 65,251 at (2,175, 2,175)). Three
///         tiles a side (tile 2 = block 16 only), so five distinct tiles can pass through the four-slot tile cache in
///         one test (FO76-BTD-ORIGIN review finding F2). Only its heights are pinned: its quadrant maps keep the byte
///         rules above, which wrap past index 20 on this larger grid.
///     </para>
/// </summary>
internal static class SyntheticOddFallout76Btd
{
    public const int CellMin = -4;
    public const int CellMax = 4;
    public const int CellsPerSide = 9;
    public const int Resolution = 1_152;

    /// <summary>Level-2 color positions in the file: (1,152 + 3) &gt;&gt; 2.</summary>
    public const int ColorResolution = 288;

    public const float MinHeight = -700f;
    public const float MaxHeight = 32_067.5f;
    public const int LandTextureCount = 20;
    public const int GroundCoverCount = 20;
    public const int QuadrantsPerSide = 18;
    public const int BaseTexture = 19;
    public const ushort HeightSentinel = 0xBEEF;
    public const ushort LandTextureSentinel = 0x7FFF;
    public const ushort ColorSentinel = 0x7FFF;

    private const int HeightBlockBytes = 49_152;
    private const int ColorBlockBytes = 32_768;
    private const int GroundCoverBlockBytes = 16_384;
    public const int WideCellMin = -8;
    public const int WideCellsPerSide = 17;
    public const int WideResolution = 2_176;

    private static readonly Layout s_odd = new(CellMin, CellsPerSide, 23, 31);
    private static readonly Layout s_wide = new(WideCellMin, WideCellsPerSide, 13, 17);
    private static readonly Lazy<byte[]> s_bytes = new(static () => Build(s_odd));
    private static readonly Lazy<byte[]> s_wideBytes = new(static () => Build(s_wide));

    /// <summary>The file, built once.</summary>
    public static byte[] Bytes => s_bytes.Value;

    /// <summary>The 17 x 17-cell file (see the class summary), built once.</summary>
    public static byte[] WideBytes => s_wideBytes.Value;

    /// <summary>
    ///     The file sample where cell <paramref name="cell" /> starts on either axis, by the game's rule
    ///     res/2 + 128c (the test's own arithmetic, not BtdFile's).
    /// </summary>
    public static int Origin(int cell)
    {
        return s_odd.Origin(cell);
    }

    /// <summary>True when the level-0 file sample (x, y) is inside the file.</summary>
    public static bool InFile(int x, int y)
    {
        return s_odd.InFile(x, y);
    }

    /// <summary>The raw height at an in-file sample: 23 x + 31 y + 1.</summary>
    public static int RawHeight(int x, int y)
    {
        return s_odd.RawHeight(x, y);
    }

    /// <summary>The raw height at an in-file sample of <see cref="WideBytes" />: 13 x + 17 y + 1.</summary>
    public static int WideRawHeight(int x, int y)
    {
        return s_wide.RawHeight(x, y);
    }

    /// <summary>The height of a raw sample of this file: exactly -700 + raw / 2.</summary>
    public static float Height(int raw)
    {
        return MinHeight + raw * 0.5f;
    }

    /// <summary>The decoded land-texture word at an in-file sample.</summary>
    public static int LandTextureWord(int x, int y)
    {
        var qx = x >> 6;
        var qy = y >> 6;
        return (qx & 7) | ((qy & 7) << 3) | ((qx >> 3) << 6) | ((qy >> 3) << 9);
    }

    /// <summary>The decoded ground-cover byte at an in-file sample (before the reader's quadrant mask).</summary>
    public static int GroundCoverByte(int x, int y)
    {
        return (((x >> 6) & 1) << 7) | (((y >> 6) & 1) << 6) | 1;
    }

    /// <summary>The color at an in-file level-2 position.</summary>
    public static int Color(int x2, int y2)
    {
        return (x2 >> 4) | ((y2 >> 4) << 5);
    }

    /// <summary>
    ///     The level whose stored data holds level-0 position (x, y): 4 (the base) when x and y are multiples of 16,
    ///     else l (3, 2, 1) when both are multiples of 2^l, else 0.
    /// </summary>
    public static int OwnerLevel(int x, int y)
    {
        for (var level = 4; level >= 1; level--)
        {
            var step = 1 << level;
            if (x % step == 0 && y % step == 0)
            {
                return level;
            }
        }

        return 0;
    }

    /// <summary>The FormID the LTEX table stores at <paramref name="index" />.</summary>
    public static uint LandTextureFormId(int index)
    {
        return 0x000A_0001u + (uint)index * 0x10u;
    }

    /// <summary>The FormID the GCVR table stores at <paramref name="index" />.</summary>
    public static uint GroundCoverFormId(int index)
    {
        return 0x000B_0001u + (uint)index * 0x10u;
    }

    private static byte[] Build(Layout layout)
    {
        var nCells = layout.CellsPerSide * layout.CellsPerSide;
        var blocksPerSide = new int[4];
        for (var level = 0; level < 4; level++)
        {
            blocksPerSide[level] = (layout.CellsPerSide + (1 << level) - 1) >> level; // 9, 5, 3, 2 (wide 17, 9, 5, 3)
        }

        var tables = new (uint Offset, uint Size)[4][];
        tables[3] = new (uint, uint)[blocksPerSide[3] * blocksPerSide[3] * 2];
        tables[2] = new (uint, uint)[blocksPerSide[2] * blocksPerSide[2] * 2];
        tables[1] = new (uint, uint)[blocksPerSide[1] * blocksPerSide[1]];
        tables[0] = new (uint, uint)[nCells * 2];

        using var data = new MemoryStream();
        for (var level = 3; level >= 0; level--)
        {
            var side = blocksPerSide[level];
            for (var by = 0; by < side; by++)
            {
                for (var bx = 0; bx < side; bx++)
                {
                    var n = by * side + bx;

                    // b = 0: heights then land textures (LoadBlock's table index (n << 1) + b at levels 2 and 3).
                    var heights = new byte[HeightBlockBytes];
                    FillHeightBlock(layout, heights, level, bx, by);
                    tables[level][level >= 2 ? n << 1 : n] = Append(data, heights);

                    if (level >= 2)
                    {
                        // b = 1 at levels 2 and 3: colors, 24,576 bytes of payload then zeros to 32,768.
                        var colors = new byte[ColorBlockBytes];
                        FillColorBlock(layout, colors, level, bx, by);
                        tables[level][(n << 1) + 1] = Append(data, colors);
                    }
                    else if (level == 0)
                    {
                        // b = 1 at level 0: ground cover, LoadBlock's table index n + cells.
                        var groundCover = new byte[GroundCoverBlockBytes];
                        FillGroundCoverBlock(groundCover, bx, by);
                        tables[0][n + nCells] = Append(data, groundCover);
                    }
                }
            }
        }

        using var file = new MemoryStream();
        using (var w = new BinaryWriter(file, Encoding.ASCII, true))
        {
            w.Write("BTDB"u8.ToArray());
            w.Write(6u);
            w.Write(MinHeight);
            w.Write(MaxHeight);
            w.Write(layout.Resolution);
            w.Write(layout.Resolution);
            w.Write(layout.CellMin);
            w.Write(layout.CellMin);
            w.Write(layout.CellMax);
            w.Write(layout.CellMax);
            w.Write((uint)LandTextureCount);
            for (var k = 0; k < LandTextureCount; k++)
            {
                w.Write(LandTextureFormId(k));
            }

            // Per-cell (min, max), row-major south to north (GetCellHeightRange's index), from the game's window.
            for (var cy = layout.CellMin; cy <= layout.CellMax; cy++)
            {
                for (var cx = layout.CellMin; cx <= layout.CellMax; cx++)
                {
                    var ox = layout.Origin(cx);
                    var oy = layout.Origin(cy);
                    var last = layout.Resolution - 1;
                    w.Write(Height(layout.RawHeight(ox, oy)));
                    w.Write(Height(layout.RawHeight(Math.Min(ox + 128, last), Math.Min(oy + 128, last))));
                }
            }

            // Land-texture map: 18 rows of 18 quadrant entries, 8 bytes each. Byte i < 5 is layer slot 4 - i, byte 7
            // the base (GetCellTextureSet), each stored as count - index (0 = none).
            for (var qy = 0; qy < layout.QuadrantsPerSide; qy++)
            {
                for (var qx = 0; qx < layout.QuadrantsPerSide; qx++)
                {
                    w.Write((byte)0); // slot 4
                    w.Write((byte)0); // slot 3
                    w.Write((byte)0); // slot 2
                    w.Write((byte)(LandTextureCount - qy)); // slot 1 = QY
                    w.Write((byte)(LandTextureCount - qx)); // slot 0 = QX
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((byte)(LandTextureCount - BaseTexture)); // base
                }
            }

            w.Write((uint)GroundCoverCount);
            for (var k = 0; k < GroundCoverCount; k++)
            {
                w.Write(GroundCoverFormId(k));
            }

            // Ground-cover map: byte 0 = QX, byte 1 = QY, bytes 2..7 = 0xFF (not a valid index).
            for (var qy = 0; qy < layout.QuadrantsPerSide; qy++)
            {
                for (var qx = 0; qx < layout.QuadrantsPerSide; qx++)
                {
                    w.Write((byte)qx);
                    w.Write((byte)qy);
                    for (var k = 2; k < 8; k++)
                    {
                        w.Write((byte)0xFF);
                    }
                }
            }

            // Level-4 base arrays, 72 x 72 (wide 136 x 136): base (x4, y4) is level-0 (16 x4, 16 y4) and level-2
            // (4 x4, 4 y4).
            for (var y4 = 0; y4 < layout.BaseSide; y4++)
            {
                for (var x4 = 0; x4 < layout.BaseSide; x4++)
                {
                    w.Write((ushort)layout.RawHeight(x4 * 16, y4 * 16));
                }
            }

            for (var y4 = 0; y4 < layout.BaseSide; y4++)
            {
                for (var x4 = 0; x4 < layout.BaseSide; x4++)
                {
                    w.Write(StoredLandTexture(x4 * 16, y4 * 16));
                }
            }

            for (var y4 = 0; y4 < layout.BaseSide; y4++)
            {
                for (var x4 = 0; x4 < layout.BaseSide; x4++)
                {
                    w.Write((ushort)Color(x4 * 4, y4 * 4));
                }
            }

            foreach (var level in new[] { 3, 2, 1, 0 })
            {
                foreach (var (offset, size) in tables[level])
                {
                    w.Write(offset);
                    w.Write(size);
                }
            }

            w.Write(data.ToArray());
        }

        return file.ToArray();
    }

    /// <summary>
    ///     One level-l height block (b = 0) as <c>LoadBlock</c> reads it: block (bx, by) covers 1 &lt;&lt; l cells a
    ///     side; its column c and row r sit at level-0 ((bx x 128 + c) &lt;&lt; l, (by x 128 + r) &lt;&lt; l). For each
    ///     even row r: the 64 odd columns of row r, then all 128 columns of row r + 1 (<c>LoadBlockLines16</c>); the 64
    ///     row pairs of heights, then the same for the land textures. 2 x 64 x 192 x 2 = 49,152 bytes.
    /// </summary>
    private static void FillHeightBlock(Layout layout, byte[] block, int level, int bx, int by)
    {
        var p = 0;
        foreach (var landTexture in new[] { false, true })
        {
            for (var r = 0; r < 128; r += 2)
            {
                for (var c = 1; c < 128; c += 2)
                {
                    p = Put(block, p,
                        HeightBlockValue(layout, landTexture, (bx * 128 + c) << level, (by * 128 + r) << level));
                }

                for (var c = 0; c < 128; c++)
                {
                    p = Put(block, p,
                        HeightBlockValue(layout, landTexture, (bx * 128 + c) << level, (by * 128 + r + 1) << level));
                }
            }
        }
    }

    /// <summary>
    ///     One level-l color block (l = 2 or 3, b = 1): column c and row r sit at level-2 ((bx x 128 + c) &lt;&lt;
    ///     (l - 2), (by x 128 + r) &lt;&lt; (l - 2)), in the same row-pair order: 64 x 192 x 2 = 24,576 bytes, then
    ///     zeros to the 32,768 bytes <c>LoadBlock</c> inflates.
    /// </summary>
    private static void FillColorBlock(Layout layout, byte[] block, int level, int bx, int by)
    {
        var shift = level - 2;
        var p = 0;
        for (var r = 0; r < 128; r += 2)
        {
            for (var c = 1; c < 128; c += 2)
            {
                p = Put(block, p, ColorBlockValue(layout, (bx * 128 + c) << shift, (by * 128 + r) << shift));
            }

            for (var c = 0; c < 128; c++)
            {
                p = Put(block, p, ColorBlockValue(layout, (bx * 128 + c) << shift, (by * 128 + r + 1) << shift));
            }
        }
    }

    /// <summary>
    ///     One level-0 ground-cover block (b = 1): 128 x 128 bytes, plain row-major (<c>LoadBlockLines8</c>), column c
    ///     and row r at level-0 (bx x 128 + c, by x 128 + r). Level-0 blocks end at 1,151 (wide 2,175): always in the
    ///     file.
    /// </summary>
    private static void FillGroundCoverBlock(byte[] block, int bx, int by)
    {
        for (var r = 0; r < 128; r++)
        {
            for (var c = 0; c < 128; c++)
            {
                block[(r << 7) | c] = ReverseBits(GroundCoverByte(bx * 128 + c, by * 128 + r));
            }
        }
    }

    private static ushort HeightBlockValue(Layout layout, bool landTexture, int x, int y)
    {
        if (!layout.InFile(x, y))
        {
            return landTexture ? LandTextureSentinel : HeightSentinel;
        }

        return landTexture ? StoredLandTexture(x, y) : (ushort)layout.RawHeight(x, y);
    }

    private static ushort ColorBlockValue(Layout layout, int x2, int y2)
    {
        if (x2 >= layout.ColorResolution || y2 >= layout.ColorResolution)
        {
            return ColorSentinel;
        }

        return (ushort)Color(x2, y2);
    }

    /// <summary>The stored land-texture word: the five decoded 3-bit groups in reverse order.</summary>
    private static ushort StoredLandTexture(int x, int y)
    {
        var decoded = LandTextureWord(x, y);
        var stored = 0;
        for (var group = 0; group < 5; group++)
        {
            stored |= ((decoded >> (3 * group)) & 7) << (3 * (4 - group));
        }

        return (ushort)stored;
    }

    private static byte ReverseBits(int value)
    {
        var reversed = 0;
        for (var bit = 0; bit < 8; bit++)
        {
            if (((value >> bit) & 1) != 0)
            {
                reversed |= 1 << (7 - bit);
            }
        }

        return (byte)reversed;
    }

    private static int Put(byte[] block, int p, ushort value)
    {
        block[p] = (byte)value;
        block[p + 1] = (byte)(value >> 8);
        return p + 2;
    }

    private static (uint Offset, uint Size) Append(MemoryStream data, byte[] block)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Fastest, true))
        {
            zlib.Write(block, 0, block.Length);
        }

        var entry = ((uint)data.Position, (uint)packed.Length);
        data.Write(packed.GetBuffer(), 0, (int)packed.Length);
        return entry;
    }

    /// <summary>
    ///     One square grid built by this class: cells CellMin..CellMin + CellsPerSide - 1 on both axes, res 128 x the
    ///     cell count, raw H = XFactor x + YFactor y + 1 at file sample (x, y).
    /// </summary>
    private sealed record Layout(int CellMin, int CellsPerSide, int XFactor, int YFactor)
    {
        public int Resolution => CellsPerSide * 128;

        public int CellMax => CellMin + CellsPerSide - 1;

        /// <summary>Level-2 color positions in the file: (res + 3) &gt;&gt; 2.</summary>
        public int ColorResolution => (Resolution + 3) >> 2;

        public int QuadrantsPerSide => CellsPerSide * 2;

        public int BaseSide => CellsPerSide * 8;

        public int Origin(int cell)
        {
            return Resolution / 2 + 128 * cell;
        }

        public bool InFile(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Resolution && y < Resolution;
        }

        public int RawHeight(int x, int y)
        {
            return XFactor * x + YFactor * y + 1;
        }
    }
}
