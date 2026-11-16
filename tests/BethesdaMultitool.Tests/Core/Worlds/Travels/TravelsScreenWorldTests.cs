using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The game's screen computed in Core (<see cref="TravelsScreenWorld" />), which classic screen export and the game
///     screen panel of Explore &gt; Maps both call, over the synthetic installs of <c>TravelsScreenCommandTests</c>: the
///     two-arm graph (<see cref="TravelsWorldTestData.TwoArmRows" />) with the pattern pictures of
///     <see cref="TravelsViewTestPictures.WithPictures" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> Every picture and report line pinned here is the one the committed command tests pin
///         for the same install, cell and facing (<c>TravelsScreenCommandTests</c> C1, C2, C3, C5 and C10), worked out
///         by hand there from the specification, never computed by the code under test: the camp's center facing north
///         shows floor copy 2 at pixel (72, 0), palette entry 1 of the test floor, (16, 239, 7), opaque.
///     </para>
/// </remarks>
public sealed class TravelsScreenWorldTests
{
    // Pixel (72, 0) of the camp's center facing north: column 4 reads (9, 8) to (9, 5), all open, so floor copy 2
    // shows there at its u = 0, v = 0; the test floor's index there is 1, palette entry 1 = (16, 239, 7), opaque.
    private static readonly byte[] FloorEntryOne = [16, 239, 7, 255];

    // Map 2's scene on the two-arm graph: map 3 beyond its north edge, the camp beyond its south edge
    // (TravelsSceneNeighborsTests: origins by the step rule, the hub 8 cells north of its layout place).
    private static readonly TravelsSceneNeighbor[] MapTwoNeighbors =
    [
        new(TravelsEdge.North, 3, 35, 0, -70, 0, -70, 0, true),
        new(TravelsEdge.South, 1, 19, 8, 0, 8, 8, -8, true)
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The camp's center facing north: 176 x 156 x 4 = 109,824 bytes, every alpha 255, pixel (72, 0) the floor's
    ///     entry 1; a 30-line report whose first line names Stormhold, the cell and north (C1); without objects a
    ///     28-line report (C10) and the same pixels (no object of the camp stands in a slot there, C10); facing south
    ///     another first line. Control: a Compose that ignored the facing would give the north line for facing 3.
    /// </summary>
    [Fact]
    public void Compose_TheCampCenter_IsTheExportsPicture()
    {
        using var install = TravelsWorldTestData.WriteJar(StormholdFiles());
        var world = TravelsScreenWorld.Open(BethesdaGame.Stormhold, install.Root, Token);

        var frame = world.Compose(1, 9, 9, 1, true, Token);

        var rgba = frame.Rgba.ToArray();
        Assert.Equal(109824, rgba.Length);
        var opaque = 0;
        for (var at = 3; at < rgba.Length; at += 4)
        {
            if (rgba[at] == 255)
            {
                opaque++;
            }
        }

        Assert.Equal(176 * 156, opaque);
        Assert.Equal(FloorEntryOne, rgba[(4 * 72)..(4 * 72 + 4)]);
        Assert.Equal(30, frame.Report.Length);
        Assert.Equal(
            "Stormhold map 1, cell (9, 9), facing north: the view area of the game's screen, 176 x 156 pixels (x 0 " +
            "to 175, y 0 to 155).", frame.Report[0]);

        var walls = world.Compose(1, 9, 9, 1, false, Token);
        Assert.Equal(28, walls.Report.Length);
        Assert.Equal(rgba, walls.Rgba.ToArray());

        var south = world.Compose(1, 9, 9, 3, true, Token);
        Assert.Equal(
            "Stormhold map 1, cell (9, 9), facing south: the view area of the game's screen, 176 x 156 pixels (x 0 " +
            "to 175, y 0 to 155).", south.Report[0]);
    }

    /// <summary>
    ///     Map 2's south passage end (17, 34) facing south: Dawnstar's report has 29 lines and column 4 draws the second
    ///     half of the gate from cell (17, 36), the town's (9, 1) (C2); Stormhold's has 30 lines, column 4 draws nothing
    ///     and column 1 draws piece 9 from (18, 36), clamped to the town's (10, 0) (C3). Control: each game's line in the
    ///     other's report differs (a sampler bound to the wrong game).
    /// </summary>
    [Fact]
    public void Compose_ThePassageToTheTown_DrawsEachGamesRule()
    {
        using var dawnstarInstall = TravelsWorldTestData.WriteDirectory(DawnstarFiles());
        var dawnstar = TravelsScreenWorld.Open(BethesdaGame.Dawnstar, dawnstarInstall.Root, Token)
            .Compose(2, 17, 34, 3, true, Token);
        Assert.Equal(29, dawnstar.Report.Length);
        Assert.Equal(
            "Column 4, x 72 to 89: gate piece 1 of gate.png at y 8, picture columns 18 to 35, from cell (17, 36) " +
            "(L 0, F 2, front face).", dawnstar.Report[7]);

        using var stormholdInstall = TravelsWorldTestData.WriteJar(StormholdFiles());
        var stormhold = TravelsScreenWorld.Open(BethesdaGame.Stormhold, stormholdInstall.Root, Token)
            .Compose(2, 17, 34, 3, true, Token);
        Assert.Equal(30, stormhold.Report.Length);
        Assert.Equal(
            "Column 1, x 18 to 35: wall piece 9 of newwallsnok.png, picture columns 125 down to 108, from cell " +
            "(18, 36) (L -1, F 2, side face).", stormhold.Report[4]);
        Assert.Equal("Column 4, x 72 to 89: nothing drawn; the background shows.", stormhold.Report[7]);
    }

    /// <summary>
    ///     The export's refusals, with its texts and in its order: a cell outside the camp; the camp's rock at (0, 0)
    ///     (C5 case 6); a person of Dawnstar's town at (12, 6) (case 7); on a Dawnstar install without its pictures,
    ///     the rock at (0, 0) is refused before the pictures are read, and the town arrival (13, 6) facing west with the
    ///     store's own text (case 9). Control: a Compose that read the pictures before the cell would give the case 9
    ///     text for (0, 0).
    /// </summary>
    [Fact]
    public void Compose_RefusesInTheExportsOrder()
    {
        const string Rock = "The player cannot stand on cell (0, 0) of map 1: it holds rock, and the game refuses a " +
                            "step onto rock, a monster or a person.";
        using var stormholdInstall = TravelsWorldTestData.WriteJar(StormholdFiles());
        var stormhold = TravelsScreenWorld.Open(BethesdaGame.Stormhold, stormholdInstall.Root, Token);
        var outside = Assert.Throws<InvalidOperationException>(() => stormhold.Compose(1, 40, 0, 1, true, Token));
        Assert.Equal("Cell (40, 0) is outside map 1, which is 19 x 19 cells (x and y from 0 to 18).",
            outside.Message);
        var rock = Assert.Throws<InvalidOperationException>(() => stormhold.Compose(1, 0, 0, 1, true, Token));
        Assert.Equal(Rock, rock.Message);

        using var townInstall = TravelsWorldTestData.WriteDirectory(DawnstarFiles());
        var town = TravelsScreenWorld.Open(BethesdaGame.Dawnstar, townInstall.Root, Token);
        var person = Assert.Throws<InvalidOperationException>(() => town.Compose(1, 12, 6, 1, true, Token));
        Assert.Equal(
            "The player cannot stand on cell (12, 6) of map 1: it holds a person, and the game refuses a step onto " +
            "rock, a monster or a person.", person.Message);

        using var unpictured = TravelsWorldTestData.DawnstarJar();
        var bare = TravelsScreenWorld.Open(BethesdaGame.Dawnstar, unpictured.Root, Token);
        var first = Assert.Throws<InvalidOperationException>(() => bare.Compose(1, 0, 0, 1, true, Token));
        Assert.Equal(Rock, first.Message);
        var missing = Assert.Throws<InvalidDataException>(() => bare.Compose(1, 13, 6, 4, true, Token));
        Assert.Equal(
            "Dawnstar draws its view from floor3.png, which the install does not hold (imgfiles.lmp has no member of " +
            "that name).", missing.Message);
    }

    /// <summary>
    ///     The maps the panel finds beyond map 2's passages: map 3 north at (0, -70) and the camp south at (8, 0), 8
    ///     cells north of its layout place (8, 8), the hand values of <c>TravelsSceneNeighborsTests</c> test 2 (map 2's
    ///     return passage to the camp and its onward passage to map 3; its east edge holds no open cell). Then a
    ///     consistency check, labeled so: they equal what the world source's scene of map 2 places. Both call
    ///     <see cref="TravelsSceneNeighbors.Find" />, so the second half tells apart only a different layout, sampler
    ///     or grid. Control: map 2's records with the camp at its layout place (8, 8) fail the first assertion.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Neighbors_AreTheScenesNeighbors()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var world = TravelsScreenWorld.Open(BethesdaGame.Stormhold, install.Root, Token);
        var neighbors = world.Neighbors(2);
        Assert.Equal(MapTwoNeighbors, neighbors);

        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry("travels/dungeon/2", out var entry), "the catalog lists travels/dungeon/2");
        var scene = await source.LoadSceneResultAsync(entry, Token);
        Assert.NotNull(scene);
        Assert.Equal(scene.Neighbors, neighbors);
    }

    /// <summary>A Stormhold install's files with its two view pictures, loose.</summary>
    private static Dictionary<string, byte[]> StormholdFiles()
    {
        return TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.StormholdFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Stormhold);
    }

    /// <summary>A Dawnstar install's files with its five view pictures in <c>imgfiles.lmp</c>.</summary>
    private static Dictionary<string, byte[]> DawnstarFiles()
    {
        return TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.DawnstarFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Dawnstar);
    }
}
