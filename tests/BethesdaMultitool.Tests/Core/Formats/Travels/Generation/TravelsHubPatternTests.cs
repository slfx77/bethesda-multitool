using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     <see cref="TravelsHubPattern" />: each game's hub against the 19 text rows of the written specification, which
///     its writer derived from the same rules the port's data holds (two representations of one specification meet
///     here), and the rule checks with deliberately wrong rules.
/// </summary>
public sealed class TravelsHubPatternTests
{
    // Dawnstar: Confirmed against the game's own generator (run of 2026-11-15): 19 of 19 rows equal the game's grid,
    // five people cells. Stormhold: From the written rules (two independent readings and a third derivation). Not
    // compared with the game. Retained record: docs/formats/reference/travels-mobile.md, section 'Stormhold and
    // Dawnstar: generated interiors'. Dated pointer: TRAVELS-3D/spec/S4-town.md 1.4 and 2.4, 2026-11-15. A and S are
    // arrival cells and V the Warden's cell, all open in a new session. The literals are declared above the two
    // normalized fields because static field initializers run in textual order.
    private static readonly string[] DawnstarHubText =
    [
        "#########.#########",
        "#########.#########",
        "#########.#########",
        "#########.#########",
        "####...........####",
        "####.##.#.####.####",
        "####....#.##PA.####",
        "####.##P#.####.####",
        "####.###...#P#.####",
        ".........S.........",
        "####.###...###.####",
        "####..P##.####.####",
        "####.####.#.P#.####",
        "####.####.#.##.####",
        "####...........####",
        "#########.#########",
        "#########.#########",
        "#########.#########",
        "#########.#########"
    ];

    private static readonly string[] StormholdHubText =
    [
        "#########.#########",
        "#########.#########",
        "#######P#.#########",
        "#######...##P######",
        "#########....######",
        "#########.#########",
        "#########.#########",
        "###P.####.#####P.##",
        "####.###...#####.##",
        ".........V.........",
        "########.S.########",
        "#########.#########",
        "#########.#########",
        "######P##.##P######",
        "######......A######",
        "#########.#########",
        "#########.#########",
        "#########.#########",
        "#########.#########"
    ];

    /// <summary>Dawnstar's hub rows, the legend letters read as open.</summary>
    internal static readonly string[] DawnstarHubRows = TravelsGridText.Normalize(DawnstarHubText);

    /// <summary>Stormhold's hub rows, the legend letters read as open.</summary>
    internal static readonly string[] StormholdHubRows = TravelsGridText.Normalize(StormholdHubText);

    /// <summary>
    ///     Dawnstar's town is the specification's 19 rows: 90 cells not rock, 5 of them people, 271 rock. Control: any
    ///     wrong cell; Stormhold's pattern.
    /// </summary>
    [Fact]
    public void Dawnstar_IsTheNineteenRowsOfTheSpecification()
    {
        var hub = TravelsHubPattern.For(BethesdaGame.Dawnstar);

        Assert.NotNull(hub.Grid);
        Assert.Equal(DawnstarHubRows, TravelsGridText.Rows(hub.Grid));
        Assert.Equal(90, 361 - hub.Grid.Count(TravelsCellBits.Rock));
        Assert.Equal(5, hub.Grid.Count(TravelsCellBits.Person));
        Assert.Equal(271, hub.Grid.Count(TravelsCellBits.Rock));
        Assert.Equal(TravelsDungeonLayout.HubId, hub.MapId);
        Assert.Empty(hub.Rooms);
        Assert.Null(hub.Special);
        Assert.Equal(new TravelsInteriorProvenance("dawnstar.hub.1", null, 0, 0, null), hub.Provenance);
    }

    /// <summary>
    ///     Stormhold's camp is the specification's 19 rows: 62 not rock, 6 people, 299 rock; the Warden's cell (9, 9) is
    ///     open in a new session. Built from the written rules only, not compared with the game (a consistency check
    ///     against the specification). Control: a port that marks the seventh person.
    /// </summary>
    [Fact]
    public void Stormhold_IsTheNineteenRowsOfTheSpecification()
    {
        var hub = TravelsHubPattern.For(BethesdaGame.Stormhold);

        Assert.NotNull(hub.Grid);
        Assert.Equal(StormholdHubRows, TravelsGridText.Rows(hub.Grid));
        Assert.Equal(62, 361 - hub.Grid.Count(TravelsCellBits.Rock));
        Assert.Equal(6, hub.Grid.Count(TravelsCellBits.Person));
        Assert.Equal(299, hub.Grid.Count(TravelsCellBits.Rock));
        Assert.Equal(TravelsCellBits.Open, hub.Grid[9, 9]);
        Assert.Equal(new TravelsInteriorProvenance("stormhold.hub.1", null, 0, 0, null), hub.Provenance);
    }

    /// <summary>
    ///     The cells the specification names as controls. Control: an east-west mirror moves (7, 5) to (11, 5) in
    ///     Dawnstar and (12, 3) to (6, 3) in Stormhold, both rock; a transpose puts (13, 6) on (6, 13) and (12, 14) on
    ///     (14, 12), both rock. Dawnstar's arrival cell alone would not catch its mirror, so it is not the control.
    /// </summary>
    [Fact]
    public void Hubs_AreNeitherMirroredNorTransposed()
    {
        var dawnstar = TravelsHubPattern.For(BethesdaGame.Dawnstar).Grid;
        var stormhold = TravelsHubPattern.For(BethesdaGame.Stormhold).Grid;
        Assert.NotNull(dawnstar);
        Assert.NotNull(stormhold);

        Assert.Equal(TravelsCellBits.Open, dawnstar[7, 5]);
        Assert.Equal(TravelsCellBits.Rock, dawnstar[11, 5]);
        Assert.Equal(TravelsCellBits.Person, dawnstar[12, 6]);
        Assert.Equal(TravelsCellBits.Open, dawnstar[6, 6]);
        Assert.Equal(TravelsCellBits.Open, dawnstar[13, 6]);
        Assert.Equal(TravelsCellBits.Rock, dawnstar[6, 13]);
        Assert.Equal(TravelsCellBits.Person, stormhold[12, 3]);
        Assert.Equal(TravelsCellBits.Rock, stormhold[6, 3]);
        Assert.Equal(TravelsCellBits.Open, stormhold[12, 14]);
        Assert.Equal(TravelsCellBits.Rock, stormhold[14, 12]);
    }

    /// <summary>
    ///     Exactly four edge cells are open in each hub, the ends of row 9 and column 9. Control: a pattern shifted by
    ///     one cell.
    /// </summary>
    [Fact]
    public void Hubs_OpenTheMiddleOfEveryEdge()
    {
        foreach (var game in new[] { BethesdaGame.Dawnstar, BethesdaGame.Stormhold })
        {
            var grid = TravelsHubPattern.For(game).Grid;
            Assert.NotNull(grid);
            for (var along = 0; along < TravelsHubPattern.Size; along++)
            {
                var middle = along == 9;
                Assert.Equal(middle, !grid.IsRock(along, 0));
                Assert.Equal(middle, !grid.IsRock(along, 18));
                Assert.Equal(middle, !grid.IsRock(0, along));
                Assert.Equal(middle, !grid.IsRock(18, along));
            }
        }
    }

    /// <summary>
    ///     A rule that misses its stated row count, marks a person on rock, names a cell outside the grid, or states 18
    ///     row counts is refused with its own message. Control: a build that does not validate.
    /// </summary>
    [Fact]
    public void Build_RefusesARuleThatMissesItsStatedCounts()
    {
        var rule = TravelsHubPattern.DawnstarRule;

        var count = Assert.Throws<InvalidOperationException>(() =>
            TravelsHubPattern.Build(rule with { NotRockPerRow = rule.NotRockPerRow.SetItem(5, 5) }));
        Assert.Equal(
            "The hub rule dawnstar.hub.1 builds 4 cells that are not rock in row 5; its stated count is 5.",
            count.Message);

        var person = Assert.Throws<InvalidOperationException>(() =>
            TravelsHubPattern.Build(rule with { People = [new TravelsCell(0, 0)] }));
        Assert.Equal("The hub rule dawnstar.hub.1 marks a person at (0, 0), which its pattern leaves as rock.",
            person.Message);

        var outside = Assert.Throws<InvalidOperationException>(() =>
            TravelsHubPattern.Build(rule with { Open = rule.Open.Add(new TravelsCellRectangle(18, 9, 2, 1)) }));
        Assert.Equal("The hub rule dawnstar.hub.1 names a cell outside the 19 x 19 grid.", outside.Message);

        var rows = Assert.Throws<InvalidOperationException>(() =>
            TravelsHubPattern.Build(rule with { NotRockPerRow = rule.NotRockPerRow.RemoveAt(18) }));
        Assert.Equal("The hub rule dawnstar.hub.1 states 18 row counts; the grid has 19 rows.", rows.Message);
    }

    /// <summary>Another game is refused. Control: a default hub.</summary>
    [Fact]
    public void For_RefusesAnotherGame()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsHubPattern.For(BethesdaGame.OblivionMobile));
    }
}
