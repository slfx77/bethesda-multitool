using System.Numerics;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The doorway hand-off table the source builds with each scene's snapshot
///     (<see cref="TravelsHandOffTable.ForScene" />, design d20 D25, D28), read from
///     <see cref="TravelsWorldSceneResult.Snapshot" /> on the synthetic Stormhold installs of
///     <see cref="TravelsSceneTestInstalls" />. Map 2 of the two-arm graph stands at (0, -35) and shows map 3 beyond
///     its north edge at (0, -70) and the hub beyond its south edge at (8, 0); the hub's scene shows map 2 at (0, -27)
///     (its layout place (0, -35)) and map 20 at (27, 0) (its layout place (35, 0)).
/// </summary>
/// <remarks>
///     Every dungeon of the two-arm graph carves a straight passage 5 cells deep from the middle cell (17) of each edge
///     its exit and return codes name (layout rule 4): map 2 and map 3 their north (exit 1) and south (return 3)
///     passages, map 4 its south passage (17, 30) to (17, 34). The generated rooms elsewhere do not reach the cells read
///     here [I: the cells read are the passages' own and the edge rows beside them].
/// </remarks>
public sealed class TravelsHandOffSourceTests
{
    private const string MapOne = "travels/dungeon/1";
    private const string MapTwo = "travels/dungeon/2";

    /// <summary>
    ///     Two-arm install: map 2's table holds one target per shown neighbor, map 3 then the hub, at their step-rule
    ///     places (0, -70) and (8, 0), sizes 35 and 19, translations zero and (0, 0, 1152). Map 3's (17, 0) hands off
    ///     (map 3's own scene shows map 4 beyond it, whose return passage map 2's scene does not walk), its (17, 34) does
    ///     not (both scenes walk map 2's and map 3's cells there), and map 3's own scene walks map 2's (17, 0) at
    ///     (17, -35). The hub's own scene puts the maps it shows at their step-rule places, map 2 at (0, -27): so map
    ///     2's (17, 34), open (the cell map 2's scene starts on, <c>TravelsWorldSceneSourceTests</c>), stands at the
    ///     hub's own (17, 7) and, moved by the hub target's step-rule place less its layout place (0, -8), at
    ///     (17, -1), inside that target's window (columns 7 to 27, rows -1 to 19), where the target walks it. The hub's
    ///     table holds map 2 and map 20 with (0, 0, -1152) and (1152, 0, 0): 8 cells onto their layout places.
    ///     Controls that must fail: a translation taken as the step-rule place less the layout place gives the opposite
    ///     signs; a table that put a neighbor's own scene's maps at their layout places (map 2 at (0, -35)) puts map
    ///     2's (17, 34) at (17, -9) and walks nothing at (17, -1).
    /// </summary>
    [Fact]
    public async Task TheScenes_CarryOneTargetPerShownNeighbor()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        var mapTwo = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog, MapTwo), token);
        Assert.NotNull(mapTwo);
        Assert.NotNull(mapTwo.Snapshot);
        var table = mapTwo.Snapshot.HandOffs;
        Assert.Equal([3, 1], table.Targets.Select(static target => target.MapId));
        Assert.Equal([(0, -70), (8, 0)], table.Targets.Select(static target => (target.OriginX, target.OriginY)));
        Assert.Equal([35, 19], table.Targets.Select(static target => target.Size));
        Assert.Equal([Vector3.Zero, new Vector3(0, 0, 1152)], table.Targets.Select(static target => target.Translation));
        var mapThree = table.Targets[0];
        Assert.True(mapThree.IsTrigger(17, 0));
        Assert.False(mapThree.IsTrigger(17, 34));
        Assert.True(mapThree.IsWalked(17, -35));
        Assert.True(table.Targets[1].IsWalked(17, -1));

        var hub = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog, MapOne), token);
        Assert.NotNull(hub);
        Assert.NotNull(hub.Snapshot);
        var hubTable = hub.Snapshot.HandOffs;
        Assert.Equal([2, 20], hubTable.Targets.Select(static target => target.MapId));
        Assert.Equal([new Vector3(0, 0, -1152), new Vector3(1152, 0, 0)],
            hubTable.Targets.Select(static target => target.Translation));
    }

    /// <summary>
    ///     One-way install (map 3's south edge names no map, so map 2 shows map 3 beyond its north edge as a neighbor
    ///     whose facing edge does not lead back): map 3's own scene shows no map across its south edge, so its target
    ///     in map 2's table does not walk (17, -35), and its (17, 34) does not hand off (its own scene walks nothing
    ///     there that map 2's does not); its onward (17, 0) still does. Control that must fail: on the two-arm install
    ///     the same walked bit is set (<see cref="TheScenes_CarryOneTargetPerShownNeighbor" />).
    /// </summary>
    [Fact]
    public async Task AOneWayTarget_WalksOnlyWhatItsOwnSceneShows()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdOneWayDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog, MapTwo), token);
        Assert.NotNull(scene);
        Assert.Equal(3, scene.Neighbors[0].MapId);
        Assert.False(scene.Neighbors[0].Reciprocal);
        Assert.NotNull(scene.Snapshot);
        var mapThree = scene.Snapshot.HandOffs.Targets[0];
        Assert.Equal(3, mapThree.MapId);
        Assert.False(mapThree.IsWalked(17, -35));
        Assert.False(mapThree.IsTrigger(17, 34));
        Assert.True(mapThree.IsTrigger(17, 0));
    }
}
