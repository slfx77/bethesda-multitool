using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     <see cref="TravelsWorldInteriors" /> over the synthetic two-arm graph (<see cref="TravelsWorldTestData" />):
///     one interior per map in id order, the hub's pattern for map 1 and the wall generator for the others, with the
///     exit code first; cancellation; the constructor's checks; the game's generator profile.
/// </summary>
public sealed class TravelsWorldInteriorsTests
{
    // Confirmed against the game's own generator (run of 2026-11-15). Retained record:
    // docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar: generated interiors'. Dated pointer:
    // the id= lines of TRAVELS-3D/mirror/out-stormhold.txt (id 2) and out-dawnstar.txt (ids 2 and 3), 2026-11-15.
    private const string StormholdMap2Digest = "f0f651638ac1755266559bc9c8162701aff0e42ad9b48494bb404a8ab4ff497a";
    private const string DawnstarMap2Digest = "cce360a764850319d29619ab51fd1d358f9941604e6e5a7aa92239074e08308b";
    private const string DawnstarMap3Digest = "92122aedbc1f8b4d905ae551952215d4ded4f847daa0395e3e811e272e9c6e86";

    // From the specification's mirror for synthetic door codes (Dawnstar map 3 with its two codes swapped, (4, 1));
    // the same rules are confirmed against the game on all 72 shipped inputs. Retained record:
    // docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar: generated interiors'. Dated pointer:
    // TRAVELS-3D/mirror/out-extra-2.txt line 82, 2026-11-15.
    private const string SwappedMap3Digest = "882550fe90cb3b07c7875b7f2599a999e819236884063838b4188581a0bb567f";

    /// <summary>
    ///     Every map of the graph in id order: 37 entries, all generated, the hub the cached pattern itself and every
    ///     dungeon a 35 x 35 grid of 15 rooms. Control: a build that skips the hub or runs it through the generator.
    /// </summary>
    [Fact]
    public void Build_GeneratesEveryMapInIdOrder()
    {
        var interiors = TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, TravelsWorldTestData.Graph(),
            TestContext.Current.CancellationToken);

        Assert.Equal(Enumerable.Range(1, 37), interiors.Maps.Select(static map => map.MapId));
        Assert.Equal(37, interiors.GeneratedCount);
        Assert.Same(TravelsWorldGame.Stormhold, interiors.Game);
        Assert.Same(TravelsHubPattern.For(BethesdaGame.Stormhold), interiors.Maps[0]);
        Assert.Same(interiors.Maps[0], interiors.Map(1));
        for (var id = 2; id <= 37; id++)
        {
            var map = interiors.Map(id);
            Assert.Equal(id, map.MapId);
            Assert.Null(map.Provenance.Refusal);
            Assert.NotNull(map.Grid);
            Assert.Equal(35, map.Grid.Size);
            Assert.Equal(15, map.Rooms.Length);
        }
    }

    /// <summary>
    ///     Rows patched to two retail rows (map 2 codes (2, 3), map 3 codes (1, 4)) give the games' grids: Stormhold's
    ///     map 2, Dawnstar's maps 2 and 3. With Dawnstar's map 3 codes swapped to (4, 1) its grid is another. Control:
    ///     the return code taken first gives Dawnstar's map 3 the (4, 1) grid and fails the first half; the other
    ///     game's profile fails map 2. The second half is a consistency check: it shows that the digest tells the two
    ///     orders apart on this map, which it does not on every map.
    /// </summary>
    [Fact]
    public void Build_TakesTheExitCodeFirst()
    {
        var token = TestContext.Current.CancellationToken;
        var rows = TravelsWorldTestData.TwoArmRows();
        rows[1][4] = 2;
        rows[1][5] = 3;
        rows[2][4] = 1;
        rows[2][5] = 4;
        var graph = TravelsWorldTestData.Graph(rows);

        var stormhold = TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, graph, token);
        Assert.Equal(StormholdMap2Digest, Digest(stormhold, 2));
        var dawnstar = TravelsWorldInteriors.Build(TravelsWorldGame.Dawnstar, graph, token);
        Assert.Equal(DawnstarMap2Digest, Digest(dawnstar, 2));
        Assert.Equal(DawnstarMap3Digest, Digest(dawnstar, 3));

        rows[2][4] = 4;
        rows[2][5] = 1;
        var swapped = TravelsWorldInteriors.Build(TravelsWorldGame.Dawnstar, TravelsWorldTestData.Graph(rows), token);
        Assert.NotEqual(DawnstarMap3Digest, Digest(swapped, 3));
        Assert.Equal(SwappedMap3Digest, Digest(swapped, 3));
    }

    /// <summary>A canceled token stops the build. Control: a build that ignores its token.</summary>
    [Fact]
    public void Build_ObservesCancellation()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, TravelsWorldTestData.Graph(), canceled.Token));
    }

    /// <summary>
    ///     The constructor refuses 36 interiors, two entries out of id order and a dungeon whose grid is the hub's
    ///     19 x 19, each with its own message. Control: a constructor that trusts its list.
    /// </summary>
    [Fact]
    public void Constructor_RefusesAListThatIsNotTheWorld()
    {
        var maps = TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, TravelsWorldTestData.Graph(),
            TestContext.Current.CancellationToken).Maps.ToList();

        var tooFew = Assert.Throws<ArgumentException>(() =>
            new TravelsWorldInteriors(TravelsWorldGame.Stormhold, maps.Take(36).ToList()));
        Assert.Contains("A Travels world has 37 maps; 36 interiors were given.", tooFew.Message,
            StringComparison.Ordinal);

        var swapped = maps.ToList();
        (swapped[1], swapped[2]) = (swapped[2], swapped[1]);
        var order = Assert.Throws<ArgumentException>(() =>
            new TravelsWorldInteriors(TravelsWorldGame.Stormhold, swapped));
        Assert.Contains("Interior 1 is map 3; map 2 belongs there.", order.Message, StringComparison.Ordinal);

        var resized = maps.ToList();
        resized[1] = TravelsHubPattern.For(BethesdaGame.Stormhold) with { MapId = 2 };
        var size = Assert.Throws<ArgumentException>(() =>
            new TravelsWorldInteriors(TravelsWorldGame.Stormhold, resized));
        Assert.Contains("Map 2's interior is 19 x 19 cells; its footprint is 35 x 35.", size.Message,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Each game descriptor carries its generator profile, and its seed constant is the profile's (5,000 and
    ///     8,000). Control: a descriptor bound to the other game's profile, or a wrong seed constant. Not told apart: a
    ///     second copy of the constant with the same value.
    /// </summary>
    [Fact]
    public void Game_CarriesItsGeneratorProfile()
    {
        Assert.Same(TravelsGeneratorProfile.Stormhold, TravelsWorldGame.Stormhold.Generator);
        Assert.Same(TravelsGeneratorProfile.Dawnstar, TravelsWorldGame.Dawnstar.Generator);
        Assert.Equal(5_000, TravelsWorldGame.Stormhold.SeedPerMapId);
        Assert.Equal(8_000, TravelsWorldGame.Dawnstar.SeedPerMapId);
    }

    /// <summary>A generated map's digest.</summary>
    private static string Digest(TravelsWorldInteriors interiors, int id)
    {
        var grid = interiors.Map(id).Grid;
        Assert.NotNull(grid);
        return grid.Sha256;
    }
}
