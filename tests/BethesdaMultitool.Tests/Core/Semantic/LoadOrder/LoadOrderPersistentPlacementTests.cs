using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Resources;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic.LoadOrder;

/// <summary>
///     The view the app opens a plugin through files each persistent reference under the grid cell its position falls in,
///     as the plain parse and the engine do. It left them all in the worldspace's container CELL, which no map draws
///     (owner report of December 21: "the entire rocket launch dome is missing" at REPCONN Test Site).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class LoadOrderPersistentPlacementTests
{
    private const uint World = 0x10000;
    private const uint Container = 0x1000;
    private const uint Tile = 0x1001;

    [Fact]
    public void APersistentReferenceStandsInTheGridCellAtItsPosition()
    {
        var order = PluginLoadOrder.Create(["A.esm"], false, _ => []);
        // As the parse of A.esm leaves them: the reference moved to its tile, its container named.
        var records = new RecordCollection
        {
            Worldspaces = [new WorldspaceRecord { FormId = World }],
            Cells =
            [
                new CellRecord { FormId = Container, Offset = 24, WorldspaceFormId = World, IsPersistentCell = true },
                new CellRecord
                {
                    FormId = Tile, Offset = 200, WorldspaceFormId = World, GridX = 1, GridY = 0,
                    PlacedObjects =
                    [
                        new PlacedReference
                        {
                            FormId = 0x2000, BaseFormId = 0x3000, Offset = 72, X = 5000f, Y = 100f, IsPersistent = true,
                            OriginCellFormId = Container, AssignmentSource = "PersistentRedistributed"
                        },
                        new PlacedReference
                        {
                            FormId = 0x2001, BaseFormId = 0x3000, Offset = 260, X = 5100f, Y = 100f,
                            AssignmentSource = "CellGrup"
                        }
                    ]
                }
            ]
        };
        var scan = new EsmRecordScanResult
        {
            MainRecords =
            [
                new DetectedMainRecord("WRLD", 20, 0, World, 1, false),
                new DetectedMainRecord("CELL", 20, 0, Container, 24, false),
                new DetectedMainRecord("REFR", 20, 0, 0x2000, 72, false),
                new DetectedMainRecord("CELL", 20, 0, Tile, 200, false),
                new DetectedMainRecord("REFR", 20, 0, 0x2001, 260, false)
            ],
            PlacementGroups =
            [
                // World Children: the view reads a cell's worldspace from the group that holds it.
                new GrupHeaderInfo { Offset = 10, GroupSize = 400, GroupType = 1, Label = BitConverter.GetBytes(World) },
                new GrupHeaderInfo { Offset = 48, GroupSize = 80, GroupType = 8, Label = BitConverter.GetBytes(Container) },
                new GrupHeaderInfo { Offset = 230, GroupSize = 80, GroupType = 9, Label = BitConverter.GetBytes(Tile) }
            ]
        };

        var view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, scan)]);

        Assert.Empty(view.Records.Cells.Single(static cell => cell.FormId == Container).PlacedObjects);
        var tile = view.Records.Cells.Single(static cell => cell.FormId == Tile);
        Assert.Equal([(0x2000u, (uint?)Container), (0x2001u, null)],
            tile.PlacedObjects.Select(static placed => (placed.FormId, placed.OriginCellFormId)).Order());
        // The map reads the worldspace's own cells: the same objects.
        Assert.Contains(tile, Assert.Single(view.Records.Worldspaces).Cells);
        // The physical evidence still names the container.
        Assert.Equal([(Container, 0x2000u), (Tile, 0x2001u)],
            view.PlacementComponents.Select(static part => (part.CellFormId, part.Reference.FormId)).Order());
    }

    /// <summary>
    ///     FalloutNV.esm opened alone, as the app opens it. The counts are an independent Python read of the plugin:
    ///     WastelandNV's container CELL 0x000846EA holds 4,468 REFR, 1,112 ACHR and 480 ACRE (and 9 PGRE, which stand in
    ///     the hazard list), each at a position with a grid cell; REFR 0x0008D36C, the dome, falls in (-4, -10).
    /// </summary>
    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public async Task TheRepconnLaunchDomeStandsInItsMojaveCell()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(path is null, "Installed FalloutNV.esm is unavailable");
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var order = PrimaryPluginOrder.Create(path, [], PluginLoadOrder.ReadMasters);

        var view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], loaded.Records, scan)]);

        var mojave = view.Records.Worldspaces.Single(static world => world.FormId == 0x000DA726);
        var home = Assert.Single(mojave.Cells, static cell => cell.PlacedObjects.Any(placed => placed.FormId == 0x0008D36C));
        Assert.Equal((0x000846BDu, (int?)-4, (int?)-10), (home.FormId, home.GridX, home.GridY));
        Assert.Empty(mojave.Cells.Single(static cell => cell.FormId == 0x000846EA).PlacedObjects);
        var moved = mojave.Cells.SelectMany(static cell => cell.PlacedObjects)
            .Where(static placed => placed.OriginCellFormId == 0x000846EA).ToList();
        Assert.Equal([("ACHR", 1112), ("ACRE", 480), ("REFR", 4468)],
            moved.GroupBy(static placed => placed.RecordType).Select(static group => (group.Key, group.Count())).Order());

        // The 3D view's mesh cache holds everything the Mojave can draw at once: the same independent read finds 1,079
        // different people and creatures there, more than twice the slack the cache keeps for what is not counted.
        var actors = new WorldActorCatalog(NpcAppearanceResolver.Build(order, view.Index,
            TestContext.Current.CancellationToken));
        var cache = WorldMapOverlayBuilder.BuildCaptureCache(view.Records, mojave, actors);
        var drawn = mojave.Cells.SelectMany(cell => cache.GetPlacementList(cell)).Select(static placed => placed.MeshId)
            .Distinct().Count();
        var people = mojave.Cells.SelectMany(static cell => cell.PlacedObjects)
            .Select(placed => actors.Resolve(placed)?.CacheKey).OfType<string>().Distinct().Count();
        Assert.Equal(1079, people);
        Assert.InRange(ReferenceMeshCapacityPlanner.Plan(WorldMeshKeyCount.Count(cache, mojave.Cells)), drawn,
            ReferenceMeshCapacityPlanner.CeilingCapacity);
        Assert.InRange(WorldMeshKeyCount.Count(cache, mojave.Cells), drawn, int.MaxValue);
    }
}
