using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Parsers;

/// <summary>
///     Retail masters under the WRLD PNAM bit 0 (PU_LAND) rule and TESObjectLAND::Attach3D's cull (see
///     <see cref="PnamParentLandInheritanceTests" />). Every count is measured from the plugin bytes by
///     TestOutput/pnam-parent-terrain-20261022/receipts/scripts/pu_land_census.py (cells, own LANDs) and
///     cull_census.py (quadrants), and equals the independent round 3 census
///     (TestOutput/pnam-terrain-review-20261022/round3/verify-cull): cells are a worldspace's gridded exterior cells,
///     the persistent container excluded; "own" is a cell whose own LAND has heights; heights compare as BMT holds
///     them (the VHGT offset float's bits and the 1,089 deltas). A master loads with identity FormIDs, so the parent's
///     objects are shared, not cloned.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class PnamParentLandRetailTests
{
    private const uint RootWorldFormId = 0x0000003C; // Wasteland (Fallout 3), Tamriel (Skyrim)
    private const uint WastelandNvFormId = 0x000DA726;

    /// <summary>
    ///     (world, cells, own LANDs set aside, own heights equal to Wasteland's, cells hidden whole, cells partly
    ///     hidden, cells drawn whole), by FormID. The near miss "the cull ignores references" hides 0 of the 205.
    /// </summary>
    private static readonly ChildWorldCounts[] Fallout3Children =
    [
        new(0x00000A74, 16, 11, 0, 8, 0, 8), // MegatonWorld, PNAM 0xFFC5
        new(0x0001E37F, 143, 85, 0, 130, 0, 13), // GNRroofWorld, 0x0007
        new(0x0002F222, 12, 2, 0, 1, 0, 11), // ParadiseFalls, 0x003D
        new(0x000A0C2B, 34, 0, 0, 27, 0, 7) // Oasis, 0x0005: no LAND of its own anywhere
    ];

    /// <summary>
    ///     As <see cref="Fallout3Children" />, against Tamriel: 191 hidden whole (178 with no reference, 13 with all
    ///     four XCLC hide bits), 5 partly, 154 drawn.
    /// </summary>
    private static readonly ChildWorldCounts[] SkyrimChildren =
    [
        new(0x0001691D, 57, 2, 0, 41, 0, 16), // WindhelmWorld
        new(0x00016BB4, 29, 12, 3, 14, 0, 15), // RiftenWorld
        new(0x0001A26F, 113, 7, 4, 48, 5, 60), // WhiterunWorld: 106 LAND-less cells
        new(0x00037EDF, 62, 20, 1, 41, 0, 21), // SolitudeWorld
        new(0x00046033, 48, 0, 0, 22, 0, 26), // WhiterunDragonsreachWorld
        new(0x000C350D, 12, 0, 0, 9, 0, 3), // KatariahWorld
        new(0x000D45F0, 29, 1, 0, 16, 0, 13) // WindhelmPitWorldspace
    ];

    /// <summary>
    ///     Skyrim worlds other than the seven children with hidden land: only XCLC bits and WRLD DATA 0x10 hide it
    ///     there. MarkarthWorld hides 4 cells whole and 4 in part, LabyrinthianMazeWorld (DATA 0x53) all 16.
    /// </summary>
    private static readonly (uint World, int AllHidden, int PartlyHidden)[] SkyrimHiddenOutsideChildren =
    [
        (0x00016D71, 4, 4), // MarkarthWorld
        (0x00104217, 16, 0) // LabyrinthianMazeWorld
    ];

    /// <summary>The partly hidden Skyrim cells and their XCLC byte 8 (bit 0 SW, 1 SE, 2 NW, 3 NE).</summary>
    private static readonly (uint Cell, byte Hidden)[] SkyrimPartlyHidden =
    [
        (0x0001A272, 0x5), (0x0001A276, 0xD), (0x0001A277, 0x4), (0x0001A278, 0xC), (0x0001A27B, 0x3), // Whiterun
        (0x00020EE5, 0xD), (0x00020EE8, 0xE), (0x00020EEE, 0x1), (0x0005B3D9, 0xC) // MarkarthWorld
    ];

    [Fact]
    public async Task Fallout3ChildrenWithUseLandDataHoldWastelandsLandAndHideWhatTheEngineCulls()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(path is null, "Installed Fallout3.esm is unavailable");
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var worlds = result.Records.Worldspaces;

        Assert.Equal(Fallout3Children, UseLandDataChildren(worlds).Select(world => Measure(worlds, world)).ToArray());
        // Near-miss control from the same cells: a cull that ignored the reference list would hide only the cells
        // whose four XCLC bits are set, 0 of the 205, not 166.
        Assert.Equal(0, CellsWithEveryHideBit(worlds));
        // No Fallout 3 cell outside the four children has a hidden quadrant: 0 XCLC hide bits anywhere (near miss:
        // culling every LAND with no references, which would hide 35,050 of Wasteland's 38,463 cells).
        Assert.Empty(HiddenOutsideChildren(worlds));
        Assert.Equal(0, PersistentOnlyCells(worlds));
    }

    [Fact]
    public async Task SkyrimChildrenWithUseLandDataHoldTamrielsLandAndHideWhatTheEngineCulls()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(path is null, "Installed PC Skyrim.esm is unavailable");
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var worlds = result.Records.Worldspaces;

        Assert.Equal(SkyrimChildren, UseLandDataChildren(worlds).Select(world => Measure(worlds, world)).ToArray());
        // Near-miss control: a cull that ignored the reference list would hide only the 15 child cells whose four
        // XCLC bits are set, not 191.
        Assert.Equal(15, CellsWithEveryHideBit(worlds));

        // 45 cells hold no reference of their own, only the world's persistent references keyed to them; 42 of them
        // are drawn, the other 3 hidden by their XCLC bits (near miss: counting own children only, which hides
        // 233 cells, not 191).
        Assert.Equal(45, PersistentOnlyCells(worlds));

        Assert.Equal(SkyrimHiddenOutsideChildren, HiddenOutsideChildren(worlds));
        var hiddenByCell = worlds.SelectMany(static world => world.Cells)
            .Where(static cell => cell.HiddenLandQuadrants is not (0 or LandQuadrants.All))
            .Select(static cell => (Cell: cell.FormId, Hidden: cell.HiddenLandQuadrants))
            .OrderBy(static pair => pair.Cell)
            .ToArray();
        Assert.Equal(SkyrimPartlyHidden, hiddenByCell);
    }

    [Fact]
    public async Task NewVegasChildrenNeverDrawTheirParentsLand()
    {
        // Every New Vegas child stores PNAM 0x0004 (no bit 0), so its 736 LAND-less cells whose WastelandNV tile has
        // heights stay LAND-less (near miss: the TES4-era WNAM rule, which fills them; FreesideWorld 212, GamorrahWorld
        // 110, GreenhouseWorld01 15, FreesideNorthWorld 125, FreesideFortWorld 246, BoulderCityWorld 28). Its one
        // XCLC hide bit hides the north-west quadrant of TheStripWorldNew (4,2).
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(path is null, "Installed FalloutNV.esm is unavailable");
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var worlds = result.Records.Worldspaces;

        Assert.Empty(UseLandDataChildren(worlds));
        Assert.DoesNotContain(result.Records.Cells,
            static cell => cell.OwnLandHeightmap is not null || cell.OwnLandVisualData is not null);

        var parentByGrid = HeightsByGrid(Assert.Single(worlds, static world => world.FormId == WastelandNvFormId));
        var landlessOverParentLand = worlds
            .Where(static world => world.ParentWorldspaceFormId == WastelandNvFormId)
            .SelectMany(static world => world.Cells)
            .Count(cell => IsGridCell(cell) && cell.Heightmap is null && parentByGrid.ContainsKey(Grid(cell)));
        Assert.Equal(736, landlessOverParentLand);

        var hidden = Assert.Single(worlds.SelectMany(static world => world.Cells),
            static cell => cell.HiddenLandQuadrants != 0);
        Assert.Equal((4, 2, (byte)0x4), (hidden.GridX.GetValueOrDefault(), hidden.GridY.GetValueOrDefault(),
            hidden.HiddenLandQuadrants));
    }

    private static List<WorldspaceRecord> UseLandDataChildren(List<WorldspaceRecord> worlds)
    {
        return worlds
            .Where(static world => world.ParentWorldspaceFormId is not null && ((world.ParentUseFlags ?? 0) & 1) != 0)
            .OrderBy(static world => world.FormId)
            .ToList();
    }

    /// <summary>Gridded cells of the PNAM bit 0 children whose XCLC byte 8 sets all four hide bits.</summary>
    private static int CellsWithEveryHideBit(List<WorldspaceRecord> worlds)
    {
        return UseLandDataChildren(worlds).SelectMany(static world => world.Cells)
            .Count(static cell => IsGridCell(cell) && (cell.LandHideFlags.GetValueOrDefault() & 0x0F) == 0x0F);
    }

    /// <summary>
    ///     Asserts every gridded exterior cell of <paramref name="child" /> holds the root worldspace's same-grid
    ///     heights and visual data (the same objects: the engine loads them, culled or not) and returns its counts.
    /// </summary>
    private static ChildWorldCounts Measure(List<WorldspaceRecord> worlds, WorldspaceRecord child)
    {
        Assert.Equal(RootWorldFormId, child.ParentWorldspaceFormId);
        var rootByGrid = HeightsByGrid(Assert.Single(worlds, static world => world.FormId == RootWorldFormId));
        var cells = child.Cells.Where(IsGridCell).ToList();
        foreach (var cell in cells)
        {
            Assert.True(rootByGrid.TryGetValue(Grid(cell), out var parentCell),
                $"0x{cell.FormId:X8} has no parent cell with heights at its grid");
            Assert.Same(parentCell.Heightmap, cell.Heightmap);
            Assert.Same(parentCell.LandVisualData, cell.LandVisualData);
        }

        var own = cells.Where(static cell => cell.OwnLandHeightmap is not null).ToList();
        return new ChildWorldCounts(child.FormId, cells.Count, own.Count,
            own.Count(static cell => SameHeights(cell.OwnLandHeightmap, cell.Heightmap)),
            cells.Count(static cell => cell.HiddenLandQuadrants == LandQuadrants.All),
            cells.Count(static cell => cell.HiddenLandQuadrants is not (0 or LandQuadrants.All)),
            cells.Count(static cell => cell.HiddenLandQuadrants == 0));
    }

    /// <summary>(world, cells hidden whole, cells partly hidden) for every world but the PNAM bit 0 children.</summary>
    private static (uint World, int AllHidden, int PartlyHidden)[] HiddenOutsideChildren(List<WorldspaceRecord> worlds)
    {
        var children = UseLandDataChildren(worlds).Select(static world => world.FormId).ToHashSet();
        return worlds
            .Where(world => !children.Contains(world.FormId))
            .Select(static world => (World: world.FormId,
                AllHidden: world.Cells.Count(static cell =>
                    IsGridCell(cell) && cell.HiddenLandQuadrants == LandQuadrants.All),
                PartlyHidden: world.Cells.Count(static cell =>
                    IsGridCell(cell) && cell.HiddenLandQuadrants is not (0 or LandQuadrants.All))))
            .Where(static counts => counts.AllHidden + counts.PartlyHidden > 0)
            .OrderBy(static counts => counts.World)
            .ToArray();
    }

    /// <summary>
    ///     Cells of the PNAM bit 0 children whose every reference is one of the world's persistent references (BMT's
    ///     redistribution moved it in from the persistent cell and names that container).
    /// </summary>
    private static int PersistentOnlyCells(List<WorldspaceRecord> worlds)
    {
        var count = 0;
        foreach (var child in UseLandDataChildren(worlds))
        {
            var persistentCells = child.Cells.Where(static cell => cell.IsPersistentCell)
                .Select(static cell => cell.FormId).ToHashSet();
            count += child.Cells.Count(cell => IsGridCell(cell) && cell.PlacedObjects.Count > 0 &&
                cell.PlacedObjects.TrueForAll(reference =>
                    reference.OriginCellFormId is { } origin && persistentCells.Contains(origin)));
        }

        return count;
    }

    private static Dictionary<(int, int), CellRecord> HeightsByGrid(WorldspaceRecord world)
    {
        var byGrid = new Dictionary<(int, int), CellRecord>();
        foreach (var cell in world.Cells.Where(static cell => IsGridCell(cell) && cell.Heightmap is not null))
        {
            byGrid.TryAdd(Grid(cell), cell);
        }

        return byGrid;
    }

    private static bool IsGridCell(CellRecord cell)
    {
        return !cell.IsInterior && !cell.IsPersistentCell && cell.GridX.HasValue && cell.GridY.HasValue;
    }

    private static (int, int) Grid(CellRecord cell)
    {
        return (cell.GridX.GetValueOrDefault(), cell.GridY.GetValueOrDefault());
    }

    private static bool SameHeights(LandHeightmap? expected, LandHeightmap? actual)
    {
        return expected is not null && actual is not null &&
               BitConverter.SingleToInt32Bits(expected.HeightOffset) ==
               BitConverter.SingleToInt32Bits(actual.HeightOffset) &&
               expected.HeightDeltas.AsSpan().SequenceEqual(actual.HeightDeltas);
    }

    private sealed record ChildWorldCounts(
        uint World,
        int Cells,
        int OwnSetAside,
        int OwnEqualToParent,
        int AllHidden,
        int PartlyHidden,
        int Drawn);
}
