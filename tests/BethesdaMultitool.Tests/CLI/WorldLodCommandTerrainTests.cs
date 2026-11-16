using System.Buffers.Binary;
using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Tests.Core.Formats.Esm.Land;
using BethesdaMultitool.Tests.Core.WorldData.ObjectLod;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>world lod --terrain</c> prints Fallout 76's five terrain grids (FO76-CLIPMAP-DRAW design r2 9.1) over a
///     temporary Data folder: one hand-built GNRL BA2 holding the <c>.lod</c> (-32, -32, 64, 4, 32) of world W and one
///     merged L4 block (the index needs an aligned block), plus <c>Terrain\W.btd</c> written from
///     <see cref="SyntheticOddFallout76Btd" /> (9 x 9 cells, -4 to 4, res 1,152, every level stored).
///     <para>
///         Every figure pinned below is worked by hand from the design's rules (2.1 for the snap and the origins, 5.1
///         to 5.3 and 5.8), never taken from the code under test; the arithmetic is in the staging log of FO76-K1 too:
///         <list type="bullet">
///             <item>
///                 Origins: sw -32 rem 32 = 0, so o = 0 x 8 - 60 + {0, 4, 12, 28, 60} = -60 / -56 / -48 / -32 / 0 on
///                 both axes; steps 8 / 16 / 32 / 64 / max(128, 8 x 32) = 256, in 512-unit units.
///             </item>
///             <item>
///                 Camera at the center of cell (0, 0), 2,048 = 4 units: C = floor((4 - o) / step + 0.5) x step + o =
///                 floor(8.5) x 8 - 60 = 4; floor(4.25) x 16 - 56 = 8; floor(2.125) x 32 - 48 = 16; floor(1.0625) x
///                 64 - 32 = 32; floor(0.515625) x 256 + 0 = 0, on both axes. Center samples 16 C + 576: 640 / 704 /
///                 832 / 1,088 / 576; windows [center - 512 x 2^L, + 1,024 x 2^L): [128, 1,152), [-320, 1,728),
///                 [-1,216, 2,880), [-3,008, 5,184), [-7,616, 8,768); texel origins start / 2^L: 128 / -160 / -304 /
///                 -376 / -476; in cells (32 (s - 576) / 4,096): [-3.5, 4.5), [-7, 9), [-14, 18), [-28, 36), [-64,
///                 64). Level 4 draws to 8,768 - 256 = 8,512 (world 253,952).
///             </item>
///             <item>
///                 Drawn edges from 2,048: +x 16,384 / 34,816 / 71,680 / 145,408 / 251,904; -x 16,384 / 30,720 /
///                 59,392 / 116,736 / 264,192 (y the same). Reach past the file, (drawn end - 1,152) / 128 east and
///                 -start / 128 west: 0 / 4.5 / 13.5 / 31.5 / 57.5 and -1 / 2.5 / 9.5 / 23.5 / 59.5. Farthest drawn
///                 corner: level-4 patch (-32, -32) at (-262,144, -262,144), 264,192 x sqrt 2 = 373,623.91.
///             </item>
///             <item>
///                 Patches (16 x 2^L samples, patch p from center + 16 x 2^L p): level 0's 64 a side lie in [128,
///                 1,152), all inside: 4,096, none past. Level 1: inside for p in [-22, 13] (p = -22 starts at 0, p =
///                 13 ends at 1,152), wholly past for the other 28; its hole (level 0's window) is p in [-18, 13] on
///                 both axes, so it draws 4,096 - 1,024 = 3,072, inside 36 x 36 - 32 x 32 = 272, wholly past 2,800,
///                 partly 0 (every patch edge falls on 0 and 1,152). Levels 2 to 4: the hole covers the whole file on
///                 each axis (level 1's window [-320, 1,728) and wider), so every drawn patch is wholly past on one
///                 axis: 3,072 / 3,072 / 2,945 (63 x 63 - 1,024), none partly. Total 16,257.
///             </item>
///             <item>
///                 Blocks a full fill reads (the window clipped to [0, 1,152), a level-l block 128 &lt;&lt; l
///                 samples): grid 0 4 + 9 + 25 + 64 height and land texture and 64 ground cover = 166; grid 1 4 + 9 +
///                 25 = 38; grid 2 4 + 9 and 13 color = 26; grid 3 4 and 4 color = 8; grid 4 none: 238 in all, 102 + 38
///                 + 13 + 4 = 157 of them height blocks, the ones the reader inflates.
///             </item>
///         </list>
///     </para>
/// </summary>
public sealed class WorldLodCommandTerrainTests
{
    private const string World = "W";

    // The odd fixture's level-1 block table (5 x 5 entries of 8 bytes) and its block data (SyntheticOddFallout76Btd's
    // summary: "L1 0x91E8 (5 x 5 = 25) ... block data 0x97C0").
    private const int Level1TableOffset = 0x91E8;

    private const int Level1BlocksPerSide = 5;

    private const int BlockDataOffset = 0x97C0;

    // Per grid, levels 0 to 4, at the center of cell (0, 0) (the class summary's arithmetic).
    private static readonly int[] CellZeroCenters = [4, 8, 16, 32, 0];

    private static readonly int[] CellZeroCenterWorlds = [2048, 4096, 8192, 16384, 0];

    private static readonly double[] CellZeroWindowStartCells = [-3.5, -7, -14, -28, -64];

    private static readonly double[] CellZeroWindowEndCells = [4.5, 9, 18, 36, 64];

    private static readonly int[] CellZeroSampleMin = [128, -320, -1216, -3008, -7616];

    private static readonly int[] CellZeroSampleMax = [1151, 1727, 2879, 5183, 8767];

    private static readonly int[] CellZeroTexelOrigins = [128, -160, -304, -376, -476];

    private static readonly double[] CellZeroEdgesPlus = [16384, 34816, 71680, 145408, 251904];

    private static readonly double[] CellZeroEdgesMinus = [16384, 30720, 59392, 116736, 264192];

    private static readonly int[] CellZeroDrawn = [4096, 3072, 3072, 3072, 2945];

    private static readonly int[] CellZeroWhollyPast = [0, 2800, 3072, 3072, 2945];

    private static readonly double[] CellZeroReachEast = [0, 4.5, 13.5, 31.5, 57.5];

    private static readonly double[] CellZeroReachWest = [-1, 2.5, 9.5, 23.5, 59.5];

    private static readonly int[] CellZeroFill = [166, 38, 26, 8, 0];

    private static readonly int[] CellZeroHeightBlocks = [102, 38, 13, 4, 0];

    private static readonly int[] CellZeroColorBlocks = [0, 0, 13, 4, 0];

    private static readonly int[] CellZeroGroundCoverBlocks = [64, 0, 0, 0, 0];

    // --terrain before, between and after the other options, with the cell each line names.
    private static readonly (string Line, int CellX, int CellY)[] TerrainPlacements =
    [
        ("Data --terrain -w W --x 0 --y 0", 0, 0),
        ("Data -w W --x 3 --y -2 --terrain", 3, -2),
        ("Data -w W --terrain --x -6 --y -6 --json", -6, -6),
        ("Data --x 1 --terrain --y 2 -w W -o out.json", 1, 2)
    ];

    // A value option left bare before (or after) --terrain: each must stay a parse error.
    private static readonly string[] BareValueOptions =
    [
        "Data -w W --x --terrain --y 0",
        "Data -w W --x 0 --y --terrain",
        "Data -w --terrain --x 0 --y 0",
        "Data -w W --x 0 --y 0 --output --terrain",
        "Data --terrain -w W --x --y 0",
        "Data -w W --x 0 --y 0 --terrain -o"
    ];

    /// <summary>
    ///     --terrain is a flag: it parses before, between and after the other options and never takes their values,
    ///     and a value option left bare before it stays a parse error ("--x --terrain" never reads --terrain as --x's
    ///     value nor leaves --x unset). --radius-cells is gone: it is an unknown token now. Near misses: an option
    ///     that swallows the next option token as its value (--x then reads null with no error); --radius-cells still
    ///     registered.
    /// </summary>
    [Fact]
    public void Options_TerrainParsesInAnyPositionAndNeverSwallowsAValue()
    {
        var lod = Assert.Single(WorldCommand.Create().Subcommands, item => item.Name == "lod");
        var terrain = Assert.IsType<Option<bool>>(Assert.Single(lod.Options, option => option.Name == "--terrain"));
        var x = Assert.IsType<Option<int?>>(Assert.Single(lod.Options, option => option.Name == "--x"));
        var y = Assert.IsType<Option<int?>>(Assert.Single(lod.Options, option => option.Name == "--y"));
        Assert.DoesNotContain(lod.Options, option => option.Name == "--radius-cells");

        foreach (var (line, cellX, cellY) in TerrainPlacements)
        {
            var parsed = lod.Parse(line);
            Assert.Empty(parsed.Errors);
            Assert.True(parsed.GetValue(terrain), line);
            Assert.Equal<int?>(cellX, parsed.GetValue(x));
            Assert.Equal<int?>(cellY, parsed.GetValue(y));
        }

        Assert.False(lod.Parse("Data -w W --x 0 --y 0").GetValue(terrain));
        foreach (var line in BareValueOptions)
        {
            Assert.True(lod.Parse(line).Errors.Count > 0, $"Missing option value parsed successfully: {line}");
        }

        var radius = lod.Parse("Data -w W --x 0 --y 0 --terrain --radius-cells 8").Errors;
        Assert.Contains(radius, error => error.Message.Contains("--radius-cells", StringComparison.Ordinal));
    }

    /// <summary>
    ///     --terrain at the center of cell (0, 0): schema bmt.world-lod/3, the /1 members unchanged and in their order
    ///     with <c>terrain</c> appended, no camera ("camera": "none" and the no-camera line), and every grid of the
    ///     class summary. Near misses: the /2 ring (schema /2, no <c>levels</c>); the floor snap (level 1 center 0,
    ///     not 8); a window of 1,025 texels (sample max 1,152 at level 0); level 4 with its column and row 63 (2,945 ->
    ///     3,072 patches, 16,384 in all, +x edge 260,096); a hole not subtracted (level 1 4,096); patches partly past
    ///     counted as wholly past or the reverse (level 1 0 / 2,800); ground cover or color left out of the full fill
    ///     (157, the height blocks alone, or 221 without color); the reader's count taken as the full fill.
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_Terrain_WritesTheGridsAsSchemaThree()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-terrain-");
        try
        {
            WriteDataFolder(directory.FullName, SyntheticOddFallout76Btd.Bytes);
            var token = TestContext.Current.CancellationToken;
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            var exit = await WorldLodCommand.ExecuteAsync(directory.FullName, World, 0, 0, true, null, stdout, stderr,
                token, terrain: true);
            Assert.Equal(0, exit);
            Assert.Empty(stderr.ToString());
            using var json = JsonDocument.Parse(stdout.ToString());
            var root = json.RootElement;
            Assert.Equal("bmt.world-lod/3", root.GetProperty("schema").GetString());
            Assert.Equal("bmt.world-lod/3", WorldLodCommand.TerrainSchema);
            Assert.Equal("bmt.world-lod/1", WorldLodCommand.Schema);

            var terrain = root.GetProperty("terrain");
            Assert.EndsWith(Path.Combine("Terrain", "W.btd"), terrain.GetProperty("btdPath").GetString(),
                StringComparison.Ordinal);
            Assert.Equal(1152, terrain.GetProperty("sampleResolutionX").GetInt32());
            Assert.Equal(1152, terrain.GetProperty("sampleResolutionY").GetInt32());
            Assert.Equal(-700f, terrain.GetProperty("minHeight").GetSingle());
            Assert.Equal(32_067.5f, terrain.GetProperty("maxHeight").GetSingle());
            Assert.Equal(0, terrain.GetProperty("cellX").GetInt32());
            Assert.Equal(0, terrain.GetProperty("cellY").GetInt32());
            Assert.Equal(2048d, terrain.GetProperty("cameraX").GetDouble());
            Assert.Equal(2048d, terrain.GetProperty("cameraY").GetDouble());
            Assert.Equal("none", terrain.GetProperty("camera").GetString());
            Assert.Equal("no camera applied: the view cut is not printed", terrain.GetProperty("viewCut").GetString());
            Assert.Equal(1024, terrain.GetProperty("level0Width").GetInt32());
            Assert.Equal(16_257, terrain.GetProperty("patchesDrawn").GetInt32());
            Assert.InRange(terrain.GetProperty("reach").GetDouble(), 373_623.90, 373_623.92);
            Assert.Equal(238, terrain.GetProperty("fullFillBlocks").GetInt32());
            Assert.Equal(157, terrain.GetProperty("heightBlocksRead").GetInt32());

            var levels = terrain.GetProperty("levels").EnumerateArray().ToArray();
            Assert.Equal(5, levels.Length);
            for (var level = 0; level < levels.Length; level++)
            {
                AssertCellZeroGrid(level, levels[level]);
            }

            // The same Data folder without --terrain: the literal /1, no terrain member, and the /3 document is
            // exactly /1's members in /1's order plus terrain.
            using var plain = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, World, 0, 0, true, null, plain,
                stderr, token));
            using var schemaOne = JsonDocument.Parse(plain.ToString());
            var one = schemaOne.RootElement;
            Assert.Equal("bmt.world-lod/1", one.GetProperty("schema").GetString());
            Assert.False(one.TryGetProperty("terrain", out _));
            var namesOne = one.EnumerateObject().Select(member => member.Name).ToArray();
            var namesThree = root.EnumerateObject().Select(member => member.Name).ToArray();
            Assert.Equal(namesOne.Append("terrain").ToArray(), namesThree);
            foreach (var name in new[] { "grid", "alignedBlocks", "orphans", "instanced", "selection" })
            {
                Assert.Equal(one.GetProperty(name).GetRawText(), root.GetProperty(name).GetRawText());
            }

            Assert.Empty(stderr.ToString());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     The text report with --terrain at the center of cell (0, 0): the header, the no-camera line, grid 0's,
    ///     grid 1's and grid 4's three lines and the total line, as worked in the class summary. Without --terrain
    ///     no terrain line appears. Near misses: the no-camera line missing (a view cut implied); level 4's drawn edges
    ///     from its window (+x 260,096); the reach past the file from the window rather than the drawn rectangle (level
    ///     4 east 59.5).
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_Terrain_PrintsTheGridsAsText()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-terrain-");
        try
        {
            WriteDataFolder(directory.FullName, SyntheticOddFallout76Btd.Bytes);
            var token = TestContext.Current.CancellationToken;
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, World, 0, 0, false, null, stdout,
                stderr, token, terrain: true));
            Assert.Empty(stderr.ToString());
            var lines = stdout.ToString().Split('\n');
            var header = Assert.Single(lines, line => line.StartsWith("Terrain grids ", StringComparison.Ordinal));
            Assert.EndsWith(
                "W.btd: Fallout 76's five grids, 1152 x 1152 file samples, heights -700 to 32067.5, camera at cell " +
                "(0, 0) center (2048, 2048)", header, StringComparison.Ordinal);
            Assert.Contains("  no camera applied: the view cut is not printed", lines);
            Assert.Contains(
                "  L0: center (4, 4) x 512, world (2048, 2048); window x [-3.5, 4.5) y [-3.5, 4.5) cells; " +
                "sample rect x [128, 1151] y [128, 1151]; texel origin (128, 128)", lines);
            Assert.Contains(
                "    drawn edges from the camera +x 16384, -x 16384, +y 16384, -y 16384; patches drawn 4096, wholly " +
                "past the file 0, partly 0", lines);
            Assert.Contains(
                "    reach past the file east 0, west -1, north 0, south -1 cells; blocks a full fill reads " +
                "166 (height and land texture 102, color 0, ground cover 64); height blocks read 102, failed 0", lines);
            Assert.Contains(
                "  L1: center (8, 8) x 512, world (4096, 4096); window x [-7, 9) y [-7, 9) cells; sample rect " +
                "x [-320, 1727] y [-320, 1727]; texel origin (-160, -160)", lines);
            Assert.Contains(
                "    drawn edges from the camera +x 34816, -x 30720, +y 34816, -y 30720; patches drawn 3072, wholly " +
                "past the file 2800, partly 0", lines);
            Assert.Contains(
                "  L4: center (0, 0) x 512, world (0, 0); window x [-64, 64) y [-64, 64) cells; sample rect " +
                "x [-7616, 8767] y [-7616, 8767]; texel origin (-476, -476)", lines);
            Assert.Contains(
                "    drawn edges from the camera +x 251904, -x 264192, +y 251904, -y 264192; patches drawn 2945, " +
                "wholly past the file 2945, partly 0", lines);
            Assert.Contains(
                "    reach past the file east 57.5, west 59.5, north 57.5, south 59.5 cells; blocks a full fill " +
                "reads 0 (height and land texture 0, color 0, ground cover 0); height blocks read 0, failed 0", lines);
            var total = Assert.Single(lines, line => line.StartsWith("  All grids: ", StringComparison.Ordinal));
            Assert.StartsWith("  All grids: 16257 patches drawn, farthest drawn corner 373623.9", total,
                StringComparison.Ordinal);
            Assert.EndsWith(", blocks a full fill reads 238, height blocks read 157", total, StringComparison.Ordinal);

            using var plain = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, World, 0, 0, false, null, plain,
                stderr, token));
            Assert.DoesNotContain(plain.ToString().Split('\n'),
                line => line.StartsWith("Terrain", StringComparison.Ordinal) ||
                        line.Contains("no camera applied", StringComparison.Ordinal) ||
                        line.StartsWith("  All grids:", StringComparison.Ordinal));
            Assert.Contains(plain.ToString().Split('\n'),
                line => line.StartsWith("Selection at cell (0, 0)", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     The center of cell (-30, 0), 26 cells west of the file: grids 0 to 2 lie wholly west of it, and grids 3 and
    ///     4 cross its edges, so patches PARTLY past the file appear (the camera at (0, 0) has none). By hand: x
    ///     -120,832 = -236 units; centers x -236 / -232 / -240 / -224 / -256 (y as at (0, 0): 4 / 8 / 16 / 32 / 0).
    ///     Grid 3: center sample x 16 x -224 + 576 = -3,008, patch p at -3,008 + 128 p: p = 23 is [-64, 64) (partly),
    ///     24 to 31 inside (the window ends at 1,088); y center 1,088: q = -9 [-64, 64) and q = 0 [1,088, 1,216)
    ///     partly, -8 to -1 inside. Its hole (grid 2's window x [-5,312, -1,216), y [-1,216, 2,880)) is x [-18, 13],
    ///     y [-18, 13], so every x in 23 to 31 is drawn: 9 x 10 = 90 not wholly past, 8 x 8 = 64 inside, 26 partly,
    ///     3,072 - 90 = 2,982 wholly past; east reach (1,088 - 1,152) / 128 = -0.5, west 7,104 / 128 = 55.5. Grid 4:
    ///     center sample x -3,520, hole x [-14, 17] and y [-14, 17]; x 13 and 18 cross the file's edges (-192 and
    ///     1,088), 14 to 17 inside, y -3 and 2 cross them, -2 to 1 inside; only x = 18 lies outside the hole: 6
    ///     drawn patches, all partly; 2,939 wholly past. Full fill: grid 3 only, x texels 0 to 135 and y 0 to 143 of
    ///     level 3: 2 x 2 = 4 height and 4 color = 8. Near misses: partly counted as inside or as wholly past (26 / 6
    ///     moved); the hole taken from the level's own center (grid 3's x 23 to 31 skipped).
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_Terrain_CountsPatchesPartlyPastTheFile()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-terrain-");
        try
        {
            WriteDataFolder(directory.FullName, SyntheticOddFallout76Btd.Bytes);
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, World, -30, 0, true, null, stdout,
                stderr, TestContext.Current.CancellationToken, terrain: true));
            Assert.Empty(stderr.ToString());
            using var json = JsonDocument.Parse(stdout.ToString());
            var terrain = json.RootElement.GetProperty("terrain");
            Assert.Equal(16_257, terrain.GetProperty("patchesDrawn").GetInt32());
            Assert.Equal(8, terrain.GetProperty("fullFillBlocks").GetInt32());
            Assert.Equal(4, terrain.GetProperty("heightBlocksRead").GetInt32());
            var levels = terrain.GetProperty("levels").EnumerateArray().ToArray();
            AssertCensus(levels[0], -236, 4, 4096, 4096, 0);
            AssertCensus(levels[1], -232, 8, 3072, 3072, 0);
            AssertCensus(levels[2], -240, 16, 3072, 3072, 0);
            AssertCensus(levels[3], -224, 32, 3072, 2982, 26);
            AssertCensus(levels[4], -256, 0, 2945, 2939, 6);
            var reach = levels[3].GetProperty("reachPastFileCells");
            Assert.Equal(-0.5, reach.GetProperty("east").GetDouble());
            Assert.Equal(55.5, reach.GetProperty("west").GetDouble());
            Assert.Equal(8, levels[3].GetProperty("fullFillBlocks").GetInt32());
            Assert.Equal(4, levels[3].GetProperty("colorBlocks").GetInt32());
            Assert.Equal(4, levels[3].GetProperty("heightBlocksRead").GetInt32());
            Assert.Equal(0, levels[0].GetProperty("fullFillBlocks").GetInt32());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     The refusals, each exit 1 with its message on standard error and nothing on standard output: --terrain
    ///     without --x and --y; no Terrain\W.btd (the same folder runs without --terrain); a Starfield-style
    ///     Terrain\W.btd (four zero corner cells, which <c>BtdFile</c> reads as Starfield's layout), with the design's
    ///     one line; and a terrain file with one block that fails to decode (level-1 block (1, 1), every compressed
    ///     byte 0xFF): grids 0 and 1 both read that block (grid 0's level-1 texels 64 to 575 and grid 1's 0 to 575 lie
    ///     in blocks 0 to 4), so the message names both levels with one failure each and the first failure's block, and
    ///     no grid is printed. Near misses: a tolerant command that prints the failed block's samples as ground at -700
    ///     and exits 0; a count over every level without naming them; a Starfield file read by the Fallout 76 layout.
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_Terrain_RefusesMissingInputStarfieldFilesAndFailedBlocks()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-terrain-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var odd = Directory.CreateDirectory(Path.Combine(directory.FullName, "odd")).FullName;
            WriteDataFolder(odd, SyntheticOddFallout76Btd.Bytes);
            await AssertRefusedAsync(odd, null, null, "--terrain needs --x and --y", token);

            var withoutTerrain = Directory.CreateDirectory(Path.Combine(directory.FullName, "without")).FullName;
            WriteDataFolder(withoutTerrain, null);
            await AssertRefusedAsync(withoutTerrain, 0, 0, "no terrain file", token);
            await AssertRunsWithoutTerrainAsync(withoutTerrain, token);

            var starfield = Directory.CreateDirectory(Path.Combine(directory.FullName, "starfield")).FullName;
            WriteDataFolder(starfield, StarfieldStyleHeaderOnlyBtd());
            await AssertRefusedAsync(starfield, 0, 0,
                Path.Combine("Terrain", "W.btd") +
                " is a Starfield-style terrain file; the terrain grids are read for Fallout 76 only", token);

            var corrupted = Directory.CreateDirectory(Path.Combine(directory.FullName, "corrupted")).FullName;
            WriteDataFolder(corrupted, WithCorruptedLevel1Block(1, 1));
            var message = await AssertRefusedAsync(corrupted, 0, 0,
                ": terrain blocks that fail to decode, grid level 0: 1 failed, grid level 1: 1 failed; " +
                "first: level 1 block (1, 1): ", token);
            Assert.Contains("; the grids are not printed", message, StringComparison.Ordinal);
            Assert.DoesNotContain("grid level 2", message, StringComparison.Ordinal);
            await AssertRunsWithoutTerrainAsync(corrupted, token);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Review CLI-1: given the install root (the Data folder's parent), the archives are found in Data through
    ///     BsaDiscovery's fall-through, and --terrain reads <c>Data\Terrain\W.btd</c> beside them, so the grids are the
    ///     ones of the class summary (16,257 patches, 238 blocks a full fill). The world spelled <c>w</c> finds the
    ///     <c>.lod</c> (ASCII case ignored) and the terrain file too, on a case-sensitive host through
    ///     <c>HostPath.TryResolveExisting</c>. Near miss: looking under the folder the user passed refuses with "no terrain
    ///     file &lt;root&gt;\Terrain\W.btd" after the census had already found the archives.
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_Terrain_ReadsTheTerrainBesideTheArchivesOfAnInstallRoot()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-terrain-");
        try
        {
            var data = Directory.CreateDirectory(Path.Combine(directory.FullName, "Data")).FullName;
            WriteDataFolder(data, SyntheticOddFallout76Btd.Bytes);
            var token = TestContext.Current.CancellationToken;
            foreach (var world in new[] { World, "w" })
            {
                using var stdout = new StringWriter(CultureInfo.InvariantCulture);
                using var stderr = new StringWriter(CultureInfo.InvariantCulture);
                var exit = await WorldLodCommand.ExecuteAsync(directory.FullName, world, 0, 0, true, null, stdout,
                    stderr, token, terrain: true);
                Assert.Equal(0, exit);
                Assert.Empty(stderr.ToString());
                using var json = JsonDocument.Parse(stdout.ToString());
                var terrain = json.RootElement.GetProperty("terrain");
                Assert.EndsWith(Path.Combine("Data", "Terrain", "W.btd"), terrain.GetProperty("btdPath").GetString(),
                    StringComparison.OrdinalIgnoreCase);
                Assert.Equal(16_257, terrain.GetProperty("patchesDrawn").GetInt32());
                Assert.Equal(238, terrain.GetProperty("fullFillBlocks").GetInt32());
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Runs --terrain, asserts exit 1, the message on standard error and nothing on standard output.</summary>
    /// <returns>Standard error.</returns>
    private static async Task<string> AssertRefusedAsync(string directory, int? cellX, int? cellY, string message,
        CancellationToken token)
    {
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await WorldLodCommand.ExecuteAsync(directory, World, cellX, cellY, true, null, stdout, stderr, token,
            terrain: true);
        Assert.Equal(1, exit);
        Assert.Contains(message, stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(stdout.ToString());
        return stderr.ToString();
    }

    /// <summary>The same folder without --terrain: exit 0 and a /1 document (the census is unaffected).</summary>
    private static async Task AssertRunsWithoutTerrainAsync(string directory, CancellationToken token)
    {
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory, World, 0, 0, true, null, stdout, stderr, token));
        Assert.Empty(stderr.ToString());
        using var json = JsonDocument.Parse(stdout.ToString());
        Assert.Equal("bmt.world-lod/1", json.RootElement.GetProperty("schema").GetString());
    }

    /// <summary>Every member of one grid at the center of cell (0, 0) against the class summary's tables.</summary>
    private static void AssertCellZeroGrid(int level, JsonElement grid)
    {
        Assert.Equal(level, grid.GetProperty("level").GetInt32());
        Assert.Equal(CellZeroCenters[level], grid.GetProperty("centerX").GetInt32());
        Assert.Equal(CellZeroCenters[level], grid.GetProperty("centerY").GetInt32());
        Assert.Equal(CellZeroCenterWorlds[level], grid.GetProperty("centerWorldX").GetInt32());
        Assert.Equal(CellZeroCenterWorlds[level], grid.GetProperty("centerWorldY").GetInt32());
        var cells = grid.GetProperty("windowCells");
        Assert.Equal(CellZeroWindowStartCells[level], cells.GetProperty("startX").GetDouble());
        Assert.Equal(CellZeroWindowEndCells[level], cells.GetProperty("endX").GetDouble());
        Assert.Equal(CellZeroWindowStartCells[level], cells.GetProperty("startY").GetDouble());
        Assert.Equal(CellZeroWindowEndCells[level], cells.GetProperty("endY").GetDouble());
        var rect = grid.GetProperty("sampleRect");
        Assert.Equal(CellZeroSampleMin[level], rect.GetProperty("minX").GetInt32());
        Assert.Equal(CellZeroSampleMax[level], rect.GetProperty("maxX").GetInt32());
        Assert.Equal(CellZeroSampleMin[level], rect.GetProperty("minY").GetInt32());
        Assert.Equal(CellZeroSampleMax[level], rect.GetProperty("maxY").GetInt32());
        Assert.Equal(CellZeroTexelOrigins[level], grid.GetProperty("texelOriginX").GetInt32());
        Assert.Equal(CellZeroTexelOrigins[level], grid.GetProperty("texelOriginY").GetInt32());
        var edges = grid.GetProperty("drawnEdges");
        Assert.Equal(CellZeroEdgesPlus[level], edges.GetProperty("plusX").GetDouble());
        Assert.Equal(CellZeroEdgesMinus[level], edges.GetProperty("minusX").GetDouble());
        Assert.Equal(CellZeroEdgesPlus[level], edges.GetProperty("plusY").GetDouble());
        Assert.Equal(CellZeroEdgesMinus[level], edges.GetProperty("minusY").GetDouble());
        Assert.Equal(CellZeroDrawn[level], grid.GetProperty("patchesDrawn").GetInt32());
        Assert.Equal(CellZeroWhollyPast[level], grid.GetProperty("whollyPastFile").GetInt32());
        Assert.Equal(0, grid.GetProperty("partlyPastFile").GetInt32());
        var reach = grid.GetProperty("reachPastFileCells");
        Assert.Equal(CellZeroReachEast[level], reach.GetProperty("east").GetDouble());
        Assert.Equal(CellZeroReachWest[level], reach.GetProperty("west").GetDouble());
        Assert.Equal(CellZeroReachEast[level], reach.GetProperty("north").GetDouble());
        Assert.Equal(CellZeroReachWest[level], reach.GetProperty("south").GetDouble());
        Assert.Equal(CellZeroFill[level], grid.GetProperty("fullFillBlocks").GetInt32());
        Assert.Equal(CellZeroHeightBlocks[level], grid.GetProperty("heightBlocks").GetInt32());
        Assert.Equal(CellZeroColorBlocks[level], grid.GetProperty("colorBlocks").GetInt32());
        Assert.Equal(CellZeroGroundCoverBlocks[level], grid.GetProperty("groundCoverBlocks").GetInt32());
        Assert.Equal(CellZeroHeightBlocks[level], grid.GetProperty("heightBlocksRead").GetInt32());
        Assert.Equal(0, grid.GetProperty("failedBlocks").GetInt32());
    }

    /// <summary>One grid's centers and patch census.</summary>
    private static void AssertCensus(JsonElement grid, int centerX, int centerY, int drawn, int whollyPast,
        int partly)
    {
        Assert.Equal(centerX, grid.GetProperty("centerX").GetInt32());
        Assert.Equal(centerY, grid.GetProperty("centerY").GetInt32());
        Assert.Equal(drawn, grid.GetProperty("patchesDrawn").GetInt32());
        Assert.Equal(whollyPast, grid.GetProperty("whollyPastFile").GetInt32());
        Assert.Equal(partly, grid.GetProperty("partlyPastFile").GetInt32());
    }

    /// <summary>
    ///     A header-only Starfield-style BTD (Read-3P, as <c>BtdFile</c>'s constructor reads it): "BTDB", version 6, heights
    ///     -700 to 1,000, resolution 128 x 128 and the four corner cells (0, 0, 0, 0), which mark a Starfield file, so the
    ///     reader derives one cell (0, 0) from the resolution; no land textures. The Starfield layout reads nothing past
    ///     the land texture count at byte 40; the rest stays zero.
    /// </summary>
    private static byte[] StarfieldStyleHeaderOnlyBtd()
    {
        var bytes = new byte[44 + 8 + 32 + 4];
        "BTDB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 6);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), -700f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 1000f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 128);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 128);
        return bytes;
    }

    /// <summary>
    ///     A copy of the odd fixture with every compressed byte of level-1 block (<paramref name="blockX" />,
    ///     <paramref name="blockY" />) set to 0xFF: a zlib header that fails its check (as BtdLevelWindowTests builds
    ///     it). The entry must point at a zlib stream (first byte 0x78), or the table offset is wrong.
    /// </summary>
    private static byte[] WithCorruptedLevel1Block(int blockX, int blockY)
    {
        var bytes = (byte[])SyntheticOddFallout76Btd.Bytes.Clone();
        var entry = Level1TableOffset + (((blockY * Level1BlocksPerSide) + blockX) << 3);
        var offset = BlockDataOffset + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry));
        var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 4));
        Assert.True(size > 2, "the table entry names a compressed block");
        Assert.Equal(0x78, bytes[offset]);
        bytes.AsSpan(offset, size).Fill(0xFF);
        return bytes;
    }

    /// <summary>
    ///     A Data folder: one GNRL BA2 with <c>lodsettings\w.lod</c> (-32, -32, 64, 4, 32) and the merged block
    ///     <c>w.4.0.0.bto</c>, and, when given, <c>Terrain\W.btd</c> holding <paramref name="terrain" />.
    /// </summary>
    private static void WriteDataFolder(string directory, byte[]? terrain)
    {
        ObjectLodTestFixtures.WriteGeneralArchive(Path.Combine(directory, "SeventySix - LodTest.ba2"),
        [
            (@"lodsettings\w.lod", ObjectLodTestFixtures.Lod(-32, -32, 64, 4, 32)),
            (@"meshes\terrain\w\objects\w.4.0.0.bto", ObjectLodTestFixtures.MergedBto())
        ]);
        if (terrain is not null)
        {
            var folder = Directory.CreateDirectory(Path.Combine(directory, "Terrain")).FullName;
            File.WriteAllBytes(Path.Combine(folder, "W.btd"), terrain);
        }
    }
}
