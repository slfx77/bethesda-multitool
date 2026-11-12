using System.IO.Compression;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Land;

/// <summary>
///     A small Fallout 76 terrain file (<c>.btd</c>, version 6) in the real file's layout, as
///     <c>BtdFile</c>'s constructor and <c>LoadTile</c> / <c>LoadBlock</c> read it (Read-3P, the fo76utils port): 16 x 16
///     cells, (-8, -8) to (7, 7), two by two 8 x 8-cell tiles. FO76-TERRLOD revision 2a, section 5 (R2-S3).
///     <list type="bullet">
///         <item>
///             Heights: raw h(x, y) = (37 x + 101 y + B(x, y)) mod 65,536 on the global level-0 lattice (x, y from the
///             BTD's SW corner, 0 to 2,047), stored as the nested pyramid: every 16th sample in the LOD4 header map, the
///             rest in zlib blocks of levels 3, 2 and 1 (and 0 when asked). B is a paraboloid bump, 4,000 raw high and 32
///             samples (1,024 units) in radius, centered on (136, 512): the border between the level-2 patch (2, -8, -8)
///             and the patches (3, -8, -4) and (4, -8, -4) north of it. Inside the bump's disk 37 x + 101 y + B stays
///             below 65,536 (at most 61,484, at (141, 525)), so the surface is curved there, never wrapped.
///         </item>
///         <item>
///             Heights convert exactly: MinHeight -700, MaxHeight 32,067.5, so a raw unit is exactly 0.5 world units and
///             every height is -700 + raw / 2 in float32 without rounding.
///         </item>
///         <item>
///             18 land textures (FormID 0x000A0001 + 0x10 x index). Per cell quadrant: the alpha region, cells x 4 to 7,
///             y -8 to -5, has base 2 with layer slot 0 = texture 3 and slot 2 = texture 4; the seventeen region, cells x 0
///             to 3, y 0 to 3, has base 2 + (quadrant ordinal mod 16), ordinal ((y x 4 + x) x 4 + quadrant) with x, y from
///             the region's SW cell, so textures 2 to 17 each own four quadrants; every other quadrant has base 1 north of
///             cell row -7 (y &gt;= -6) and base 0 south of it, no layers.
///         </item>
///         <item>
///             Alphas: at every sample the decoded slot k weight is k + 1 + ((x &gt;&gt; 6) &amp; 1) (1 to 5 in a cell's
///             west half, 2 to 6 in its east half), stored with the five 3-bit groups reversed, the inverse of
///             <c>GetCellLandTexture</c>'s shuffle (its two steps reverse the group order).
///         </item>
///     </list>
///     No ground cover (count 0), vertex colors zero, every cell's (min, max) the world's. The level-0 blocks are written
///     only on request: without them a level-0 read fails with "empty compressed block", which no terrain LOD path
///     makes. The bytes are built once and shared; <c>BtdFile(byte[])</c> only reads them.
/// </summary>
internal static class SyntheticFallout76Btd
{
    public const int CellMinX = -8;
    public const int CellMinY = -8;
    public const int CellMaxX = 7;
    public const int CellMaxY = 7;
    public const int CellsPerSide = 16;
    public const int SamplesPerSide = CellsPerSide * 128;
    public const float MinHeight = -700f;
    public const float MaxHeight = 32_067.5f;
    public const int LandTextureCount = 18;
    public const int BumpCenterX = 136;
    public const int BumpCenterY = 512;
    public const int BumpRadiusSquared = 1_024;
    public const int BumpHeight = 4_000;

    /// <summary>The texture of the cells' north default (y &gt;= -6).</summary>
    public const int NorthTexture = 1;

    /// <summary>The texture of the cells' south default (y &lt;= -7).</summary>
    public const int SouthTexture = 0;

    private const int BlockBytes = 49_152;

    private static readonly Lazy<byte[]> s_bytes = new(() => Build(false));

    /// <summary>The file without level-0 blocks, built once.</summary>
    public static byte[] Bytes => s_bytes.Value;

    /// <summary>The FormID the LTEX table stores at <paramref name="index" />.</summary>
    public static uint LandTextureFormId(int index)
    {
        return 0x000A_0001u + (uint)index * 0x10u;
    }

    /// <summary>The paraboloid bump at a global sample: floor(4,000 x (1,024 - r²) / 1,024) inside radius 32, else 0.</summary>
    public static int Bump(int x, int y)
    {
        var dx = x - BumpCenterX;
        var dy = y - BumpCenterY;
        var r2 = dx * dx + dy * dy;
        return r2 < BumpRadiusSquared ? (BumpHeight * (BumpRadiusSquared - r2)) >> 10 : 0;
    }

    /// <summary>The raw height at a global level-0 sample (0 to 2,047 on both axes).</summary>
    public static ushort RawHeight(int x, int y)
    {
        return (ushort)((37 * x + 101 * y + Bump(x, y)) & 0xFFFF);
    }

    /// <summary>The height <c>BtdFile.SampleToHeight</c> gives for a raw sample of this file: exactly -700 + raw / 2.</summary>
    public static float Height(ushort raw)
    {
        return MinHeight + raw * 0.5f;
    }

    /// <summary>The decoded weight (0 to 7) of layer slot <paramref name="slot" /> at global sample column x.</summary>
    public static int AlphaWeight(int x, int slot)
    {
        return slot + 1 + ((x >> 6) & 1);
    }

    /// <summary>
    ///     The stored alpha word at global sample column x (it does not depend on the row): the five decoded 3-bit groups
    ///     in reverse order.
    /// </summary>
    public static ushort RawAlpha(int x)
    {
        var stored = 0;
        for (var slot = 0; slot < 5; slot++)
        {
            stored |= AlphaWeight(x, slot) << (3 * (4 - slot));
        }

        return (ushort)stored;
    }

    /// <summary>
    ///     The texture indices of one cell quadrant (0 SW, 1 SE, 2 NW, 3 NE): the base and the five layer slots, -1 for
    ///     none.
    /// </summary>
    public static (int Base, int[] Layers) TextureSet(int cellX, int cellY, int quadrant)
    {
        if (cellX is >= 4 and <= 7 && cellY is >= -8 and <= -5)
        {
            return (2, [3, -1, 4, -1, -1]);
        }

        if (cellX is >= 0 and <= 3 && cellY is >= 0 and <= 3)
        {
            var ordinal = (cellY * 4 + cellX) * 4 + quadrant;
            return (2 + ordinal % 16, [-1, -1, -1, -1, -1]);
        }

        return (cellY >= -6 ? NorthTexture : SouthTexture, [-1, -1, -1, -1, -1]);
    }

    /// <summary>Builds the file.</summary>
    /// <param name="includeLevel0">Also write the 256 level-0 blocks (12 MB before compression).</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] Build(bool includeLevel0)
    {
        const int nCells = CellsPerSide * CellsPerSide;
        var tables = new (uint Offset, uint Size)[4][];
        tables[3] = new (uint, uint)[((CellsPerSide + 7) >> 3) * ((CellsPerSide + 7) >> 3) * 2];
        tables[2] = new (uint, uint)[((CellsPerSide + 3) >> 2) * ((CellsPerSide + 3) >> 2) * 2];
        tables[1] = new (uint, uint)[((CellsPerSide + 1) >> 1) * ((CellsPerSide + 1) >> 1)];
        tables[0] = new (uint, uint)[nCells * 2];

        using var data = new MemoryStream();
        var block = new byte[BlockBytes];
        for (var level = 3; level >= (includeLevel0 ? 0 : 1); level--)
        {
            var blocksPerSide = CellsPerSide >> level;
            for (var by = 0; by < blocksPerSide; by++)
            {
                for (var bx = 0; bx < blocksPerSide; bx++)
                {
                    FillBlock(block, level, bx, by);
                    var packed = Compress(block);
                    var n = by * blocksPerSide + bx;
                    if (level >= 2)
                    {
                        n <<= 1; // (n << 1) + b, b = 0: heights and alphas; the vertex-color blocks stay empty
                    }

                    tables[level][n] = ((uint)data.Position, (uint)packed.Length);
                    data.Write(packed);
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
            w.Write(SamplesPerSide);
            w.Write(SamplesPerSide);
            w.Write(CellMinX);
            w.Write(CellMinY);
            w.Write(CellMaxX);
            w.Write(CellMaxY);
            w.Write((uint)LandTextureCount);
            for (var k = 0; k < LandTextureCount; k++)
            {
                w.Write(LandTextureFormId(k));
            }

            for (var cell = 0; cell < nCells; cell++)
            {
                w.Write(MinHeight);
                w.Write(MaxHeight);
            }

            // Land-texture map: (2 x cells) rows of (2 x cells) quadrant entries, 8 bytes each. Bytes 0 to 4 are layer
            // slots 4 to 0, byte 7 the base (GetCellTextureSet: byte i < 5 goes to slot 4 - i, the LAST stored byte is
            // the base), each stored as count - index (0 = none).
            for (var row = 0; row < CellsPerSide * 2; row++)
            {
                for (var column = 0; column < CellsPerSide * 2; column++)
                {
                    var quadrant = ((row & 1) << 1) | (column & 1);
                    var (baseIndex, layers) = TextureSet(CellMinX + (column >> 1), CellMinY + (row >> 1), quadrant);
                    for (var i = 0; i < 5; i++)
                    {
                        w.Write(Encode(layers[4 - i]));
                    }

                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write(Encode(baseIndex));
                }
            }

            w.Write(0u); // ground cover count
            w.Write(new byte[nCells * 32]); // ground cover map

            const int lod4PerSide = CellsPerSide * 8;
            for (var y4 = 0; y4 < lod4PerSide; y4++)
            {
                for (var x4 = 0; x4 < lod4PerSide; x4++)
                {
                    w.Write(RawHeight(x4 * 16, y4 * 16));
                }
            }

            for (var y4 = 0; y4 < lod4PerSide; y4++)
            {
                for (var x4 = 0; x4 < lod4PerSide; x4++)
                {
                    w.Write(RawAlpha(x4 * 16));
                }
            }

            w.Write(new byte[nCells * 128]); // LOD4 vertex colors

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

    private static byte Encode(int index)
    {
        return index < 0 ? (byte)0 : (byte)(LandTextureCount - index);
    }

    /// <summary>
    ///     One level-l block (b = 0) as <c>LoadBlock</c> reads it: block (bx, by) covers 1 &lt;&lt; l cells a side, its
    ///     level-l column c and row r sit at global sample ((bx x 128 + c) &lt;&lt; l, (by x 128 + r) &lt;&lt; l). For
    ///     each even row r: the 64 odd columns of row r, then all 128 columns of row r + 1 (<c>LoadBlockLines16</c>);
    ///     the 64 row pairs of heights, then the same for the alphas.
    /// </summary>
    private static void FillBlock(byte[] block, int level, int bx, int by)
    {
        var p = 0;
        foreach (var alphas in new[] { false, true })
        {
            for (var r = 0; r < 128; r += 2)
            {
                for (var c = 1; c < 128; c += 2)
                {
                    p = Put(block, p, Value(alphas, (bx * 128 + c) << level, (by * 128 + r) << level));
                }

                for (var c = 0; c < 128; c++)
                {
                    p = Put(block, p, Value(alphas, (bx * 128 + c) << level, (by * 128 + r + 1) << level));
                }
            }
        }
    }

    private static ushort Value(bool alphas, int x, int y)
    {
        return alphas ? RawAlpha(x) : RawHeight(x, y);
    }

    private static int Put(byte[] block, int p, ushort value)
    {
        block[p] = (byte)value;
        block[p + 1] = (byte)(value >> 8);
        return p + 2;
    }

    private static byte[] Compress(byte[] block)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Fastest, true))
        {
            zlib.Write(block, 0, block.Length);
        }

        return packed.ToArray();
    }
}
