using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Pins GAME.EXE's start drop (sub_2ba21, docs/formats/battlespire-game-exe-walk-20261010.md section 1) on synthetic
///     triangles in GAME.EXE's frame (world units, y DOWN): a vertical segment from 64 above the marker to 1,024 below it,
///     every face from either side, the topmost hit (smallest y) below the 10,000 sentinel, truncated toward zero, else the
///     marker's y. Each expected value follows from the read constants; each test names the reading it refutes.
/// </summary>
public sealed class BattlespireStartDropTests
{
    /// <summary>
    ///     The feet stand on the TOPMOST surface in the window, even one above the marker: with floors 60 above (y -60) and
    ///     10 below (y 10) a marker at y 0 drops to -60, not to the first surface at or below it (10) or the nearest (10);
    ///     with floors 80 and 400 below it (y -20 and 300 under a marker at -100) the feet take -20, and each floor is hit once.
    /// </summary>
    [Fact]
    public void Feet_StandOnTheTopmostSurfaceInTheWindow()
    {
        var above = BattlespireStartDrop.Drop([.. Floor(-60), .. Floor(10)], new Bs6Vector(3, 0, -5));
        var below = BattlespireStartDrop.Drop([.. Floor(-20), .. Floor(300)], new Bs6Vector(3, -100, -5));

        Assert.Equal(-60, above.Feet);
        Assert.Equal<double?>(-60d, above.Surface);
        Assert.Equal(2, above.Hits);
        Assert.Equal(-20, below.Feet);
        Assert.Equal<double?>(-20d, below.Surface);
        Assert.Equal(2, below.Hits);
        Assert.True(below.Hit);
    }

    /// <summary>
    ///     The window opens 64 above the marker and excludes its end: a surface 65 above is ignored, one exactly 64 above is
    ///     ignored too (the verifier's BARCKIN hit at y - 64, which GAME.EXE ignores), one 63 above is taken (an up-window of
    ///     65 or 128 scores 705 and 650 of 707 against the game, verifier v04).
    /// </summary>
    [Fact]
    public void Window_IgnoresSurfaces64OrMoreAbove_AndTakesOne63Above()
    {
        var marker = new Bs6Vector(3, 0, -5);

        Assert.Equal(500, BattlespireStartDrop.Drop([.. Floor(-65), .. Floor(500)], marker).Feet);
        Assert.Equal(500, BattlespireStartDrop.Drop([.. Floor(-64), .. Floor(500)], marker).Feet);
        Assert.Equal(-63, BattlespireStartDrop.Drop([.. Floor(-63), .. Floor(500)], marker).Feet);
    }

    /// <summary>
    ///     Nothing in the window leaves the feet at the marker's own y: floors exactly 1,024 below (the window's open end) and
    ///     2,000 below, or no triangle at all (dropping to the first surface found at any depth would give 1,031).
    /// </summary>
    [Fact]
    public void NothingInTheWindow_LeavesTheFeetAtTheMarker()
    {
        var marker = new Bs6Vector(3, 7, -5);

        var far = BattlespireStartDrop.Drop([.. Floor(1031), .. Floor(2007)], marker);
        var none = BattlespireStartDrop.Drop([], marker);

        Assert.Equal(7, far.Feet);
        Assert.Null(far.Surface);
        Assert.Equal(0, far.Hits);
        Assert.False(far.Hit);
        Assert.Equal(7, none.Feet);
        Assert.False(none.Hit);
    }

    /// <summary>
    ///     A hit between whole units truncates toward zero, as frndint under GAME.EXE's chop control word does: a slope at
    ///     10.75 below a marker gives 10, one at 10.75 above it (y -10.75) gives -10; rounding would give 11 and -11, the
    ///     floor 10 and -11 (verifier v04: truncation 51 of the 51 non-integer hits, rounding 28, the floor 28).
    /// </summary>
    [Fact]
    public void NonIntegerHits_TruncateTowardZero()
    {
        var marker = new Bs6Vector(1, 0, 1);
        (Vector3, Vector3, Vector3)[] down = [(new Vector3(0, 10, 0), new Vector3(4, 10, 0), new Vector3(0, 13, 4))];
        (Vector3, Vector3, Vector3)[] up = [(new Vector3(0, -10, 0), new Vector3(4, -10, 0), new Vector3(0, -13, 4))];

        var below = BattlespireStartDrop.Drop(down, marker);
        var above = BattlespireStartDrop.Drop(up, marker);

        Assert.Equal<double?>(10.75, below.Surface);
        Assert.Equal(10, below.Feet);
        Assert.Equal<double?>(-10.75, above.Surface);
        Assert.Equal(-10, above.Feet);
    }

    /// <summary>
    ///     The sentinel: a surface at or below y 10,000 never beats GAME.EXE's initial best (0x2BA86), so a marker at 9,500
    ///     over a floor at 10,100 keeps its own y (without the sentinel it would drop to 10,100; INSHOP's start, at 18,761, is
    ///     the retail case); a floor at 9,999 is taken.
    /// </summary>
    [Fact]
    public void Sentinel_IgnoresSurfacesAt10000OrBelow()
    {
        var marker = new Bs6Vector(3, 9500, -5);

        Assert.Equal(9500, BattlespireStartDrop.Drop(Floor(10_100), marker).Feet);
        Assert.Equal(9500, BattlespireStartDrop.Drop(Floor(10_000), marker).Feet);
        Assert.Equal(9999, BattlespireStartDrop.Drop(Floor(9999), marker).Feet);
    }

    /// <summary>
    ///     Faces count from either side (the plane test is a sign change): a floor wound the other way is hit; a line through
    ///     a triangle's edge hits it (edges are inside); a triangle with no area or a vertical one, whose normal has no
    ///     vertical component, is skipped, leaving the feet at the marker.
    /// </summary>
    [Fact]
    public void BothFacesCount_EdgesAreInside_AndFlatOrVerticalFacesAreSkipped()
    {
        var marker = new Bs6Vector(3, -100, -5);
        (Vector3, Vector3, Vector3)[] reversed =
            [(new Vector3(-10, -20, -10), new Vector3(10, -20, 10), new Vector3(10, -20, -10))];
        (Vector3, Vector3, Vector3)[] edge =
            [(new Vector3(3, -30, -10), new Vector3(3, -30, 10), new Vector3(20, -30, 0))];
        (Vector3, Vector3, Vector3)[] degenerate =
            [(new Vector3(0, -20, 0), new Vector3(5, -20, -10), new Vector3(10, -20, -20))];
        (Vector3, Vector3, Vector3)[] vertical =
            [(new Vector3(-10, -50, -5), new Vector3(10, -50, -5), new Vector3(0, 50, -5))];

        Assert.Equal(-20, BattlespireStartDrop.Drop(reversed, marker).Feet);
        Assert.Equal(-30, BattlespireStartDrop.Drop(edge, marker).Feet);
        Assert.Equal(-100, BattlespireStartDrop.Drop(degenerate, marker).Feet);
        Assert.Equal(-100, BattlespireStartDrop.Drop(vertical, marker).Feet);
    }

    /// <summary>
    ///     The feet truncate the EXACT height: a computed height within 1e-4 of a whole unit counts as that unit
    ///     (51.99999999999992, the verifier's float64 value on L2's floor at 52, gives 52, where plain truncation gives 51),
    ///     and only then truncates toward zero; 51.9998 is a real fraction and gives 51.
    /// </summary>
    [Theory]
    [InlineData(51.99999999999992, 52)]
    [InlineData(-34.99999999999999, -35)]
    [InlineData(-159.99999999999997, -160)]
    [InlineData(1e-5, 0)]
    [InlineData(-1e-5, 0)]
    [InlineData(51.9998, 51)]
    [InlineData(-35.5, -35)]
    [InlineData(10.75, 10)]
    public void Feet_TruncateTheExactHeight(double surface, int feet)
    {
        Assert.Equal(feet, BattlespireStartDrop.Feet(surface));
    }

    /// <summary>A level floor at y as two triangles over x, z in [-10, 10], split on the (-10, -10)-(10, 10) diagonal.</summary>
    private static (Vector3, Vector3, Vector3)[] Floor(float y)
    {
        var a = new Vector3(-10, y, -10);
        var b = new Vector3(10, y, -10);
        var c = new Vector3(10, y, 10);
        var d = new Vector3(-10, y, 10);
        return [(a, b, c), (a, c, d)];
    }
}
