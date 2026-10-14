using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The engine's edge rule over a synthetic <c>geomin.dat</c> (<see cref="TravelsWorldTestData.TwoArmRows" />):
///     where each map is placed, which doorways its codes open, how each link is crossed, the passages from the hub,
///     and every way a graph fails to place on one plane. Every expected figure was computed by an independent Python
///     mirror (<c>TestOutput/travels-world-adapters-20261013/scratch/travels-world/synthetic_mirror.py</c>, its output
///     <c>out_synthetic.txt</c>).
/// </summary>
public sealed class TravelsDungeonLayoutTests
{
    /// <summary>
    ///     Every map is placed: the hub in slot (0, 0) 8 cells in, arm A up column 0 (a north link is slot row - 1) and
    ///     arm B up column 1 from map 20 east of the hub; 37 links, 36 passages and the one link between maps 2 and 21
    ///     that no doorway opens; 74 doorways (4 hub openings, 34 onward, 36 return); maps 19 and 37 at 18 passages
    ///     from the hub. Control: a hub drawn at its slot's corner (inset 0) would put its north opening at x 9.5, not
    ///     over map 2's return doorway at x 17.5.
    /// </summary>
    [Fact]
    public void TwoArms_PlaceOnOnePlane()
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());

        Assert.True(layout.IsPlaced);
        Assert.Empty(layout.Problems);
        Assert.Equal(37, layout.Maps.Count);
        Assert.Equal(Enumerable.Range(1, 37), layout.Maps.Select(static map => map.Id));
        AssertSlot(layout, 1, 0, 0, 8, 8, 19);
        AssertSlot(layout, 2, 0, -1, 0, -35, 35);
        AssertSlot(layout, 19, 0, -18, 0, -630, 35);
        AssertSlot(layout, 20, 1, 0, 35, 0, 35);
        AssertSlot(layout, 21, 1, -1, 35, -35, 35);
        AssertSlot(layout, 37, 1, -17, 35, -595, 35);
        Assert.Equal(8, TravelsDungeonLayout.HubInset);

        Assert.Equal(37, layout.Links.Count);
        Assert.Equal(36, layout.Links.Count(static link => link.Kind == TravelsLinkKind.Passage));
        var unopened = Assert.Single(layout.Links, static link => link.Kind != TravelsLinkKind.Passage);
        Assert.Equal(new TravelsMapLink(2, TravelsEdge.East, 21, true, TravelsLinkKind.NoDoorway), unopened);
        Assert.All(layout.Links, static link => Assert.True(link.Reciprocal));

        Assert.Equal(74, layout.Doorways.Count);
        Assert.Equal(4, layout.Doorways.Count(static doorway => doorway.Kind == TravelsDoorwayKind.HubOpening));
        Assert.Equal(34, layout.Doorways.Count(static doorway => doorway.Kind == TravelsDoorwayKind.Onward));
        Assert.Equal(36, layout.Doorways.Count(static doorway => doorway.Kind == TravelsDoorwayKind.Return));

        Assert.Equal(0, layout.StepsFromHub(1));
        Assert.Equal(1, layout.StepsFromHub(2));
        Assert.Equal(1, layout.StepsFromHub(20));
        Assert.Equal(2, layout.StepsFromHub(21));
        Assert.Equal(18, layout.StepsFromHub(19));
        Assert.Equal(18, layout.StepsFromHub(37));
    }

    /// <summary>
    ///     The hub opens every edge from its middle cell (9) to its center, whatever its row's codes; a dungeon's codes
    ///     open a 5-cell passage from the middle of the edge (17), each pointing at the map its row names there.
    ///     Control: the hub's south and west openings lead to no map (the row names none).
    /// </summary>
    [Fact]
    public void Doorways_SitAtTheMiddleOfTheirEdge()
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());

        Assert.Equal(
        [
            new TravelsDoorway(1, TravelsDoorwayKind.HubOpening, TravelsEdge.North, 0, 2, Cells(9, 0, 1, 9)),
            new TravelsDoorway(1, TravelsDoorwayKind.HubOpening, TravelsEdge.East, 0, 20, Cells(10, 9, 9, 1)),
            new TravelsDoorway(1, TravelsDoorwayKind.HubOpening, TravelsEdge.South, 0, null, Cells(9, 10, 1, 9)),
            new TravelsDoorway(1, TravelsDoorwayKind.HubOpening, TravelsEdge.West, 0, null, Cells(0, 9, 9, 1))
        ], layout.Doorways.Where(static doorway => doorway.MapId == 1));
        Assert.Equal(
        [
            new TravelsDoorway(2, TravelsDoorwayKind.Onward, TravelsEdge.North, 1, 3, Cells(17, 0, 1, 5)),
            new TravelsDoorway(2, TravelsDoorwayKind.Return, TravelsEdge.South, 3, 1, Cells(17, 30, 1, 5))
        ], layout.Doorways.Where(static doorway => doorway.MapId == 2));
        Assert.Equal(
        [
            new TravelsDoorway(20, TravelsDoorwayKind.Onward, TravelsEdge.North, 1, 21, Cells(17, 0, 1, 5)),
            new TravelsDoorway(20, TravelsDoorwayKind.Return, TravelsEdge.West, 4, 1, Cells(0, 17, 5, 1))
        ], layout.Doorways.Where(static doorway => doorway.MapId == 20));
        Assert.Equal(Cells(30, 17, 5, 1), TravelsDungeonLayout.PassageCells(35, TravelsEdge.East, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsDungeonLayout.PassageCells(35, TravelsEdge.East, 36));

        // The hub is built by code, not by the generator: codes in its row open nothing more.
        var coded = TravelsWorldTestData.TwoArmRows();
        coded[0][4] = 2;
        coded[0][5] = 3;
        var hub = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(coded)).Doorways
            .Where(static doorway => doorway.MapId == 1).ToList();
        Assert.Equal(4, hub.Count);
        Assert.All(hub, static doorway => Assert.Equal(TravelsDoorwayKind.HubOpening, doorway.Kind));
    }

    /// <summary>
    ///     A link value of 0 or less is none, as the engine reads it (it tests for a value above 0), and so is a value
    ///     past 37; a code outside 1 to 4 opens nothing, while code 4 opens the west edge even where no map lies beyond
    ///     it. Control: neither a zero link nor a bad code is a placement problem; only the value past 37 is.
    /// </summary>
    [Fact]
    public void LinkValuesAndCodes_FollowTheEngine()
    {
        var zero = TravelsWorldTestData.TwoArmRows();
        zero[18][0] = 0;
        var placed = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(zero));
        Assert.True(placed.IsPlaced);
        Assert.Null(TravelsDungeonLayout.Neighbor(placed.Graph.Dungeons[18], TravelsEdge.North));

        var past = TravelsWorldTestData.TwoArmRows();
        past[18][0] = 40;
        var refused = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(past));
        Assert.Equal(["map 19 names map 40 beyond its north edge, past the 37 maps the engine allocates"],
            refused.Problems);
        Assert.Null(TravelsDungeonLayout.Neighbor(refused.Graph.Dungeons[18], TravelsEdge.North));
        Assert.Equal(37, refused.Maps.Count);

        var badCode = TravelsWorldTestData.TwoArmRows();
        badCode[18][4] = 5;
        var noDoor = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(badCode));
        Assert.True(noDoor.IsPlaced);
        Assert.Equal([TravelsDoorwayKind.Return],
            noDoor.Doorways.Where(static doorway => doorway.MapId == 19).Select(static doorway => doorway.Kind));

        var west = TravelsWorldTestData.TwoArmRows();
        west[18][4] = 4;
        var opened = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(west));
        Assert.Equal(75, opened.Doorways.Count);
        Assert.Contains(
            new TravelsDoorway(19, TravelsDoorwayKind.Onward, TravelsEdge.West, 4, null, Cells(0, 17, 5, 1)),
            opened.Doorways);
    }

    /// <summary>
    ///     A link one side opens and the other does not is one-sided, and stops the passages from the hub there: map 5
    ///     with no return code leaves maps 5 to 19 unreached through passages while map 4 is still 3 away; the layout
    ///     still places (a doorway is no part of the edge rule).
    /// </summary>
    [Fact]
    public void AOneSidedLink_IsNotAPassage()
    {
        var rows = TravelsWorldTestData.TwoArmRows();
        rows[4][5] = -1;
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(rows));

        Assert.True(layout.IsPlaced);
        Assert.Equal(new TravelsMapLink(4, TravelsEdge.North, 5, true, TravelsLinkKind.OneSided),
            Assert.Single(layout.Links, static link => link.Kind == TravelsLinkKind.OneSided));
        Assert.Equal(35, layout.Links.Count(static link => link.Kind == TravelsLinkKind.Passage));
        Assert.Equal(3, layout.StepsFromHub(4));
        Assert.Null(layout.StepsFromHub(5));
        Assert.Null(layout.StepsFromHub(19));
    }

    /// <summary>
    ///     A one-way link is listed from the map it leaves and still places: map 21 no longer names map 2 beyond its
    ///     west edge, so the link from map 2 is not reciprocal.
    /// </summary>
    [Fact]
    public void AOneWayLink_IsListedFromTheMapItLeaves()
    {
        var rows = TravelsWorldTestData.TwoArmRows();
        rows[20][3] = -1;
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(rows));

        Assert.True(layout.IsPlaced);
        Assert.Equal(new TravelsMapLink(2, TravelsEdge.East, 21, false, TravelsLinkKind.NoDoorway),
            Assert.Single(layout.Links, static link => !link.Reciprocal));
    }

    /// <summary>
    ///     Each way a graph fails to place on one plane is named, in the order found: a link that reaches a placed map
    ///     from the wrong side (map 2 east to map 3, already north of it), two maps in one slot (map 20 north to map
    ///     22, where map 21 already lies), and maps no chain of links reaches (arm B cut off: 18 problems, 19 maps
    ///     placed).
    /// </summary>
    [Fact]
    public void Contradictions_AreNamed()
    {
        var conflict = TravelsWorldTestData.TwoArmRows();
        conflict[1][1] = 3;
        var wrongSide = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(conflict));
        Assert.False(wrongSide.IsPlaced);
        Assert.Equal(
            ["map 3, beyond map 2's east edge, would lie in slot (1, -1) but another link already put it in (0, -2)"],
            wrongSide.Problems);

        var overlap = TravelsWorldTestData.TwoArmRows();
        overlap[19][0] = 22;
        var shared = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(overlap));
        Assert.Equal(["map 22, beyond map 20's north edge, would share slot (1, -1) with map 21"], shared.Problems);

        var cut = TravelsWorldTestData.TwoArmRows();
        cut[0][1] = -1;
        cut[19][3] = -1;
        cut[1][1] = -1;
        cut[20][3] = -1;
        var unreached = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(cut));
        Assert.Equal(18, unreached.Problems.Count);
        Assert.Equal("no chain of links reaches map 20 from the hub (map 1), so the edge rule cannot place it",
            unreached.Problems[0]);
        Assert.Equal(19, unreached.Maps.Count);
        Assert.Null(unreached.Map(20));
        Assert.Equal(35, unreached.Links.Count);
    }

    /// <summary>The edge names and opposites, and the guards.</summary>
    [Fact]
    public void Edges_NameAndOppose()
    {
        Assert.Equal("north", TravelsDungeonLayout.Name(TravelsEdge.North));
        Assert.Equal("west", TravelsDungeonLayout.Name(TravelsEdge.West));
        Assert.Equal(TravelsEdge.South, TravelsDungeonLayout.Opposite(TravelsEdge.North));
        Assert.Equal(TravelsEdge.East, TravelsDungeonLayout.Opposite(TravelsEdge.West));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsDungeonLayout.Opposite((TravelsEdge)5));
        Assert.Throws<ArgumentNullException>(() => TravelsDungeonLayout.Build(null!));
    }

    private static TravelsCellRectangle Cells(int x, int y, int width, int height)
    {
        return new TravelsCellRectangle(x, y, width, height);
    }

    private static void AssertSlot(TravelsDungeonLayout layout, int id, int slotX, int slotY, int originX, int originY,
        int size)
    {
        var map = layout.Map(id);
        Assert.NotNull(map);
        Assert.Equal((slotX, slotY, originX, originY, size),
            (map.SlotX, map.SlotY, map.OriginX, map.OriginY, map.Size));
    }
}
