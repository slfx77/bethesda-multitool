using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Steam Morrowind.esm, Tribunal.esm and Bloodmoon.esm merged, against Bethesda's own merge of the three, the
///     GOTY Xbox master. Every expected value was measured over the stored bytes by MW-MERGED-CELLS's reader on
///     November 30, 2026 (TestOutput/matrix-plan-20261116/MW-MERGED-CELLS/tools/measure_cells.py and its .out.txt).
///     Before the fold, each plugin's cells were kept apart: 1,595 exterior cells, 1,340 interiors, 2,935 cells, 100
///     location markers (look 109, D1). The masters are loaded through the cache and merged in their release order,
///     Morrowind, Tribunal, Bloodmoon (source i stamped i), the order every value was measured in; a missing one skips.
///     The order of the Data Files resolver follows the files' times and is not this test's subject
///     (Tes3RecordsRetailTests.TheMergedDataFilesLoadMorrowindTribunalBloodmoon pins it).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3CellMergeRetailTests
{
    private static readonly string[] SteamOrder = ["Morrowind.esm", "Tribunal.esm", "Bloodmoon.esm"];

    /// <summary>
    ///     The merged load holds 1,559 exterior cells in its one world, 1,328 interiors and 2,887 cells: the GOTY
    ///     master's counts, and the same grids and interior names (A, B, C). Every reference stays: 357,692 with a NAME
    ///     over the three files, Seyda Neen's [-2,-9] keeping Morrowind's 316 under Tribunal's empty copy, Khuul's
    ///     [-9,17] Morrowind's 271 and Bloodmoon's one, "Dagoth Ur, Facility Cavern" 237 + 1 + 1 (I; the GOTY master
    ///     holds 238 there: its teleport_enabler once where each expansion adds one, D). 95 location markers (E).
    ///     Near misses: the FormID-only merge (1,595, 1,340, 2,935, 100 markers, two Seyda Neen cells of 316 and 0);
    ///     an exterior keyed by its NAME (1,528 exterior cells).
    /// </summary>
    [Fact]
    public async Task TheMergedSteamMastersHoldTheGotyMastersCells()
    {
        var root = RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind GOTY Xbox build"));
        var sources = await SteamMastersAsync();
        var cancellationToken = TestContext.Current.CancellationToken;

        var merged = new SemanticSourceSet(sources).BuildMergedRecords();
        var goty = await RealAssetEsmCache.LoadAsync(Path.Combine(root, "Data Files", "Morrowind.esm"),
            cancellationToken);

        Assert.NotNull(merged);
        var world = Assert.Single(merged.Worldspaces);
        Assert.Equal(WorldspaceRecord.Tes3SyntheticExteriorFormId, world.FormId);
        Assert.Equal(1_559, world.Cells.Count);
        Assert.Equal(1_328, merged.Cells.Count(cell => cell.IsInterior));
        Assert.Equal(2_887, merged.Cells.Count);
        Assert.Equal(1_559, Assert.Single(merged.RelinkWorldspaceCells().Worldspaces).Cells.Count);

        Assert.Equal(Grids(goty.Records.Cells), Grids(merged.Cells));
        Assert.Equal(InteriorNames(goty.Records.Cells), InteriorNames(merged.Cells));

        Assert.Equal(357_692, merged.Cells.Sum(cell => cell.PlacedObjects.Count));
        Assert.Equal(316, Assert.Single(merged.Cells, cell => cell is { GridX: -2, GridY: -9 }).PlacedObjects.Count);
        Assert.Equal(272, Assert.Single(merged.Cells, cell => cell is { GridX: -9, GridY: 17 }).PlacedObjects.Count);
        Assert.Equal(239, Assert.Single(merged.Cells, cell => cell.IsInterior &&
            string.Equals(cell.FullName, "Dagoth Ur, Facility Cavern", StringComparison.OrdinalIgnoreCase))
            .PlacedObjects.Count);
        Assert.Equal(95, merged.MapMarkers.Count);
    }

    /// <summary>
    ///     Explore &gt; Maps merges the Load Order (Tribunal stamped 1 over Bloodmoon stamped 2, as
    ///     LoadOrder.BuildMergedRecordsFrom stamps entry i as i + 1) over the opened Morrowind.esm, the Records and
    ///     Dialogue tabs under it, and a Data Files folder merges the three one by one: all three hold the same cells,
    ///     each under the same FormID with the same name, region and reference count, so the 2D list, the 3D view and
    ///     the Records tree agree. Near miss: the merge's position deciding the header, which gives the Records order
    ///     each shared cell under the expansion's FormID.
    /// </summary>
    [Fact]
    public async Task EveryMergeOrderOfTheSteamMastersFoldsTheSameCells()
    {
        var sources = await SteamMastersAsync();
        var morrowind = sources[0].Records;
        var loadOrder = Tes3LoadOrderNamespacer.Namespaced(sources[1].Records, 1)
            .MergeWith(Tes3LoadOrderNamespacer.Namespaced(sources[2].Records, 2));

        var maps = morrowind.MergeWith(loadOrder);
        var records = loadOrder.MergeWith(morrowind);
        var folder = new SemanticSourceSet(sources).BuildMergedRecords();

        Assert.NotNull(folder);
        var expected = Rows(maps.Cells);
        Assert.Equal(2_887, expected.Count);
        Assert.Equal(expected, Rows(records.Cells));
        Assert.Equal(expected, Rows(folder.Cells));
    }

    /// <summary>
    ///     The three Steam masters in their release order, each loaded through the cache by name from the folder of
    ///     RealAssetPaths.Masters.Morrowind(), as Tes3RecordsRetailTests loads Morrowind.esm; skips when one is
    ///     missing. Not in the order EsmLoadOrderResolver gives the folder: that order follows the files' modification
    ///     times (Tes3LoadOrderRule), and build 71's install stored Bloodmoon.esm a day before Morrowind.esm and
    ///     Tribunal.esm a day after it, so the resolver gave Morrowind, Bloodmoon, Tribunal and both tests skipped.
    /// </summary>
    private static async Task<List<SemanticSource>> SteamMastersAsync()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var folder = Path.GetDirectoryName(esm)!;
        var cancellationToken = TestContext.Current.CancellationToken;

        var paths = SteamOrder.Select(name => Path.Combine(folder, name)).ToArray();
        Assert.SkipUnless(paths.All(File.Exists),
            RealAssetPaths.SkipMessage("Morrowind.esm, Tribunal.esm and Bloodmoon.esm"));

        var sources = new List<SemanticSource>();
        foreach (var path in paths)
        {
            var loaded = await RealAssetEsmCache.LoadAsync(path, cancellationToken);
            sources.Add(new SemanticSource
            {
                FilePath = path,
                FileType = AnalysisFileType.EsmFile,
                Records = loaded.Records,
                Resolver = loaded.Resolver
            });
        }

        return sources;
    }

    private static List<(int X, int Y)> Grids(List<CellRecord> cells)
    {
        return cells.Where(cell => !cell.IsInterior)
            .Select(cell => (cell.GridX!.Value, cell.GridY!.Value))
            .Order()
            .ToList();
    }

    private static List<string> InteriorNames(List<CellRecord> cells)
    {
        return cells.Where(cell => cell.IsInterior)
            .Select(cell => (cell.FullName ?? "").ToUpperInvariant())
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Each cell as FormID, grid or name, region and reference count, ordered by FormID.</summary>
    private static List<string> Rows(List<CellRecord> cells)
    {
        return cells
            .OrderBy(cell => cell.FormId)
            .Select(cell => $"{cell.FormId:X8} {cell.GridX},{cell.GridY} {cell.EditorId} {cell.FullName} " +
                            $"{cell.PlacedObjects.Count}")
            .ToList();
    }
}
