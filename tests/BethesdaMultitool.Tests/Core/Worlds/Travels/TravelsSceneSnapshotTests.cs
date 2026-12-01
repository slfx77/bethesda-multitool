using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The scene snapshot the UI thread's rules read (<see cref="TravelsSceneSnapshot" />, design d20 D28): published
///     by the source when a scene has built, read through the classic world source without opening it, and ordered the
///     way the maps claim a scene cell. Map 2 of the two-arm test graph stands at layout origin (0, -35); its scene
///     shows map 3 beyond the north edge at (0, -70) and the hub beyond the south edge at (8, 0)
///     (<see cref="TravelsWorldSceneNeighborsTests" />).
/// </summary>
public sealed class TravelsSceneSnapshotTests
{
    private const string MapTwo = "travels/dungeon/2";

    /// <summary>
    ///     No snapshot before the scene loads; after map 2's scene, the snapshot the result carries, holding map 2 at
    ///     (0, -35), the scene's eye height and picture, and its two neighbors, claimed as map 2, then map 3 (north),
    ///     then the hub (south). Map 3, whose scene has not loaded, has none, and after disposal none is given.
    ///     Controls that must fail: a snapshot taken from the layout alone would hold no parts; a source that kept its
    ///     snapshots past disposal gives map 2's.
    /// </summary>
    [Fact]
    public async Task ALoadedScene_PublishesTheSnapshotItCarries()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.False(source.TryGetSnapshot(2, out _));

        var scene = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog, MapTwo), token);

        Assert.NotNull(scene);
        Assert.True(source.TryGetSnapshot(2, out var snapshot));
        Assert.Same(scene.Snapshot, snapshot);
        Assert.Equal(2, snapshot.Map.Id);
        Assert.Equal((0, -35), (snapshot.Map.OriginX, snapshot.Map.OriginY));
        Assert.Equal(35, snapshot.Grid.Size);
        Assert.Equal(scene.Art.EyeHeight, snapshot.EyeHeight);
        Assert.Equal(scene.Art.FloorPicture, snapshot.FloorPicture);
        Assert.Equal(2, snapshot.Parts.Count);
        Assert.False(source.TryGetSnapshot(3, out _));

        var order = snapshot.ClaimingOrder();
        Assert.Equal([2, 3, 1], order.Select(static map => map.Part.MapId));
        Assert.Equal([(0, -35), (0, -70), (8, 0)], order.Select(static map => (map.Part.OriginX, map.Part.OriginY)));
        Assert.Equal([35, 35, 19], order.Select(static map => map.Part.Size));
        Assert.Equal([35, 35, 19], order.Select(static map => map.Grid.Size));

        await source.DisposeAsync();
        Assert.False(source.TryGetSnapshot(2, out _));
    }

    /// <summary>
    ///     The classic world source gives a Stormhold map's snapshot once its scene has loaded, and nothing for a map
    ///     not loaded, the layout entry, another game's form of id, or after disposal. Control that must fail: a lookup
    ///     that ignored the map id would give map 2's snapshot for map 3.
    /// </summary>
    /// <remarks>
    ///     The lookup never opening the adapter is <see cref="TheClassicSource_NeverOpensForASnapshot" />.
    /// </remarks>
    [Fact]
    public async Task TheClassicSource_GivesTheSnapshotOfALoadedScene()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdDirectory();
        var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.Stormhold), install.Root, 1);
        Assert.NotNull(source);
        await using (source)
        {
            Assert.False(source.TryGetTravelsSnapshot(MapTwo, out _));
            var catalog = await source.LoadCatalogAsync(token);
            Assert.False(source.TryGetTravelsSnapshot(MapTwo, out _));

            Assert.NotNull(await source.LoadSceneAsync(TravelsWorldFadeSourceTests.Entry(catalog, MapTwo), token));

            Assert.True(source.TryGetTravelsSnapshot(MapTwo, out var snapshot));
            Assert.Equal(2, snapshot.Map.Id);
            Assert.False(source.TryGetTravelsSnapshot("travels/dungeon/3", out _));
            Assert.False(source.TryGetTravelsSnapshot(TravelsWorldIds.Layout, out _));
            Assert.False(source.TryGetTravelsSnapshot("arena/dungeon/2", out _));

            await source.DisposeAsync();
            Assert.False(source.TryGetTravelsSnapshot(MapTwo, out _));
        }
    }

    /// <summary>
    ///     A lookup never opens the adapter: over an install that does not exist (which the adapter opens only on first
    ///     use, and whose open throws), the lookup says no and throws nothing. Control that must fail: a lookup that
    ///     opened the adapter to ask it throws the open's error.
    /// </summary>
    [Fact]
    public async Task TheClassicSource_NeverOpensForASnapshot()
    {
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-such-stormhold-" + Guid.NewGuid().ToString("N"));
        var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.Stormhold), missing, 1);
        Assert.NotNull(source);
        await using (source)
        {
            Assert.False(source.TryGetTravelsSnapshot(MapTwo, out var snapshot));
            Assert.Null(snapshot);
        }
    }

    /// <summary>
    ///     The claiming order is the shown map, then the maps beyond west, east, north and south, whatever order the
    ///     scene stores them in: parts stored north (10), east (11), south (12), west (13) claim as 2, 13, 11, 10, 12,
    ///     each with its own grid, eye height and picture. Control that must fail: the stored order gives 2, 10, 11,
    ///     12, 13.
    /// </summary>
    [Fact]
    public void ClaimingOrder_IsTheShownMapThenWestEastNorthSouth()
    {
        var map = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph()).Map(2);
        Assert.NotNull(map);
        TravelsScenePart[] parts =
        [
            Part(TravelsEdge.North, 10, 0, -70),
            Part(TravelsEdge.East, 11, 35, -35),
            Part(TravelsEdge.South, 12, 0, 0),
            Part(TravelsEdge.West, 13, -35, -35)
        ];
        var snapshot = new TravelsSceneSnapshot(map, Grid(35), 111.972f, "floor.png", parts);

        var order = snapshot.ClaimingOrder();

        Assert.Equal([2, 13, 11, 10, 12], order.Select(static part => part.Part.MapId));
        Assert.Equal([111.972f, 113f, 111f, 110f, 112f], order.Select(static part => part.EyeHeight));
        Assert.Equal(["floor.png", "13.png", "11.png", "10.png", "12.png"],
            order.Select(static part => part.FloorPicture));
        Assert.Same(snapshot.Grid, order[0].Grid);
        Assert.Same(parts[3].Grid, order[1].Grid);
        Assert.Equal((-35, -35, 35), (order[1].Part.OriginX, order[1].Part.OriginY, order[1].Part.Size));
    }

    /// <summary>
    ///     A part of a 35-cell dungeon beyond an edge, its eye height 100 + id and its picture named by its id.
    /// </summary>
    private static TravelsScenePart Part(TravelsEdge edge, int mapId, int originX, int originY)
    {
        var neighbor = new TravelsSceneNeighbor(edge, mapId, 35, originX, originY, originX, originY, 0, true);
        return new TravelsScenePart(neighbor, Grid(35), 139f, 100f + mapId,
            mapId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png");
    }

    /// <summary>A square grid of open cells.</summary>
    private static TravelsInteriorGrid Grid(int size)
    {
        return new TravelsInteriorGrid(size, new byte[size * size]);
    }
}
