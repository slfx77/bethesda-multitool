using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The game screen panel's follower (<see cref="TravelsScreenFollower" />) over the synthetic Stormhold install of
///     <c>TravelsScreenCommandTests</c> (the two-arm graph with the pattern pictures), in the camp's scene: the camp at
///     layout (8, 8), map 2 beyond its north edge at (0, -27), map 20 beyond its east edge at (27, 0)
///     (<c>TravelsSceneNeighborsTests</c> test 3; the generated grids give the same,
///     <c>TravelsWorldSceneNeighborsTests</c>).
/// </summary>
public sealed class TravelsScreenFollowerTests
{
    private const string CampRock =
        "The player cannot stand on cell (0, 0) of map 1: it holds rock, and the game refuses a step onto rock, a " +
        "monster or a person.";

    // Pixel (72, 0) of the camp's center facing north (TravelsScreenCommandTests C1): palette entry 1, opaque.
    private static readonly byte[] FloorEntryOne = [16, 239, 7, 255];

    private static readonly Vector3 North = new(0, 0, -1);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The eye at (2520, 100, 2520) facing north stands in the camp's (9, 9): a picture of 109,824 bytes whose pixel
    ///     (72, 0) is the floor's entry 1; the same pose again, and a turn that stays nearer north ((0.6, 0, -0.8)),
    ///     change nothing; a turn past the diagonal ((0.8, 0, -0.6)) gives the east picture; (2520, 100, 1080) is map
    ///     2's (17, 34), its return passage end, a picture; (-5000, 100, -5000) no map's cell; (1224, 100, 1224) the
    ///     camp's (0, 0), rock, refused with the export's text and the place kept. Controls that must fail: a facing
    ///     rule with east and west swapped gives facing 4 at the fourth step; map 2 at its layout place (0, -35) gives
    ///     no cell at (2520, 100, 1080).
    /// </summary>
    [Fact]
    public void Next_FollowsTheEye()
    {
        using var install = TravelsWorldTestData.WriteJar(StormholdFiles());
        var follower = new TravelsScreenFollower(BethesdaGame.Stormhold, install.Root, 0);

        var first = follower.Next(1, new Vector3(2520, 100, 2520), North, Token);
        Assert.Equal(TravelsScreenUpdateKind.Picture, first.Kind);
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 9, 9, 1), first.Place);
        var rgba = first.Rgba;
        Assert.NotNull(rgba);
        Assert.Equal(109824, rgba.Length);
        Assert.Equal(FloorEntryOne, rgba[(4 * 72)..(4 * 72 + 4)]);

        Assert.Equal(TravelsScreenUpdateKind.Unchanged,
            follower.Next(1, new Vector3(2520, 100, 2520), North, Token).Kind);
        Assert.Equal(TravelsScreenUpdateKind.Unchanged,
            follower.Next(1, new Vector3(2530, 100, 2510), new Vector3(0.6f, 0, -0.8f), Token).Kind);

        var east = follower.Next(1, new Vector3(2520, 100, 2520), new Vector3(0.8f, 0, -0.6f), Token);
        Assert.Equal(TravelsScreenUpdateKind.Picture, east.Kind);
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 9, 9, 2), east.Place);

        var passage = follower.Next(1, new Vector3(2520, 100, 1080), North, Token);
        Assert.Equal(TravelsScreenUpdateKind.Picture, passage.Kind);
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(2, 17, 34, 1), passage.Place);

        var nowhere = follower.Next(1, new Vector3(-5000, 100, -5000), North, Token);
        Assert.Equal(TravelsScreenUpdateKind.NoCell, nowhere.Kind);
        Assert.Null(nowhere.Place);

        var rock = follower.Next(1, new Vector3(1224, 100, 1224), North, Token);
        Assert.Equal(TravelsScreenUpdateKind.Refused, rock.Kind);
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 0, 0, 1), rock.Place);
        Assert.Null(rock.Rgba);
        Assert.Equal(CampRock, rock.Refusal);
    }

    /// <summary>
    ///     An install without <c>geomin.dat</c> is refused once with the export's text, which takes the world adapter's
    ///     reason (pinned by <c>TravelsWorldSourceTests.UnreadableTables_ListTheLayoutWithTheReason</c>) and carries no
    ///     place; the next update changes nothing. Control: a follower that opened again on every update would report
    ///     the refusal a second time.
    /// </summary>
    [Fact]
    public void Next_ReportsAnInstallThatDoesNotReadOnce()
    {
        using var install = TravelsWorldTestData.WriteJar(TravelsWorldTestData.StormholdFiles(null));
        var follower = new TravelsScreenFollower(BethesdaGame.Stormhold, install.Root, 0);

        var refused = follower.Next(1, new Vector3(2520, 100, 2520), North, Token);

        Assert.Equal(TravelsScreenUpdateKind.Refused, refused.Kind);
        Assert.Null(refused.Place);
        Assert.Equal(
            "The Stormhold install offers no maps: the install holds no geomin.dat, the map graph the layout is " +
            "placed from.", refused.Refusal);
        Assert.Equal(TravelsScreenUpdateKind.Unchanged,
            follower.Next(1, new Vector3(2520, 100, 2520), North, Token).Kind);
    }

    /// <summary>
    ///     The panel is offered for the map entries of Stormhold and Dawnstar only: not for the layout's entry, a map
    ///     past 37 or another game. Control: an offer by game alone accepts <c>travels/dungeons</c>.
    /// </summary>
    [Fact]
    public void IsOfferedFor_StormholdAndDawnstarMapsOnly()
    {
        Assert.True(TravelsScreenFollower.IsOfferedFor(BethesdaGame.Stormhold, "travels/dungeon/2"));
        Assert.True(TravelsScreenFollower.IsOfferedFor(BethesdaGame.Dawnstar, "travels/dungeon/1"));
        Assert.False(TravelsScreenFollower.IsOfferedFor(BethesdaGame.Stormhold, "travels/dungeons"));
        Assert.False(TravelsScreenFollower.IsOfferedFor(BethesdaGame.Stormhold, "travels/dungeon/38"));
        Assert.False(TravelsScreenFollower.IsOfferedFor(BethesdaGame.Arena, "travels/dungeon/2"));
    }

    /// <summary>A Stormhold install's files with its two view pictures, loose.</summary>
    private static Dictionary<string, byte[]> StormholdFiles()
    {
        return TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.StormholdFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Stormhold);
    }
}
