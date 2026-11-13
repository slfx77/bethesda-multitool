using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     Fallout 76 terrain LOD on the installed <c>Data\Terrain\Appalachia.btd</c> (FO76-TERRLOD revision 2a, section 5,
///     Bucket B). No plugin is opened: every BTD cell is taken as having a full-resolution cell, as the design's scripts
///     and <c>world lod --terrain</c> take it. Every asserted figure is one the design's measurement files hold:
///     <c>design/pins.txt</c> (the header and the three pinned patches' keys), <c>design/rings2.txt</c> (the ring at five
///     cameras and the variants at (0, 0)), <c>design/band2.txt</c> (the first drawn patch of each level, the textures a
///     patch names at (15, 11)), FO76-BTD-ORIGIN <c>design/d2_repin.txt</c> (the three patches' heights and textures and
///     the textures a patch names at (0, 0), under the game's cell origin res/2 + 128c; d2_repin.py run with the old
///     origin, <c>d2_repin_control_D0.txt</c>, reproduces the earlier pins.txt and band2.txt values exactly), and the
///     revision 2a draws with the corner runs (<c>design/cornerfix.txt</c>: 227 at (0, 0)). Figures those
///     files do not hold (node visits, which S1's root window changes; the variants' draws, which rings2 counts without
///     the corner runs; GPU bytes; projected slot counts) are printed, not asserted. The rule is Fallout 4 1.10.155's
///     terrain split (Read-FO4, Inferred for Fallout 76) with the block-size map log2(L) - 1 (Inferred, Open O-1); the
///     counts are Measured by the design's scripts. The data folder is FALLOUT76_DATA_DIR, else the Steam install.
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class TerrainLodRetailTests
{
    private const string World = "Appalachia";
    private const float CellSize = 4096f;

    /// <summary>The <c>.lod</c> grid the design's scripts take (FO76-OBJLOD DESIGN.md R1, Read); checked against the archive.</summary>
    private static readonly ObjectLodSettings AppalachiaGrid = new(-190, -221, 512, 4, 32);

    /// <summary>
    ///     pins.txt's header: version 6, cells -100 to 100, 43 land textures (first FormID 0x11987, last 0x11983), 39
    ///     ground covers, heights -700 to 38,209.996 (float32 38,209.99609375). The archive's <c>.lod</c> is the grid the
    ///     other tests take. Near miss: NCellsX (201) read as the max cell.
    /// </summary>
    [Fact]
    public void Header_MatchesThePins()
    {
        var data = DataFolder();
        var path = BtdPath(data);
        Span<byte> head = stackalloc byte[8];
        using (var stream = File.OpenRead(path))
        {
            stream.ReadExactly(head);
        }

        Assert.Equal(6u, BinaryPrimitives.ReadUInt32LittleEndian(head[4..]));
        using var btd = new BtdFile(path);
        Assert.False(btd.IsStarfield);
        Assert.Equal(new TerrainLodExtent(-100, -100, 100, 100), TerrainLodExtent.FromBtd(btd));
        Assert.Equal(201, btd.NCellsX);
        Assert.Equal(43, btd.LandTextureCount);
        Assert.Equal(0x11987u, btd.GetLandTexture(0));
        Assert.Equal(0x11983u, btd.GetLandTexture(42));
        Assert.Equal(39, btd.GroundCoverCount);
        Assert.Equal(-700f, btd.MinHeight);
        Assert.Equal(38_209.99609375f, btd.MaxHeight);
        Assert.Equal(-2_748f, TerrainLodRingPlan.FoldFloor(btd));

        var archives = BsaDiscovery.DiscoverInDirectory(data).MeshesBsaPaths;
        using var index = ObjectLodArchiveIndex.Open(archives, World, out var absence,
            TestContext.Current.CancellationToken);
        Assert.True(index is not null, absence);
        Assert.Equal(AppalachiaGrid, index.Settings);
    }

    /// <summary>
    ///     rings2.txt at R = 16 cells, Max 161,232: selected nodes by level, drawn patches by level and those that only
    ///     touch the cut (M3), ring and folded cells by level and in all, full-resolution cells, vertices, triangles of
    ///     every drawn cell, reach (rounded there: within 1), and the revision 2a draws with the corner runs
    ///     (cornerfix.txt). No level-1 patch is drawn at R = 16. Near misses: revision 1's ring-only rule loses the
    ///     cut-only patches at (30, -30) and (15, 11); revision 2's draws without the corner runs are 225 / 207 / 217 /
    ///     122 / 217.
    /// </summary>
    [Theory]
    [InlineData(0, 0, new[] { 16, 12, 12, 8 }, new[] { 15, 48, 32 }, new[] { 0, 0, 0 }, new[] { 94, 2913, 8192 },
        new[] { 146, 159, 0 }, 11_199, 305, 1_089, 1_580_895, 3_112_960, 227, 304_994)]
    [InlineData(-40, 20, new[] { 16, 12, 8, 6 }, new[] { 22, 32, 24 }, new[] { 0, 0, 0 }, new[] { 218, 1779, 6130 },
        new[] { 134, 269, 14 }, 8_127, 417, 1_089, 1_297_998, 2_555_904, 209, 301_564)]
    [InlineData(30, -30, new[] { 16, 12, 12, 8 }, new[] { 15, 48, 32 }, new[] { 7, 0, 0 }, new[] { 96, 2911, 8192 },
        new[] { 144, 161, 0 }, 11_199, 305, 1_089, 1_580_895, 3_112_960, 218, 306_858)]
    [InlineData(-100, 100, new[] { 6, 7, 5, 4 }, new[] { 14, 16, 12 }, new[] { 0, 0, 0 }, new[] { 107, 896, 2304 },
        new[] { 93, 0, 0 }, 3_307, 93, 289, 698_922, 1_163_264, 124, 316_016)]
    [InlineData(15, 11, new[] { 16, 12, 12, 5 }, new[] { 22, 48, 20 }, new[] { 0, 3, 0 }, new[] { 274, 2733, 5120 },
        new[] { 78, 339, 0 }, 8_127, 417, 1_089, 1_497_690, 2_949_120, 219, 307_350)]
    public void Ring_MatchesTheMeasuredCounts(int cellX, int cellY, int[] nodesL4ToL32, int[] patchesL8ToL32,
        int[] cutOnlyL8ToL32, int[] ringCellsL8ToL32, int[] foldedCellsL8ToL32, int ringCells, int foldedCells,
        int fullResolutionCells, int vertices, int triangles, int draws, int reach)
    {
        using var btd = new BtdFile(BtdPath(DataFolder()));
        var (selection, plan) = Plan(btd, cellX, cellY, 16, ObjectLodDistanceSettings.Default);
        int[] nodeLevels = [4, 8, 16, 32];
        Assert.Equal(nodesL4ToL32, nodeLevels.Select(selection.CountAt).ToArray());
        Assert.Equal(0, plan.PatchCountAt(1));
        int[] btdLevels = [2, 3, 4];
        Assert.Equal(patchesL8ToL32, btdLevels.Select(plan.PatchCountAt).ToArray());
        Assert.Equal(cutOnlyL8ToL32, btdLevels.Select(level => plan.Patches.Count(patch =>
            patch.Key.BtdLevel == level && patch.RingCellCount == 0 && patch.TouchesCut)).ToArray());
        Assert.Equal(ringCellsL8ToL32, btdLevels.Select(level => plan.Patches
            .Where(patch => patch.Key.BtdLevel == level).Sum(patch => patch.RingCellCount)).ToArray());
        Assert.Equal(foldedCellsL8ToL32, btdLevels.Select(level => plan.Patches
            .Where(patch => patch.Key.BtdLevel == level).Sum(patch => patch.CoveredCellCount)).ToArray());
        Assert.Equal(ringCells, plan.RingCells);
        Assert.Equal(foldedCells, plan.FoldedCells);
        Assert.Equal(fullResolutionCells, plan.FullResolutionCells);
        Assert.Equal((long)vertices, plan.Vertices);
        Assert.Equal((long)triangles, plan.Triangles);
        Assert.Equal(draws, plan.CountRuns(plan.IsCovered));
        Assert.InRange(plan.Reach, reach - 1f, reach + 1f);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"({cellX}, {cellY}): node visits {selection.NodeVisits} (not pinned), reach {plan.Reach:R}, fold corners {plan.FoldCornerSw} {plan.FoldCornerNe}"));
    }

    /// <summary>
    ///     rings2.txt's variants at (0, 0): R = 8 and 32 cells, and the load distance 131,072 and 100,000; and the one-cell
    ///     move to (1, 0), which keeps {15, 48, 32}. Patches by node level L4 to L32, vertices, triangles, reach (within
    ///     1). The variants' draws in rings2.txt omit the corner runs, so they are printed only.
    /// </summary>
    [Theory]
    [InlineData(0, 8, 161_232f, new[] { 22, 48, 48, 32 }, 2_496_150, 4_915_200, 304_994)]
    [InlineData(0, 32, 161_232f, new[] { 0, 0, 15, 32 }, 782_127, 1_540_096, 304_994)]
    [InlineData(0, 16, 131_072f, new[] { 0, 15, 48, 16 }, 1_314_639, 2_588_672, 292_413)]
    [InlineData(0, 16, 100_000f, new[] { 0, 15, 44, 0 }, 981_819, 1_933_312, 188_616)]
    [InlineData(1, 16, 161_232f, new[] { 0, 15, 48, 32 }, null, null, null)]
    public void Ring_MatchesTheMeasuredVariants(int cellX, int radiusCells, float maximumDistance,
        int[] patchesL4ToL32, int? vertices, int? triangles, int? reach)
    {
        using var btd = new BtdFile(BtdPath(DataFolder()));
        var distances = ObjectLodDistanceSettings.Default with { MaximumDistance = maximumDistance };
        var (_, plan) = Plan(btd, cellX, 0, radiusCells, distances);
        int[] btdLevels = [1, 2, 3, 4];
        Assert.Equal(patchesL4ToL32, btdLevels.Select(plan.PatchCountAt).ToArray());
        if (vertices is { } expectedVertices)
        {
            Assert.Equal((long)expectedVertices, plan.Vertices);
        }

        if (triangles is { } expectedTriangles)
        {
            Assert.Equal((long)expectedTriangles, plan.Triangles);
        }

        if (reach is { } expectedReach)
        {
            Assert.InRange(plan.Reach, expectedReach - 1f, expectedReach + 1f);
        }

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"({cellX}, 0) R {radiusCells} Max {maximumDistance:R}: draws with the corner runs {plan.CountRuns(plan.IsCovered)} (not pinned), reach {plan.Reach:R}"));
    }

    /// <summary>
    ///     Near miss of the rule itself (rings2.txt, "object thresholds"): splitting by fBlockLevel0..2 (the object split,
    ///     <see cref="ObjectLodSelection.ShouldSplit" />, m = 1) instead of the terrain split selects 18 L16 nodes at
    ///     (-40, 20) and draws {22, 72, 12} patches; the terrain rule selects 8 and draws {22, 32, 24}.
    /// </summary>
    [Fact]
    public void Ring_ObjectThresholdsWouldSelectOtherNodes()
    {
        using var btd = new BtdFile(BtdPath(DataFolder()));
        var extent = TerrainLodExtent.FromBtd(btd);
        var camera = Camera(-40, 20);
        var distances = ObjectLodDistanceSettings.Default;
        var objectRule = new TerrainLodSelectionResult(SelectByObjectThresholds(extent, camera, distances), 0);
        int[] nodeLevels = [4, 8, 16, 32];
        int[] objectNodes = [16, 12, 18, 3];
        Assert.Equal(objectNodes, nodeLevels.Select(objectRule.CountAt).ToArray());
        var objectPlan = TerrainLodRingPlan.Build(objectRule, extent, camera, 16 * CellSize, static (_, _) => true,
            CellSize);
        int[] btdLevels = [2, 3, 4];
        int[] objectPatches = [22, 72, 12];
        Assert.Equal(objectPatches, btdLevels.Select(objectPlan.PatchCountAt).ToArray());

        var (terrainRule, terrainPlan) = Plan(btd, -40, 20, 16, distances);
        Assert.Equal(8, terrainRule.CountAt(16));
        int[] terrainPatches = [22, 32, 24];
        Assert.Equal(terrainPatches, btdLevels.Select(terrainPlan.PatchCountAt).ToArray());
    }

    /// <summary>
    ///     pins.txt's three patches, each the first drawn patch of its level at (0, 0) (band2.txt), built by
    ///     <see cref="TerrainLodPatchBuilder" /> on its own <see cref="BtdFile" />: the raw 129 x 129 lattice before the
    ///     edge snap (sum, min, max, corners SW, SE, NW, NE at indices 0, 128, 128 x 129, 129 x 129 - 1) and the land
    ///     textures it names (the pins.py rule). The values are FO76-BTD-ORIGIN <c>design/d2_repin.txt</c>: pins.py's rule
    ///     with the game's cell origin res/2 + 128c (64 samples past 128 (c - CellMin) on Appalachia); d2_repin.py run with
    ///     the old origin (<c>d2_repin_control_D0.txt</c>) reproduces pins.txt's earlier values exactly. Level 4 names 18,
    ///     so its blend keeps the 16 heaviest (the projected slot count is printed). Near misses: the cell's own last
    ///     sample as the 129th row (corners and sum move), H1's level map (another key is first), the old cell origin
    ///     (pins.txt's earlier values: level 2 sum 300,765,078 and 11 textures).
    /// </summary>
    [Theory]
    [InlineData(2, -14, 15, 298_479_939L, 11_470, 25_509, 15_105, 24_430, 11_889, 15_875, 9)]
    [InlineData(3, -30, -29, 526_260_079L, 22_356, 38_468, 34_420, 32_572, 29_980, 29_966, 15)]
    [InlineData(4, -62, -29, 152_769_075L, 0, 23_183, 17_547, 12_131, 11_050, 4_507, 18)]
    public void Patch_MatchesThePins(int btdLevel, int swCellX, int swCellY, long sum, int min, int max, int southWest,
        int southEast, int northWest, int northEast, int textures)
    {
        var path = BtdPath(DataFolder());
        var key = new TerrainLodPatchKey(btdLevel, swCellX, swCellY);
        using (var planned = new BtdFile(path))
        {
            var (_, plan) = Plan(planned, 0, 0, 16, ObjectLodDistanceSettings.Default);
            Assert.Equal(key, plan.Patches.First(candidate => candidate.Key.BtdLevel == btdLevel).Key);
        }

        using var btd = new BtdFile(path);
        var patch = TerrainLodPatchBuilder.Build(btd, key, CellSize, TestContext.Current.CancellationToken);
        var raw = patch.RawHeights;
        Assert.Equal(TerrainLodPatchKey.GridSize * TerrainLodPatchKey.GridSize, raw.Length);
        Assert.Equal(sum, raw.Sum(value => (long)value));
        Assert.Equal(min, (int)raw.Min());
        Assert.Equal(max, (int)raw.Max());
        Assert.Equal(southWest, (int)raw[0]);
        Assert.Equal(southEast, (int)raw[128]);
        Assert.Equal(northWest, (int)raw[128 * 129]);
        Assert.Equal(northEast, (int)raw[129 * 129 - 1]);
        Assert.Equal(textures, patch.NamedTextureCount);
        Assert.NotNull(patch.TextureSet);
        Assert.InRange(patch.TextureSet.ActiveSlotCount, 1, 16);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{key}: projected slots {patch.TextureSet.ActiveSlotCount}, weight quads {patch.BlendQuadCount}, GPU bytes {patch.GpuBytes} (not pinned)"));
    }

    /// <summary>
    ///     The command line's own reader (<c>world lod --terrain</c>, <see cref="WorldLodCommand.TerrainRing" />) at
    ///     (0, 0) and (15, 11), R = 16: the counts of rings2.txt again (patches, ring cells, the corner-run draws), and per
    ///     level the textures a drawn patch names (max, the median as band2.py takes it, sorted[n / 2], and the patches
    ///     over 16): at (0, 0) from FO76-BTD-ORIGIN <c>design/d2_repin.txt</c> (band2.py's rule with the game's cell origin
    ///     res/2 + 128c; d2_repin.py run with the old origin, <c>d2_repin_control_D0.txt</c>, reproduces band2.txt's
    ///     earlier {13, 22, 26}, {10, 15, 20}, {0, 16, 22} exactly), at (15, 11) band2.txt's, which the origin does not
    ///     change. Builds every drawn patch (95 and 90). Near misses: counting the projected slots (ActiveSlotCount, at
    ///     most 16) gives no patch over 16; the old cell origin gives band2.txt's earlier figures at (0, 0).
    /// </summary>
    [Theory]
    [InlineData(0, 0, 95, 11_199, 227, new[] { 13, 22, 27 }, new[] { 10, 15, 19 }, new[] { 0, 14, 22 })]
    [InlineData(15, 11, 90, 8_127, 219, new[] { 17, 22, 25 }, new[] { 11, 15, 17 }, new[] { 1, 14, 10 })]
    public void CommandLineRing_MatchesTheBandTextures(int cellX, int cellY, int patches, int ringCells, int draws,
        int[] texturesMaxL8ToL32, int[] texturesMedianL8ToL32, int[] overSixteenL8ToL32)
    {
        var data = DataFolder();
        var ring = WorldLodCommand.TerrainRing.Read(BtdPath(data), AppalachiaGrid, cellX, cellY,
            WorldLodCommand.CellCenter(cellX, cellY), 16, TestContext.Current.CancellationToken);
        Assert.Equal(patches, ring.Plan.Patches.Count);
        Assert.Equal(patches, ring.NamedTextures.Count);
        Assert.Equal(ringCells, ring.Plan.RingCells);
        Assert.Equal(draws, ring.Draws);
        Assert.Equal(new Vector2((cellX + 0.5f) * CellSize, (cellY + 0.5f) * CellSize), ring.Camera);
        int[] btdLevels = [2, 3, 4];
        Assert.Equal(texturesMaxL8ToL32, btdLevels.Select(level => ring.TexturesMax(level) ?? -1).ToArray());
        Assert.Equal(texturesMedianL8ToL32, btdLevels.Select(level => ring.TexturesMedian(level) ?? -1).ToArray());
        Assert.Equal(overSixteenL8ToL32, btdLevels.Select(ring.PatchesOverSixteen).ToArray());
    }

    private static (TerrainLodSelectionResult Selection, TerrainLodRingPlan Plan) Plan(BtdFile btd, int cellX,
        int cellY, int radiusCells, ObjectLodDistanceSettings distances)
    {
        var extent = TerrainLodExtent.FromBtd(btd);
        var camera = Camera(cellX, cellY);
        var selection = TerrainLodSelection.Select(AppalachiaGrid, extent, camera, distances, CellSize);
        var plan = TerrainLodRingPlan.Build(selection, extent, camera, radiusCells * CellSize, static (_, _) => true,
            CellSize);
        return (selection, plan);
    }

    /// <summary>The camera at a cell's center, as rings2.py's px and the command line place it.</summary>
    private static Vector2 Camera(int cellX, int cellY)
    {
        return new Vector2((cellX + 0.5f) * CellSize, (cellY + 0.5f) * CellSize);
    }

    /// <summary>
    ///     rings2.py's "objects" rule: the terrain walk (every root, load test, extent clause) with the object split of
    ///     fBlockLevel0..2 (<see cref="ObjectLodSelection.ShouldSplit" />, m = 1) in place of the terrain split. A test
    ///     helper for the near miss only.
    /// </summary>
    private static List<ObjectLodBlockKey> SelectByObjectThresholds(TerrainLodExtent extent, Vector2 camera,
        ObjectLodDistanceSettings distances)
    {
        var selected = new List<ObjectLodBlockKey>();
        var roots = AppalachiaGrid.RootsPerSide;
        for (var i = 0; i < roots; i++)
        {
            for (var j = 0; j < roots; j++)
            {
                VisitByObjectThresholds(new ObjectLodBlockKey(AppalachiaGrid.MaxLevel,
                    AppalachiaGrid.SwX + i * AppalachiaGrid.MaxLevel, AppalachiaGrid.SwY + j * AppalachiaGrid.MaxLevel),
                    extent, camera, distances, selected);
            }
        }

        return selected;
    }

    private static void VisitByObjectThresholds(ObjectLodBlockKey node, TerrainLodExtent extent, Vector2 camera,
        ObjectLodDistanceSettings distances, List<ObjectLodBlockKey> selected)
    {
        var range = ObjectLodSelection.RangeSquared(node, camera, CellSize);
        if (!ObjectLodSelection.ShouldLoad(range, distances))
        {
            return;
        }

        if (node.Level > AppalachiaGrid.MinLevel &&
            ObjectLodSelection.ShouldSplit(node.Level, AppalachiaGrid.MinLevel, range, distances, 1f))
        {
            foreach (var child in node.ChildKeys())
            {
                VisitByObjectThresholds(child, extent, camera, distances, selected);
            }

            return;
        }

        if (extent.Intersects(node))
        {
            selected.Add(node);
        }
    }

    private static string DataFolder()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = Environment.GetEnvironmentVariable("FALLOUT76_DATA_DIR") ??
                   RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipUnless(data is not null && Directory.Exists(data), RealAssetPaths.SkipMessage("Fallout 76 Data folder"));
        return data;
    }

    private static string BtdPath(string data)
    {
        var path = BtdTerrainInjector.LooseBtdPath(data, World);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(@"Fallout 76 Data\Terrain\Appalachia.btd"));
        return path;
    }
}
