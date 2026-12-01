using System.Numerics;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The snap of a free 3D eye to the nearest place the game puts a player (<see cref="TravelsGameSnap" />; design
///     d20 D16), on small synthetic scenes. Canonical eyes facing north stand at (144 u + 72, 144 v + 119) and facing
///     east at (144 u + 25, 144 v + 72), u and v the scene cell; every expected cell below is worked by hand from those.
/// </summary>
public sealed class TravelsGameSnapTests
{
    private static readonly Vector3 North = new(0, 0, -1);

    /// <summary>
    ///     An eye at (360, 298), in cell (2, 2)'s front 47 units, takes the cell ahead, (2, 1), whose canonical eye is
    ///     35 units away against 109 for (2, 2); the canonical eye of (2, 2),
    ///     (360, 407), takes (2, 2) itself (the snap is idempotent). Control: a rule that took the cell holding the eye
    ///     gives (2, 2) for the first eye.
    /// </summary>
    [Fact]
    public void Nearest_TakesTheCellWhoseCanonicalEyeIsNearest()
    {
        var parts = new[] { new TravelsSnapPart(1, 0, 0, 5) };
        var open = Cells((2, 1), (2, 2));

        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 2, 1, 1),
            TravelsGameSnap.Nearest(parts, new Vector3(360, 100, 298), North, open));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 2, 2, 1),
            TravelsGameSnap.Nearest(parts, new Vector3(360, 100, 407), North, open));
    }

    /// <summary>
    ///     The corner case: the eye at (288.5, 288.5), the front west corner of (2, 2), facing north, with the cell ahead
    ///     (2, 1) rock: (1, 1), diagonally ahead, has its canonical eye (216, 263) 76.9 units away, against 138.4 for the
    ///     eye's own cell (360, 407) and 138.9 for (1, 2) at (216, 407). Control that must fail: a rule that prefers the
    ///     eye's own cell when it is usable gives (2, 2).
    /// </summary>
    [Fact]
    public void Nearest_CanTakeADiagonalCellPastARockCorner()
    {
        var parts = new[] { new TravelsSnapPart(1, 0, 0, 5) };
        var open = Cells((2, 2), (1, 1), (1, 2));

        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 1, 1, 1),
            TravelsGameSnap.Nearest(parts, new Vector3(288.5f, 100, 288.5f), North, open));
    }

    /// <summary>
    ///     The facing is the nearest of the four by the level direction, a 45-degree tie going to north or south: (1, 0, -1)
    ///     faces north, (1, 0, -0.5) east; facing east the canonical eye of (2, 2) is (313, 360), so an eye there takes
    ///     (2, 2) facing 2. Control: a facing rule with the tie going east gives facing 2 for the first.
    /// </summary>
    [Fact]
    public void Nearest_TakesTheNearestFacing()
    {
        var parts = new[] { new TravelsSnapPart(1, 0, 0, 5) };
        var open = Cells((2, 2));

        Assert.Equal<int?>(1,
            TravelsGameSnap.Nearest(parts, new Vector3(360, 100, 407), new Vector3(1, 0, -1), open)?.Facing);
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 2, 2, 2),
            TravelsGameSnap.Nearest(parts, new Vector3(313, 100, 360), new Vector3(1, 0, -0.5f), open));
    }

    /// <summary>
    ///     Ties go to the earlier part: map 1 at (0, 0) and map 2 at (3, 0), an eye at (432, 119) halfway between map 1's
    ///     (2, 0) at (360, 119) and map 2's (0, 0) at (504, 119) takes map 1's. A scene cell an earlier part covers is
    ///     skipped in a later one: map 1 (2 x 2 at (0, 0), nothing usable) covers map 2's (0, 0) to (1, 1) when map 2
    ///     (3 x 3) also stands at (0, 0), so the canonical eye of (0, 0) takes map 2's (2, 0) (288 units), which ties
    ///     with (0, 2) and wins by its lower row. Controls that must fail: the later part winning the tie gives map 2's
    ///     (0, 0); a snap that ignored the earlier part's claim gives map 2's (0, 0) for the second eye.
    /// </summary>
    [Fact]
    public void Nearest_TiesGoToTheEarlierPart_AndClaimedCellsAreSkipped()
    {
        var all = new Func<int, int, int, bool>(static (_, _, _) => true);
        var beside = new[] { new TravelsSnapPart(1, 0, 0, 3), new TravelsSnapPart(2, 3, 0, 3) };
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 2, 0, 1),
            TravelsGameSnap.Nearest(beside, new Vector3(432, 100, 119), North, all));

        var over = new[] { new TravelsSnapPart(1, 0, 0, 2), new TravelsSnapPart(2, 0, 0, 3) };
        var onlyMapTwo = new Func<int, int, int, bool>(static (mapId, _, _) => mapId == 2);
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(2, 2, 0, 1),
            TravelsGameSnap.Nearest(over, new Vector3(72, 100, 119), North, onlyMapTwo));
    }

    /// <summary>
    ///     No place: a non-finite eye, or no usable cell in any part. Control: the same scene with one usable cell gives
    ///     that cell.
    /// </summary>
    [Fact]
    public void Nearest_IsNullWithoutAFiniteEyeOrAUsableCell()
    {
        var parts = new[] { new TravelsSnapPart(1, 0, 0, 5) };
        var none = new Func<int, int, int, bool>(static (_, _, _) => false);

        Assert.Null(TravelsGameSnap.Nearest(parts, new Vector3(float.NaN, 100, 0), North, Cells((2, 2))));
        Assert.Null(TravelsGameSnap.Nearest(parts, new Vector3(360, 100, 407), North, none));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 2, 2, 1),
            TravelsGameSnap.Nearest(parts, new Vector3(0, 100, 0), North, Cells((2, 2))));
    }

    /// <summary>A usable test that accepts exactly the given cells of map 1.</summary>
    private static Func<int, int, int, bool> Cells(params (int X, int Y)[] cells)
    {
        var set = new HashSet<(int, int)>(cells);
        return (mapId, x, y) => mapId == 1 && set.Contains((x, y));
    }
}
