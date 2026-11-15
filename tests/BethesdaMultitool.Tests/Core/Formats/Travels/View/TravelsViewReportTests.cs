using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     The report beside a view area: whole lines, written by hand from the scenes of TRAVELS-3D S6 10 and the report's
///     own item list.
/// </summary>
public sealed class TravelsViewReportTests
{
    private const string StatusBars =
        "- three status bars: filled yellow rectangles 40 x 7 at (5, 130), (5, 138) and (5, 146), each with a red, " +
        "green or blue bar 5 rows tall from (6, 131), (6, 139) and (6, 147);";

    private const string DawnstarScreens =
        "- the game is showing its view, not its death screen, its camping screen or an overlay screen, each of which " +
        "replaces the whole frame.";

    private const string StormholdScreens =
        "- the game is showing its view, not its death screen or its camping screen, each of which replaces the whole " +
        "frame.";

    private const string StormholdMirror =
        "- the left side walls are the right side strips mirrored about the picture, as the phone's flip is taken to " +
        "work;";

    private const string DawnstarObjects = "- objects and monsters in view, anywhere in the view (not specified yet);";

    private const string DawnstarFurtherLayer = "- a further layer the game draws in some states (not specified yet);";

    private const string DawnstarState =
        "Player state: neither Blind nor Troll Thirst is applied. Blind draws no background (the black stays); Troll " +
        "Thirst fills it dark red (0xA00000) instead of the floor.";

    private const string StormholdState =
        "Player state: neither Blind nor Vampirism is applied. Blind draws no background (the black stays); Vampirism " +
        "fills it dark red (0xA00000) instead of the floor.";

    private static readonly IReadOnlyList<(int X, int Y)> CorridorCells =
        [(10, 10), (11, 10), (12, 10), (13, 10), (14, 10), (12, 11)];

    private static readonly IReadOnlyList<(int X, int Y)> LongCorridorCells =
    [
        (20, 5), (20, 6), (20, 7), (20, 8), (20, 9), (20, 10), (20, 11), (20, 12), (19, 7), (18, 7)
    ];

    private static readonly IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> NoLinks = [];

    private static readonly Dictionary<(int L, int F), TravelsCellBits> SideGateSamples = new()
    {
        [(0, 1)] = TravelsCellBits.Monster,
        [(1, 1)] = TravelsCellBits.Bag,
        [(-1, 2)] = TravelsCellBits.Gate,
        [(1, 2)] = TravelsCellBits.Person,
        [(-1, 3)] = TravelsCellBits.Rock,
        [(0, 3)] = TravelsCellBits.Rock,
        [(1, 3)] = TravelsCellBits.Rock
    };

    /// <summary>
    ///     Scene A at (10, 10) facing east: the first line, columns 0, 4 and 9, the Dawnstar layers, the status bars, the
    ///     player state and the screens line, each whole; 28 lines. The cell and facing come from the frame. Control:
    ///     Stormhold's lines (Vampirism, the mirror assumption, the screens line without the overlay screen) in a
    ///     Dawnstar report.
    /// </summary>
    [Fact]
    public void Report_Dawnstar_ALongCorridor()
    {
        var sampler = TravelsViewTestWorlds.Sampler(BethesdaGame.Dawnstar,
            new Dictionary<int, TravelsInteriorGrid> { [2] = TravelsViewTestWorlds.RockExcept(35, CorridorCells) },
            NoLinks);
        var frame = TravelsViewCompositor.Compose(TravelsViewTestPictures.For(TravelsViewGame.Dawnstar),
            (x, y) => sampler.Sample(2, x, y), 2, 10, 10, 2);
        var lines = TravelsViewReport.Lines(frame);

        Assert.Equal(28, lines.Length);
        Assert.Equal(
            "Dawnstar map 2, cell (10, 10), facing east: the view area of the game's screen, 176 x 156 pixels (x 0 to " +
            "175, y 0 to 155).", lines[0]);
        Assert.Equal(
            "Drawn: black, then five copies of floorIce.png at x 0, 36, 72, 108 and 144, then ten 18-pixel wall " +
            "columns from wallsi.png and gate.png (gates, at y 8); every pixel is copied from the game's pictures, " +
            "never scaled, blended or recolored.", lines[2]);
        Assert.Equal(
            "Column 0, x 0 to 17: wall piece 8 of wallsi.png, picture columns 158 to 175, from cell (11, 9) (L -1, " +
            "F 1, side face).", lines[3]);
        Assert.Equal("Column 4, x 72 to 89: nothing drawn; the background shows.", lines[7]);
        Assert.Equal(
            "Column 9, x 162 to 175: wall piece 7 of wallsi.png, picture columns 144 to 157, from cell (11, 11) (L 1, " +
            "F 1, side face).", lines[12]);
        Assert.Contains(DawnstarObjects, lines);
        Assert.Contains(DawnstarFurtherLayer, lines);
        Assert.Contains(StatusBars, lines);
        Assert.Contains(DawnstarState, lines);
        Assert.Contains(DawnstarScreens, lines);
        Assert.DoesNotContain(StormholdState, lines);
        Assert.DoesNotContain(StormholdMirror, lines);
        Assert.DoesNotContain(StormholdScreens, lines);
    }

    /// <summary>
    ///     Scene E, column 1: the side gate that draws nothing says so; column 0, a front gate, names its row y 8.
    ///     Control: a report that calls column 1 "picture columns 176 to 193".
    /// </summary>
    [Fact]
    public void Report_Dawnstar_ASideGate()
    {
        var frame = TravelsViewCompositor.Compose(TravelsViewTestPictures.For(TravelsViewGame.Dawnstar),
            TravelsViewTestWorlds.Window(SideGateSamples), 7, 0, 0, 1);
        var lines = TravelsViewReport.Lines(frame);
        Assert.Equal(
            "Column 1, x 18 to 35: gate piece 9 of gate.png, which has no column 176 (it is 90 wide): nothing is " +
            "drawn and the cells behind it stay hidden; from cell (-1, -2) (L -1, F 2, side face).", lines[4]);
        Assert.Equal(
            "Column 0, x 0 to 17: gate piece 1 of gate.png at y 8, picture columns 0 to 17, from cell (-1, -2) " +
            "(L -1, F 2, front face).", lines[3]);
    }

    /// <summary>
    ///     Stormhold scene 4 at (20, 5) facing south, column 0: a mirrored strip reads down; item 3 names no gate
    ///     picture; the mirror assumption and Stormhold's screens line are present; 27 lines. Control: "143 to 160".
    /// </summary>
    [Fact]
    public void Report_Stormhold_MirroredStrip()
    {
        var sampler = TravelsViewTestWorlds.Sampler(BethesdaGame.Stormhold,
            new Dictionary<int, TravelsInteriorGrid> { [2] = TravelsViewTestWorlds.RockExcept(35, LongCorridorCells) },
            NoLinks);
        var frame = TravelsViewCompositor.Compose(TravelsViewTestPictures.For(TravelsViewGame.Stormhold),
            (x, y) => sampler.Sample(2, x, y), 2, 20, 5, 3);
        var lines = TravelsViewReport.Lines(frame);

        Assert.Equal(27, lines.Length);
        Assert.Equal(
            "Drawn: black, then five copies of floor3.png at x 0, 36, 72, 108 and 144, then ten 18-pixel wall " +
            "columns from newwallsnok.png; every pixel is copied from the game's pictures, never scaled, blended or " +
            "recolored.", lines[2]);
        Assert.Equal(
            "Column 0, x 0 to 17: wall piece 8 of newwallsnok.png, picture columns 143 down to 126, from cell (21, 6) " +
            "(L -1, F 1, side face).", lines[3]);
        Assert.Contains(StormholdMirror, lines);
        Assert.Contains(StormholdState, lines);
        Assert.Contains(StormholdScreens, lines);
        Assert.DoesNotContain(DawnstarFurtherLayer, lines);
    }
}
