using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Land;

/// <summary>
///     Fallout 76's cell origin on the installed <c>Data\Terrain\*.btd</c> files (FO76-BTD-ORIGIN design 6.3, Bucket B).
///     The game starts cell c at level-0 sample res/2 + 128c on each axis (Read in Fallout76.exe 0x073A245, 0x0735C2D,
///     0x074F350; FO76-CLIPMAP verify/VERDICT.md row 4); BMT used 128 (c - CellMin) until FO76-BTD-ORIGIN. The gap is
///     res/2 + 128 CellMin: 64 samples on Appalachia (201 cells), 0 on the Pitt (50 cells). The control is the file's
///     own per-cell (min, max) table, read here from the bytes, never through <see cref="BtdFile" />. The figures are
///     Measured by the design's scripts: <c>design/d1_walks.txt</c> (Appalachia), <c>design/d5_pitt.txt</c> (the Pitt).
///     No plugin is opened. The data folder is FALLOUT76_DATA_DIR, else the Steam install, as
///     TerrainClipmapRetailTests.
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class BtdCellOriginRetailTests
{
    /// <summary>
    ///     The code-level control: every cell's level-4 base (8 x 8, positions res/2 + 128c + 16i, the test's own
    ///     arithmetic) read through <see cref="BtdFile.GetCellHeightMap" /> lies inside the file's own (min, max) entry for
    ///     that cell, within half a raw step; a position past the file reads raw 0 (the game's zero fill). Expected
    ///     (d1_walks.txt, d5_pitt.txt): Appalachia 0 of 40,401 cells outside and 12,848 positions past the file (200 x 32 +
    ///     200 x 32 + 48: the outer half of the x = 100 and y = 100 cells); the Pitt 0 of 2,500 and 0. The same test then
    ///     indexes the file's own level-4 base at 128 (c - CellMin) (<see cref="CountCellsOutside" />, arithmetic on the
    ///     bytes, no BtdFile code path): on Appalachia more than 30,000 cells fall outside (33,929), so this test fails
    ///     against the reader as it was before FO76-BTD-ORIGIN and cannot pass by accident; on the Pitt the two origins
    ///     are the same (0). Near misses: the old origin in BtdFile (33,929 cells outside on Appalachia); a fixed +64
    ///     (wrong for the Pitt: 23 cells outside, and 3,184 positions read 0 where the file holds samples, d5_pitt.txt);
    ///     +16 (799 such positions on the Pitt, each 0 = MinHeight below its cell's stored min); no zero fill past the
    ///     file (a recycled tile slot's data at the 12,848 positions); a range table moved with the origin.
    /// </summary>
    [Theory]
    [InlineData("Appalachia", 40_401, 12_848, 30_001, 40_401)]
    [InlineData("EXM1PittWorldspace", 2_500, 0, 0, 0)]
    public void StoredRange_FitsTheGameOrigin(string world, int cells, int pastFilePositions, int oldOriginOutsideMin,
        int oldOriginOutsideMax)
    {
        var path = BtdPath(DataFolder(), world);
        var stored = StoredBtd.Read(path);
        using var btd = new BtdFile(path);
        Assert.False(btd.IsStarfield);
        Assert.Equal(stored.NCellsX, btd.NCellsX);
        Assert.Equal(stored.NCellsY, btd.NCellsY);
        Assert.Equal(cells, stored.NCellsX * stored.NCellsY);

        var tolerance = stored.HalfRawStep;
        var buf = new ushort[64];
        var visited = 0;
        var rangeMismatches = 0;
        var cellsOutside = 0;
        var pastFile = 0;
        var pastFileNonZero = 0;
        for (var cellY = stored.CellMinY; cellY <= stored.CellMaxY; cellY++)
        {
            for (var cellX = stored.CellMinX; cellX <= stored.CellMaxX; cellX++)
            {
                var (low, high) = stored.Range(cellX, cellY);
                var (readLow, readHigh) = btd.GetCellHeightRange(cellX, cellY);
                if (!readLow.Equals(low) || !readHigh.Equals(high))
                {
                    rangeMismatches++;
                }

                btd.GetCellHeightMap(buf, cellX, cellY, 4);
                var originX = (stored.ResolutionX >> 1) + (cellX << 7);
                var originY = (stored.ResolutionY >> 1) + (cellY << 7);
                var outside = false;
                for (var j = 0; j < 8; j++)
                {
                    var y = originY + (j << 4);
                    for (var i = 0; i < 8; i++)
                    {
                        var x = originX + (i << 4);
                        var raw = buf[(j << 3) | i];
                        if (x < 0 || x >= stored.ResolutionX || y < 0 || y >= stored.ResolutionY)
                        {
                            pastFile++;
                            if (raw != 0)
                            {
                                pastFileNonZero++;
                            }

                            continue;
                        }

                        var height = stored.Height(raw);
                        if (height < low - tolerance || height > high + tolerance)
                        {
                            outside = true;
                        }
                    }
                }

                if (outside)
                {
                    cellsOutside++;
                }

                visited++;
            }
        }

        Assert.Equal(cells, visited);
        Assert.Equal(0, rangeMismatches);
        Assert.Equal(0, cellsOutside);
        Assert.Equal(pastFilePositions, pastFile);
        Assert.Equal(0, pastFileNonZero);

        // The old origin on the same file's samples: the reader before FO76-BTD-ORIGIN would have failed above.
        var oldOriginOutside = CountCellsOutside(stored, cellX => (cellX - stored.CellMinX) << 7,
            cellY => (cellY - stored.CellMinY) << 7);
        Assert.InRange(oldOriginOutside, oldOriginOutsideMin, oldOriginOutsideMax);
    }

    /// <summary>
    ///     The independent twin of <see cref="StoredRange_FitsTheGameOrigin" />, from the test's own read of the level-4
    ///     base only (never through <see cref="BtdFile" />): cells whose 8 x 8 base samples leave the file's own (min, max)
    ///     entry, positions past the file skipped (d1_walks.txt): the game's origin on both axes 0; the old origin
    ///     128 (c - CellMin) 33,929; the game's on x and the old on y 31,244; the old on x and the game's on y 31,731. Near
    ///     misses: a control that cannot tell the origins apart (a coarse table, a wrong base offset) would not give 0
    ///     against 33,929; an origin moved on one axis only leaves more than 31,000 cells outside.
    /// </summary>
    [Fact]
    public void StoredRange_RejectsTheOldOrigin()
    {
        var stored = StoredBtd.Read(BtdPath(DataFolder(), "Appalachia"));
        Assert.Equal(201, stored.NCellsX);
        Assert.Equal(201, stored.NCellsY);
        int GameX(int cellX) => (stored.ResolutionX >> 1) + (cellX << 7);
        int GameY(int cellY) => (stored.ResolutionY >> 1) + (cellY << 7);
        int OldX(int cellX) => (cellX - stored.CellMinX) << 7;
        int OldY(int cellY) => (cellY - stored.CellMinY) << 7;

        Assert.Equal(0, CountCellsOutside(stored, GameX, GameY));
        var oldOutside = CountCellsOutside(stored, OldX, OldY);
        Assert.True(oldOutside > 30_000, $"the old origin leaves {oldOutside} cells outside; expected more than 30,000");
        Assert.Equal(33_929, oldOutside);
        Assert.Equal(31_244, CountCellsOutside(stored, GameX, OldY));
        Assert.Equal(31_731, CountCellsOutside(stored, OldX, GameY));
    }

    /// <summary>
    ///     Named samples through <see cref="BtdFile.GetCellHeightSample" />, as the verifier and d1_walks.txt read them
    ///     (FO76-CLIPMAP verify/v_bytes.txt; design 3.3): cell (0, 0) at sample (12,864 + 1 &lt;&lt; lod), cell (-30, 20) at
    ///     (9,024, 15,424), cell (100, 100) local (1, 1) in the file and local (64, 64) = sample (25,728, 25,728), the first
    ///     past the file, reading 0 = -700. Tolerance 0.01 (the literals are rounded to two places). Near misses: the old
    ///     origin gives 18,941.73 at (0, 0, 1, 1, 0) and 9,498.47 at (-30, 20, 1, 1, 0); a local position not scaled by
    ///     the lod (sample (12,865, 12,865) at lod 3) gives 19,651.82 in place of 19,783.04; the old origin at (100, 100,
    ///     64, 64) reads a real sample (in the file), not -700.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0, 0, 0, 19_639.36f)]
    [InlineData(0, 0, 1, 1, 0, 19_651.82f)]
    [InlineData(0, 0, 1, 1, 3, 19_783.04f)]
    [InlineData(-30, 20, 0, 0, 0, 10_169.98f)]
    [InlineData(-30, 20, 1, 1, 0, 10_177.70f)]
    [InlineData(-30, 20, 1, 1, 3, 10_285.16f)]
    [InlineData(100, 100, 1, 1, 0, 14_578.42f)]
    [InlineData(100, 100, 64, 64, 0, -700f)]
    public void NamedSamples_MatchTheVerifier(int cellX, int cellY, int sampleX, int sampleY, int lod, float expected)
    {
        using var btd = new BtdFile(BtdPath(DataFolder(), "Appalachia"));
        Assert.InRange(btd.GetCellHeightSample(cellX, cellY, sampleX, sampleY, lod), expected - 0.01f,
            expected + 0.01f);
    }

    /// <summary>
    ///     The per-cell range table is indexed by cell and is NOT moved by the origin (design 3.2, contract 2):
    ///     <see cref="BtdFile.GetCellHeightRange" /> at (0, 0) (18,304.65, 22,723.18) and (-30, 20) (10,167.61,
    ///     12,047.94), as before FO76-BTD-ORIGIN (d1_walks.txt). Near miss: a table index taken from the moved sample
    ///     origin or shifted by the gap (another cell's pair).
    /// </summary>
    [Theory]
    [InlineData(0, 0, 18_304.65f, 22_723.18f)]
    [InlineData(-30, 20, 10_167.61f, 12_047.94f)]
    public void NamedRanges_StayIndexedByCell(int cellX, int cellY, float min, float max)
    {
        using var btd = new BtdFile(BtdPath(DataFolder(), "Appalachia"));
        var (low, high) = btd.GetCellHeightRange(cellX, cellY);
        Assert.InRange(low, min - 0.01f, min + 0.01f);
        Assert.InRange(high, max - 0.01f, max + 0.01f);
    }

    /// <summary>
    ///     The texture layers of cell (0, 0) (design 3.3, d1_walks.txt): the land-texture word at lod 0 local (1, 1)
    ///     (sample (12,865, 12,865)) decodes to 0x003F; the color at lod 2 local (0, 0) and (1, 1) (level-2 (3,216, 3,216)
    ///     and (3,217, 3,217)) is 0xB5AC; the texture set (buffer prefilled 0xFF, as every caller does) takes the quadrant
    ///     entries (201, 201) to (202, 202) of the 402 x 402 maps. Near misses, the old origin: LTEX 0x0028, colors 0xB5AD
    ///     and 0xB9CD, quadrants (200, 200) to (201, 201) (texture set
    ///     24201b100e02ffffffff02ff0104ff00 24201b160f02ffffffff02ff01030500 ...).
    /// </summary>
    [Fact]
    public void TextureSet_AndLayers_AtCellZero()
    {
        using var btd = new BtdFile(BtdPath(DataFolder(), "Appalachia"));
        var landTexture = new ushort[128 * 128];
        btd.GetCellLandTexture(landTexture, 0, 0);
        Assert.Equal(0x003F, (int)landTexture[(1 << 7) | 1]);

        var color = new ushort[32 * 32];
        btd.GetCellTerrainColor(color, 0, 0, 2);
        Assert.Equal(0xB5AC, (int)color[0]);
        Assert.Equal(0xB5AC, (int)color[(1 << 5) | 1]);

        var textureSet = new byte[64];
        Array.Fill(textureSet, (byte)0xFF);
        btd.GetCellTextureSet(textureSet, 0, 0);
        Assert.Equal(
            "24241b160a02ffffffffffff02010300" + "24241b160a02ffffffffffff02010300" +
            "241b16100f02ffffffff0201ff040500" + "241b16100f02ffffffff020103ffff00",
            Convert.ToHexStringLower(textureSet));
    }

    /// <summary>
    ///     Cells whose 8 x 8 level-4 base samples, taken from the file's own base array at (origin &gt;&gt; 4) + i on each
    ///     axis, leave the file's own (min, max) entry by more than half a raw step; positions past the file are skipped.
    ///     Arithmetic on the bytes only, as d1_walks.py and d5_pitt.py count: no <see cref="BtdFile" /> code path.
    /// </summary>
    private static int CountCellsOutside(StoredBtd stored, Func<int, int> originX, Func<int, int> originY)
    {
        var width = stored.NCellsX << 3;
        var height = stored.NCellsY << 3;
        var tolerance = stored.HalfRawStep;
        var outsideCells = 0;
        for (var cellY = stored.CellMinY; cellY <= stored.CellMaxY; cellY++)
        {
            for (var cellX = stored.CellMinX; cellX <= stored.CellMaxX; cellX++)
            {
                var (low, high) = stored.Range(cellX, cellY);
                var x0 = originX(cellX) >> 4;
                var y0 = originY(cellY) >> 4;
                var outside = false;
                for (var y = y0; y < y0 + 8 && !outside; y++)
                {
                    for (var x = x0; x < x0 + 8; x++)
                    {
                        if (x < 0 || x >= width || y < 0 || y >= height)
                        {
                            continue;
                        }

                        var value = stored.Height(stored.Level4Heights[(y * width) + x]);
                        if (value < low - tolerance || value > high + tolerance)
                        {
                            outside = true;
                            break;
                        }
                    }
                }

                if (outside)
                {
                    outsideCells++;
                }
            }
        }

        return outsideCells;
    }

    private static string DataFolder()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = Environment.GetEnvironmentVariable("FALLOUT76_DATA_DIR") ??
                   RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipUnless(data is not null && Directory.Exists(data), RealAssetPaths.SkipMessage("Fallout 76 Data folder"));
        return data;
    }

    private static string BtdPath(string data, string world)
    {
        var path = BtdTerrainInjector.LooseBtdPath(data, world);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage($@"Fallout 76 Data\Terrain\{world}.btd"));
        return path;
    }

    /// <summary>
    ///     The Fallout 76 BTD fields this test reads itself, by the layout BtdFile's constructor walks (version 5/6, not
    ///     Starfield): header 0x00..0x2B, land-texture ids at 0x2C, the per-cell (min, max) floats, the land-texture
    ///     quadrant map (32 bytes a cell), the ground-cover count and ids, the ground-cover quadrant map (32 bytes a cell),
    ///     then the level-4 base heights, row-major, 8 NCellsX samples a row. Only the range table and the base heights
    ///     are read (n x 8 and n x 128 bytes), never the whole file.
    /// </summary>
    private sealed class StoredBtd
    {
        private StoredBtd(float minHeight, float maxHeight, int resolutionX, int resolutionY, int cellMinX,
            int cellMinY, int cellMaxX, int cellMaxY, float[] cellRanges, ushort[] level4Heights)
        {
            MinHeight = minHeight;
            MaxHeight = maxHeight;
            ResolutionX = resolutionX;
            ResolutionY = resolutionY;
            CellMinX = cellMinX;
            CellMinY = cellMinY;
            CellMaxX = cellMaxX;
            CellMaxY = cellMaxY;
            CellRanges = cellRanges;
            Level4Heights = level4Heights;
        }

        public float MinHeight { get; }

        public float MaxHeight { get; }

        public int ResolutionX { get; }

        public int ResolutionY { get; }

        public int CellMinX { get; }

        public int CellMinY { get; }

        public int CellMaxX { get; }

        public int CellMaxY { get; }

        public int NCellsX => CellMaxX + 1 - CellMinX;

        public int NCellsY => CellMaxY + 1 - CellMinY;

        /// <summary>(min, max) per cell, row-major from (CellMinX, CellMinY).</summary>
        public float[] CellRanges { get; }

        /// <summary>The level-4 base heights, (8 NCellsX) x (8 NCellsY), row-major south to north.</summary>
        public ushort[] Level4Heights { get; }

        /// <summary>Half a raw step, in double as the design's scripts take it.</summary>
        public double HalfRawStep => 0.5 * ((double)MaxHeight - MinHeight) / 65535.0;

        /// <summary>A raw sample's height, in double as the design's scripts compute it.</summary>
        public double Height(ushort raw)
        {
            return MinHeight + (raw * ((double)MaxHeight - MinHeight) / 65535.0);
        }

        public (float Min, float Max) Range(int cellX, int cellY)
        {
            var index = ((cellY - CellMinY) * NCellsX) + (cellX - CellMinX);
            return (CellRanges[index << 1], CellRanges[(index << 1) + 1]);
        }

        public static StoredBtd Read(string path)
        {
            using var stream = File.OpenRead(path);
            var head = ReadAt(stream, 0, 0x2C);
            Assert.True(head.AsSpan(0, 4).SequenceEqual("BTDB"u8), "not a BTD");
            var minHeight = BinaryPrimitives.ReadSingleLittleEndian(head.AsSpan(0x08));
            var maxHeight = BinaryPrimitives.ReadSingleLittleEndian(head.AsSpan(0x0C));
            var resolutionX = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x10)));
            var resolutionY = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x14)));
            var cellMinX = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(0x18));
            var cellMinY = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(0x1C));
            var cellMaxX = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(0x20));
            var cellMaxY = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(0x24));
            Assert.True((cellMinX | cellMinY | cellMaxX | cellMaxY) != 0, "a Starfield-style header");
            var landTextureCount = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(0x28));
            var cells = checked((cellMaxX + 1 - cellMinX) * (cellMaxY + 1 - cellMinY));

            var rangeOffset = 0x2CL + (4L * landTextureCount);
            var rangeBytes = ReadAt(stream, rangeOffset, cells * 8);
            var cellRanges = new float[cells * 2];
            for (var i = 0; i < cellRanges.Length; i++)
            {
                cellRanges[i] = BinaryPrimitives.ReadSingleLittleEndian(rangeBytes.AsSpan(i << 2));
            }

            // Past the range table (8 bytes a cell) and the land-texture quadrant map (32 bytes a cell).
            var groundCoverCountOffset = rangeOffset + (40L * cells);
            var groundCoverCount =
                BinaryPrimitives.ReadInt32LittleEndian(ReadAt(stream, groundCoverCountOffset, 4));
            var baseOffset = groundCoverCountOffset + 4 + (4L * groundCoverCount) + (32L * cells);
            var baseBytes = ReadAt(stream, baseOffset, cells * 128);
            var level4Heights = new ushort[cells * 64];
            for (var i = 0; i < level4Heights.Length; i++)
            {
                level4Heights[i] = BinaryPrimitives.ReadUInt16LittleEndian(baseBytes.AsSpan(i << 1));
            }

            return new StoredBtd(minHeight, maxHeight, resolutionX, resolutionY, cellMinX, cellMinY, cellMaxX,
                cellMaxY, cellRanges, level4Heights);
        }

        private static byte[] ReadAt(FileStream stream, long offset, int count)
        {
            stream.Seek(offset, SeekOrigin.Begin);
            var bytes = new byte[count];
            stream.ReadExactly(bytes);
            return bytes;
        }
    }
}
