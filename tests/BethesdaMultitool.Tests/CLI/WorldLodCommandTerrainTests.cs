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
///     <c>world lod --terrain</c> (FO76-TERRLOD 4.10, revision 2a R2-S2) over a temporary Data folder: one hand-built GNRL
///     BA2 holding the <c>.lod</c> (-32, -32, 64, 4, 32) of world W and one merged L4 block (the index needs an aligned
///     block; the census reads none above L4), plus <c>Terrain\W.btd</c> written from
///     <see cref="SyntheticFallout76Btd" /> (cells -8 to 7 on both axes, 18 land textures).
///     <para>
///         The ring pinned below, camera cell (-6, -6) at its center (-22,528, -22,528), --radius-cells 4 (R 16,384),
///         worked by hand (and recomputed once by an independent scratch script from the fixture's definition):
///         <list type="bullet">
///             <item>
///                 Selection (T1): the four L32 roots split (gaps 0 or 22,528 a side: at most 31,860 against the L32
///                 split 69,511); L16 splits within 34,755.7, so the four L16 nodes at (-16 or 0, -16 or 0) split (gaps
///                 0 and 22,528) and the other twelve (an axis gap of 43,008 or 88,064) stay unsplit and miss the BTD; L8
///                 splits within 17,377.9, so the four L8 at (-16 or -8, -16 or -8) split (gaps 10,240 or 0), and of the
///                 kept L8 only (-8, 0), (0, -8) and (0, 0) (gaps 22,528, or 22,528 on both axes: 31,860) meet the BTD;
///                 the L4 children of L8 (-8, -8) are selected. {4: 4, 8: 3}; visits 4 + 16 + 16 + 16 = 52.
///             </item>
///             <item>
///                 Admitted (T3): cells -10 to -2 on both axes (cell -2 at 14,336, -1 at 18,432; -10 at 14,336), in the
///                 BTD -8 to -2: 49 cells, all full resolution. Fold corners (-8, -8) and (-2, -2).
///             </item>
///             <item>
///                 Patches: level 1 (2 cells): 16 under the four L4 nodes; the nine whose cells all lie in -8 to -3 hold
///                 no ring cell and touch no ring cell (cell -9 is outside the BTD), so 7 are drawn: three at y -2 (cells
///                 C C R R: 2 runs), three at x -2 (C R C R: 4 runs), (-2, -2) (the NE corner cell, then R R R: 2 runs);
///                 ring 15, folded 13, 20 draws. Level 2 (4 cells): the 12 patches of the three L8 nodes, every cell a
///                 ring cell, 192 cells, one run each. Total 19 patches, 207 ring cells (256 - 49), 13 folded, 32 draws,
///                 triangles 7 x 4 x 8,192 + 12 x 16 x 2,048 = 622,592, vertices 19 x 16,641 = 316,179, reach to the
///                 corner (8, 8): 55,296 x sqrt 2 = 78,200.35.
///             </item>
///             <item>
///                 Textures a patch names (the rule of the design's band.py: bases, and layers with a nonzero alpha; the
///                 129th row and column read the next cell's sample 0): level 1 [1, 1, 1, 1, 1, 2, 2] ((-2, -8): base 0
///                 and the north row's base 1; (-2, -2): base 1 and texture 2, the SW quadrant of cell (0, 0)): median 1,
///                 max 2. Level 2 [1 x 7, 3, 4, 5, 9, 17]: (0, 0) holds the seventeen region's 16 (textures 2 to 17)
///                 plus base 1 from its 129th row and column, 17, over 16; (0, -4) base 1 plus the eight SW and SE
///                 quadrant textures of row 0 (2, 3, 6, 7, 10, 11, 14, 15), 9; (0, -8) bases 0 and 1 plus the alpha
///                 region's 2, 3 and 4 from its 129th column, 5. Median (element 6 of 12) 1, max 17, one over 16.
///             </item>
///         </list>
///     </para>
/// </summary>
public sealed class WorldLodCommandTerrainTests
{
    private const string World = "W";

    /// <summary>
    ///     The two options parse before and after the others; --radius-cells takes exactly one value, so a bare
    ///     --radius-cells followed by another option (or at the end) is a parse error, never a silent default. Near miss:
    ///     an optional value (ZeroOrOne, or a nullable int left at its default arity were it ZeroOrOne) parses the bare
    ///     token as "not given" and the command would apply 16.
    /// </summary>
    [Fact]
    public void Options_ParseInAnyPositionAndRefuseABareRadius()
    {
        var lod = Assert.Single(WorldCommand.Create().Subcommands, item => item.Name == "lod");
        var terrain = Assert.IsType<Option<bool>>(Assert.Single(lod.Options, option => option.Name == "--terrain"));
        var radius = Assert.IsType<Option<int?>>(Assert.Single(lod.Options, option => option.Name == "--radius-cells"));
        Assert.Equal(1, radius.Arity.MinimumNumberOfValues);
        Assert.Equal(1, radius.Arity.MaximumNumberOfValues);
        Assert.False(radius.Required);

        string[] terrainOnly =
        [
            "Data --terrain -w W --x 0 --y 0",
            "Data -w W --x 0 --y 0 --terrain",
            "Data -w W --terrain --x -6 --y -6 --json"
        ];
        foreach (var line in terrainOnly)
        {
            var parsed = lod.Parse(line);
            Assert.Empty(parsed.Errors);
            Assert.True(parsed.GetValue(terrain), line);
            Assert.Null(parsed.GetValue(radius));
        }

        var after = lod.Parse("Data -w W --x 0 --y 0 --terrain --radius-cells 8 --json");
        Assert.Empty(after.Errors);
        Assert.True(after.GetValue(terrain));
        Assert.Equal(8, after.GetValue(radius));
        var before = lod.Parse("Data --radius-cells 195 -w W --terrain --x 0 --y 0");
        Assert.Empty(before.Errors);
        Assert.Equal(195, before.GetValue(radius));

        Assert.False(lod.Parse("Data -w W --x 0 --y 0").GetValue(terrain));
        string[] bare =
        [
            "Data -w W --x 0 --y 0 --radius-cells --terrain",
            "Data -w W --radius-cells --json --terrain --x 0 --y 0",
            "Data -w W --x 0 --y 0 --terrain --radius-cells"
        ];
        foreach (var line in bare)
        {
            var errors = lod.Parse(line).Errors;
            Assert.NotEmpty(errors);
            Assert.Contains(errors, error => error.Message.Contains("--radius-cells", StringComparison.Ordinal));
        }
    }

    /// <summary>
    ///     --terrain at camera cell (-6, -6), --radius-cells 4: schema bmt.world-lod/2, the /1 members unchanged and in
    ///     their order with <c>terrain</c> appended, and the ring of the class summary. Near misses: the object thresholds
    ///     (fBlockLevel0..2) in place of the terrain split keep L16 (0, 0) unsplit (31,860 against L1 27,876), {4: 4, 8: 2,
    ///     16: 1}; the camera at the cell corner (-24,576) admits cells -10 to -3 (in the BTD -8 to -3: 36 cells, not 49);
    ///     ignoring --radius-cells (16: every BTD cell admitted) draws nothing; counting the projected slots
    ///     (ActiveSlotCount) instead of the named textures caps level 2 at 16 with none over 16.
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_Terrain_WritesTheRingAsSchemaTwo()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-terrain-");
        try
        {
            WriteDataFolder(directory.FullName, 32, withTerrain: true);
            var token = TestContext.Current.CancellationToken;
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            var exit = await WorldLodCommand.ExecuteAsync(directory.FullName, World, -6, -6, true, null, stdout, stderr,
                token, terrain: true, radiusCells: 4);
            Assert.Equal(0, exit);
            Assert.Empty(stderr.ToString());
            using var json = JsonDocument.Parse(stdout.ToString());
            var root = json.RootElement;
            Assert.Equal("bmt.world-lod/2", root.GetProperty("schema").GetString());
            Assert.Equal("bmt.world-lod/2", WorldLodCommand.TerrainSchema);
            Assert.Equal("bmt.world-lod/1", WorldLodCommand.Schema);

            var terrain = root.GetProperty("terrain");
            Assert.EndsWith(Path.Combine("Terrain", "W.btd"), terrain.GetProperty("btdPath").GetString(),
                StringComparison.Ordinal);
            Assert.Equal(-8, terrain.GetProperty("cellMinX").GetInt32());
            Assert.Equal(-8, terrain.GetProperty("cellMinY").GetInt32());
            Assert.Equal(7, terrain.GetProperty("cellMaxX").GetInt32());
            Assert.Equal(7, terrain.GetProperty("cellMaxY").GetInt32());
            Assert.Equal(4, terrain.GetProperty("coarsestLevel").GetInt32());
            Assert.Equal(-700f, terrain.GetProperty("minHeight").GetSingle());
            Assert.Equal(32_067.5f, terrain.GetProperty("maxHeight").GetSingle());
            Assert.Equal(18, terrain.GetProperty("landTextures").GetInt32());
            Assert.Equal(0, terrain.GetProperty("groundCovers").GetInt32());
            Assert.Equal(-6, terrain.GetProperty("cellX").GetInt32());
            Assert.Equal(-6, terrain.GetProperty("cellY").GetInt32());
            Assert.Equal(-22_528f, terrain.GetProperty("cameraX").GetSingle());
            Assert.Equal(-22_528f, terrain.GetProperty("cameraY").GetSingle());
            Assert.Equal(4, terrain.GetProperty("radiusCells").GetInt32());
            Assert.Equal(16_384f, terrain.GetProperty("renderDistance").GetSingle());
            Assert.Equal(161_232f, terrain.GetProperty("maximumDistance").GetSingle());
            Assert.Equal(0.75f, terrain.GetProperty("splitDistanceMultiplier").GetSingle());
            Assert.Contains("no plugin is opened", terrain.GetProperty("fullResolution").GetString(),
                StringComparison.Ordinal);

            Assert.Equal(52, terrain.GetProperty("nodeVisits").GetInt32());
            Assert.Equal(7, terrain.GetProperty("selectedNodes").GetInt32());
            Assert.Equal(49, terrain.GetProperty("fullResolutionCells").GetInt32());
            Assert.Equal(207, terrain.GetProperty("ringCells").GetInt32());
            Assert.Equal(13, terrain.GetProperty("foldedCells").GetInt32());
            Assert.Equal(19, terrain.GetProperty("patches").GetInt32());
            Assert.Equal(316_179L, terrain.GetProperty("vertices").GetInt64());
            Assert.Equal(622_592L, terrain.GetProperty("triangles").GetInt64());
            Assert.Equal(32, terrain.GetProperty("draws").GetInt32());
            Assert.InRange(terrain.GetProperty("reach").GetSingle(), 78_200.34f, 78_200.36f);

            var byLevel = terrain.GetProperty("byLevel");
            string[] levels = ["4", "8", "16", "32"];
            Assert.Equal(levels, byLevel.EnumerateObject().Select(level => level.Name).ToArray());
            AssertLevel(byLevel.GetProperty("4"), 1, 64, 4, 7, 15, 13, 1, 2, 0);
            AssertLevel(byLevel.GetProperty("8"), 2, 128, 3, 12, 192, 0, 1, 17, 1);
            AssertLevel(byLevel.GetProperty("16"), 3, 256, 0, 0, 0, 0, null, null, 0);
            AssertLevel(byLevel.GetProperty("32"), 4, 512, 0, 0, 0, 0, null, null, 0);

            // The same Data folder without --terrain: the literal /1 (WorldLodCommand.Schema would pass either way), no
            // terrain member, and the /2 document is exactly /1's members in /1's order plus terrain.
            using var plain = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, World, -6, -6, true, null, plain,
                stderr, token));
            using var schemaOne = JsonDocument.Parse(plain.ToString());
            var one = schemaOne.RootElement;
            Assert.Equal("bmt.world-lod/1", one.GetProperty("schema").GetString());
            Assert.False(one.TryGetProperty("terrain", out _));
            var namesOne = one.EnumerateObject().Select(member => member.Name).ToArray();
            var namesTwo = root.EnumerateObject().Select(member => member.Name).ToArray();
            Assert.Equal(namesOne.Append("terrain").ToArray(), namesTwo);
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
    ///     The text report with --terrain: the header, the camera line, the full-resolution statement and one line a node
    ///     level, pinned as worked by hand in the class summary; a level that draws no patch prints no texture figures.
    ///     Without --terrain no terrain line appears.
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_Terrain_PrintsTheRingAsText()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-terrain-");
        try
        {
            WriteDataFolder(directory.FullName, 32, withTerrain: true);
            var token = TestContext.Current.CancellationToken;
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, World, -6, -6, false, null, stdout,
                stderr, token, terrain: true, radiusCells: 4));
            Assert.Empty(stderr.ToString());
            var lines = stdout.ToString().Split('\n');
            var header = Assert.Single(lines, line => line.StartsWith("Terrain ", StringComparison.Ordinal) &&
                                                      !line.StartsWith("Terrain ring", StringComparison.Ordinal));
            Assert.EndsWith(
                "W.btd: cells (-8, -8) to (7, 7), levels 0 to 4, heights -700 to 32067.5, 18 land textures, 0 ground covers",
                header, StringComparison.Ordinal);
            var camera = Assert.Single(lines, line => line.StartsWith("Terrain ring", StringComparison.Ordinal));
            Assert.StartsWith(
                "Terrain ring at cell (-6, -6) center (-22528, -22528), R = 4 cells (16384 units), load distance 161232, split multiplier 0.75, ",
                camera, StringComparison.Ordinal);
            Assert.EndsWith(": 7 nodes, 52 nodes visited", camera, StringComparison.Ordinal);
            Assert.Contains(
                "  Full resolution: every BTD cell in the admitted square is taken as present, no plugin is opened: 49 cells",
                lines);
            Assert.Contains(
                "  L4: 4 nodes, 7 patches (BTD level 1, spacing 64), ring cells 15, folded cells 13, textures a patch median 1, max 2, over 16 0",
                lines);
            Assert.Contains(
                "  L8: 3 nodes, 12 patches (BTD level 2, spacing 128), ring cells 192, folded cells 0, textures a patch median 1, max 17, over 16 1",
                lines);
            Assert.Contains("  L16: 0 nodes, 0 patches (BTD level 3, spacing 256)", lines);
            Assert.Contains("  L32: 0 nodes, 0 patches (BTD level 4, spacing 512)", lines);
            Assert.Single(lines, line => line.StartsWith(
                "  Ring: 19 patches, ring cells 207, folded cells 13, vertices 316179, triangles 622592, draws 32, reach ",
                StringComparison.Ordinal));

            using var plain = new StringWriter(CultureInfo.InvariantCulture);
            Assert.Equal(0, await WorldLodCommand.ExecuteAsync(directory.FullName, World, -6, -6, false, null, plain,
                stderr, token));
            Assert.DoesNotContain(plain.ToString().Split('\n'),
                line => line.StartsWith("Terrain", StringComparison.Ordinal) ||
                        line.StartsWith("  Full resolution", StringComparison.Ordinal) ||
                        line.StartsWith("  Ring:", StringComparison.Ordinal));
            Assert.Contains(plain.ToString().Split('\n'),
                line => line.StartsWith("Selection at cell (-6, -6)", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     The refusals, each exit 1 with a message on standard error and nothing on standard output: --radius-cells 3
    ///     and 196 (the range is 4 to 195; near miss: an off-by-one bound accepts one of them), --radius-cells without
    ///     --terrain (near miss: silently ignored), --terrain without --x and --y, --terrain without Terrain\W.btd (the
    ///     same folder runs without --terrain), a .lod grid whose root level L64 the block-size map T2 cannot draw, and
    ///     (review T2) a Starfield-style Terrain\W.btd (T9: four zero corner cells, which <c>BtdFile</c> reads as
    ///     Starfield's layout, Read-3P). The two bounds themselves are accepted: 195 admits every BTD cell, so nothing is
    ///     drawn.
    /// </summary>
    [Fact]
    public async Task Cli_WorldLod_Terrain_RefusesHalfGivenAndOutOfRangeInput()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-lod-terrain-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var withTerrain = Directory.CreateDirectory(Path.Combine(directory.FullName, "with")).FullName;
            WriteDataFolder(withTerrain, 32, withTerrain: true);
            await AssertRefusedAsync(withTerrain, -6, -6, true, 3, "--radius-cells takes 4 to 195 cells", token);
            await AssertRefusedAsync(withTerrain, -6, -6, true, 196, "not 196", token);
            await AssertRefusedAsync(withTerrain, -6, -6, false, 8, "--radius-cells needs --terrain", token);
            await AssertRefusedAsync(withTerrain, null, null, true, null, "--terrain needs --x and --y", token);
            await AssertRefusedAsync(withTerrain, null, null, true, 8, "--terrain needs --x and --y", token);

            using (var widest = new StringWriter(CultureInfo.InvariantCulture))
            using (var errors = new StringWriter(CultureInfo.InvariantCulture))
            {
                Assert.Equal(0, await WorldLodCommand.ExecuteAsync(withTerrain, World, -6, -6, true, null, widest,
                    errors, token, terrain: true, radiusCells: 195));
                Assert.Empty(errors.ToString());
                using var json = JsonDocument.Parse(widest.ToString());
                var terrain = json.RootElement.GetProperty("terrain");
                Assert.Equal(195, terrain.GetProperty("radiusCells").GetInt32());
                Assert.Equal(256, terrain.GetProperty("fullResolutionCells").GetInt32());
                Assert.Equal(0, terrain.GetProperty("patches").GetInt32());
            }

            var withoutTerrain = Directory.CreateDirectory(Path.Combine(directory.FullName, "without")).FullName;
            WriteDataFolder(withoutTerrain, 32, withTerrain: false);
            await AssertRefusedAsync(withoutTerrain, -6, -6, true, null, "no terrain file", token);
            using (var plain = new StringWriter(CultureInfo.InvariantCulture))
            using (var errors = new StringWriter(CultureInfo.InvariantCulture))
            {
                Assert.Equal(0, await WorldLodCommand.ExecuteAsync(withoutTerrain, World, -6, -6, true, null, plain,
                    errors, token));
                Assert.Empty(errors.ToString());
            }

            var sixtyFour = Directory.CreateDirectory(Path.Combine(directory.FullName, "l64")).FullName;
            WriteDataFolder(sixtyFour, 64, withTerrain: true);
            await AssertRefusedAsync(sixtyFour, -6, -6, true, null, "block-size map T2", token);

            // Review T2: a Starfield-style terrain file (T9) is refused before anything is written.
            var starfield = Directory.CreateDirectory(Path.Combine(directory.FullName, "starfield")).FullName;
            WriteDataFolder(starfield, 32, withTerrain: false);
            var starfieldTerrain = Directory.CreateDirectory(Path.Combine(starfield, "Terrain")).FullName;
            File.WriteAllBytes(Path.Combine(starfieldTerrain, "W.btd"), StarfieldStyleHeaderOnlyBtd());
            await AssertRefusedAsync(starfield, -6, -6, true, null, "Starfield-style", token);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Review CLI-1: given the install root (the Data folder's parent), the archives are found in Data through
    ///     BsaDiscovery's fall-through, and --terrain reads <c>Data\Terrain\W.btd</c> beside them, so the ring is the one
    ///     of the class summary (19 patches, 49 full-resolution cells, 32 draws). The world spelled <c>w</c> finds the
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
            WriteDataFolder(data, 32, withTerrain: true);
            var token = TestContext.Current.CancellationToken;
            foreach (var world in new[] { World, "w" })
            {
                using var stdout = new StringWriter(CultureInfo.InvariantCulture);
                using var stderr = new StringWriter(CultureInfo.InvariantCulture);
                var exit = await WorldLodCommand.ExecuteAsync(directory.FullName, world, -6, -6, true, null, stdout,
                    stderr, token, terrain: true, radiusCells: 4);
                Assert.Equal(0, exit);
                Assert.Empty(stderr.ToString());
                using var json = JsonDocument.Parse(stdout.ToString());
                var terrain = json.RootElement.GetProperty("terrain");
                Assert.EndsWith(Path.Combine("Data", "Terrain", "W.btd"), terrain.GetProperty("btdPath").GetString(),
                    StringComparison.OrdinalIgnoreCase);
                Assert.Equal(19, terrain.GetProperty("patches").GetInt32());
                Assert.Equal(49, terrain.GetProperty("fullResolutionCells").GetInt32());
                Assert.Equal(32, terrain.GetProperty("draws").GetInt32());
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task AssertRefusedAsync(string directory, int? cellX, int? cellY, bool terrain,
        int? radiusCells, string message, CancellationToken token)
    {
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await WorldLodCommand.ExecuteAsync(directory, World, cellX, cellY, true, null, stdout, stderr, token,
            terrain, radiusCells);
        Assert.Equal(1, exit);
        Assert.Contains(message, stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(stdout.ToString());
    }

    private static void AssertLevel(JsonElement level, int btdLevel, int spacing, int nodes, int patches,
        int ringCells, int foldedCells, int? median, int? max, int over16)
    {
        Assert.Equal(btdLevel, level.GetProperty("btdLevel").GetInt32());
        Assert.Equal(spacing, level.GetProperty("spacing").GetInt32());
        Assert.Equal(nodes, level.GetProperty("selectedNodes").GetInt32());
        Assert.Equal(patches, level.GetProperty("patches").GetInt32());
        Assert.Equal(ringCells, level.GetProperty("ringCells").GetInt32());
        Assert.Equal(foldedCells, level.GetProperty("foldedCells").GetInt32());
        AssertNumberOrNull(median, level.GetProperty("texturesMedian"));
        AssertNumberOrNull(max, level.GetProperty("texturesMax"));
        Assert.Equal(over16, level.GetProperty("patchesOver16").GetInt32());
    }

    private static void AssertNumberOrNull(int? expected, JsonElement value)
    {
        if (expected is { } number)
        {
            Assert.Equal(number, value.GetInt32());
        }
        else
        {
            Assert.Equal(JsonValueKind.Null, value.ValueKind);
        }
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
    ///     A Data folder: one GNRL BA2 with <c>lodsettings\w.lod</c> (-32, -32, 64, 4, <paramref name="maxLevel" />) and
    ///     the merged block <c>w.4.0.0.bto</c>, and, when asked, <c>Terrain\W.btd</c> from the synthetic fixture.
    /// </summary>
    private static void WriteDataFolder(string directory, int maxLevel, bool withTerrain)
    {
        ObjectLodTestFixtures.WriteGeneralArchive(Path.Combine(directory, "SeventySix - LodTest.ba2"),
        [
            (@"lodsettings\w.lod", ObjectLodTestFixtures.Lod(-32, -32, 64, 4, maxLevel)),
            (@"meshes\terrain\w\objects\w.4.0.0.bto", ObjectLodTestFixtures.MergedBto())
        ]);
        if (withTerrain)
        {
            var folder = Directory.CreateDirectory(Path.Combine(directory, "Terrain")).FullName;
            File.WriteAllBytes(Path.Combine(folder, "W.btd"), SyntheticFallout76Btd.Bytes);
        }
    }
}
