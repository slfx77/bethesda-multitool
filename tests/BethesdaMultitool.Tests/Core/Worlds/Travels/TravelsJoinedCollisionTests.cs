using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The walk collision of a map's scene with the maps beyond its passages
///     (<see cref="TravelsJoinedCollision" />, TRAVELS-3D D6; design d20 D17), over two hand grids that touch flush
///     and two that overlap at a corner.
/// </summary>
/// <remarks>
///     <para>
///         <b>A</b>: 3 x 3, all rock but (2, 1) (byte 3 x 2 + 1 = 7), at world (0, 0, 0), walls 100 high, so X 0 to
///         432. <b>B</b>: 3 x 3, open (0, 1) and (1, 1) (bytes 1 and 4), at (432, 0, 0) (flush east of A: 3 x 144 =
///         432), walls 120 high, so X 432 to 864. A body's corners lie 24 units out
///         (<see cref="TravelsGridCollision.BodyRadius" />); a cell is <c>floor((x - origin) / 144)</c>.
///     </para>
/// </remarks>
public sealed class TravelsJoinedCollisionTests
{
    private static readonly byte[] ACells = [1, 1, 1, 1, 1, 1, 1, 0, 1];

    private static readonly byte[] BCells = [1, 0, 1, 1, 0, 1, 1, 1, 1];

    // Nine open cells (value 0 is open floor).
    private static readonly byte[] AllOpen = [0, 0, 0, 0, 0, 0, 0, 0, 0];

    // All open but (0, 0) (byte 3 x 0 + 0 = 0), rock.
    private static readonly byte[] RockAtOrigin = [1, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>
    ///     The joined bounds are (0, 0, 0) to (864, 120, 432); X 432 belongs to B, 431.5 to A, 864 to none
    ///     (half open). From (360, 50, 216), the middle of A's (2, 1): a move of (144, 0, 0) is taken whole (the
    ///     corners at X 480 and 528 lie in B's column 0, Z 192 and 240 in its row 1: (0, 1), open), and so is
    ///     (288, 0, 0) (X 624 and 672: column 1, (1, 1), open). From (504, 50, 216), a move of (0, 0, -144) is
    ///     refused (Z 48 and 96: row 0, B's (0, 0), rock; the X-only slide moves 0). A body at (430, 216) stands
    ///     clear across the seam (X 406 in A's column 2, X 454 in B's column 0). The ground at (504, 50, 216) is 0
    ///     and at (504, 50, 72) none (rock); the ceiling is 120 over B and 100 over A. Controls that must fail: A's
    ///     own collision refuses the first move and the body at (430, 216); B placed one cell south, at
    ///     (432, 0, 144), refuses the first move (its row 0 there is rock), so a wrongly shifted neighbor is caught.
    /// </summary>
    [Fact]
    public void Joined_CrossesFlushParts_AndKeepsEachPartsCeiling()
    {
        var token = TestContext.Current.CancellationToken;
        var a = new TravelsGridCollision(new TravelsInteriorGrid(3, ACells), Vector3.Zero, 100);
        var b = new TravelsGridCollision(new TravelsInteriorGrid(3, BCells), new Vector3(432, 0, 0), 120);
        List<TravelsGridCollision> parts = [a, b];
        var joined = new TravelsJoinedCollision(parts);

        Assert.Equal(Vector3.Zero, joined.Bounds.Minimum);
        Assert.Equal(new Vector3(864, 120, 432), joined.Bounds.Maximum);
        Assert.Equal(2, joined.Parts.Count);
        Assert.Same(b, joined.PartAt(432, 216));
        Assert.Same(a, joined.PartAt(431.5f, 216));
        Assert.Null(joined.PartAt(864, 216));

        var inA = new Vector3(360, 50, 216);
        Assert.Equal(new Vector3(144, 0, 0),
            joined.ResolveHorizontal(inA, new Vector3(144, 0, 0), Vector3.UnitY, token));
        Assert.Equal(new Vector3(288, 0, 0),
            joined.ResolveHorizontal(inA, new Vector3(288, 0, 0), Vector3.UnitY, token));
        var inB = new Vector3(504, 50, 216);
        Assert.Equal(Vector3.Zero, joined.ResolveHorizontal(inB, new Vector3(0, 0, -144), Vector3.UnitY, token));
        Assert.True(joined.IsClear(430, 216));
        Assert.Equal(0f, joined.SampleGround(inB, Vector3.UnitY, token));
        Assert.Null(joined.SampleGround(new Vector3(504, 50, 72), Vector3.UnitY, token));
        Assert.Equal(120f, joined.SampleCeiling(inB, Vector3.UnitY, token));
        Assert.Equal(100f, joined.SampleCeiling(inA, Vector3.UnitY, token));

        Assert.Equal(Vector3.Zero, a.ResolveHorizontal(inA, new Vector3(144, 0, 0), Vector3.UnitY, token));
        Assert.False(a.IsClear(430, 216));
        var south = new TravelsGridCollision(new TravelsInteriorGrid(3, BCells), new Vector3(432, 0, 144), 120);
        List<TravelsGridCollision> shifted = [a, south];
        Assert.Equal(Vector3.Zero, new TravelsJoinedCollision(shifted)
            .ResolveHorizontal(inA, new Vector3(144, 0, 0), Vector3.UnitY, token));
    }

    /// <summary>
    ///     Design d20 D17: a point two joined parts hold is no place to stand. <b>A</b>: 3 x 3 all open at
    ///     (0, 0, 0), walls 100 high (X and Z 0 to 432); <b>B</b>: 3 x 3 all open at (288, 0, 288), walls 120 high (X
    ///     and Z 288 to 720), so A's (2, 2) and B's (0, 0) are one square, X and Z 288 to 432. A body at (216, 216)
    ///     stands clear (A only); at (360, 216) too (its corners at Z 192 and 240 lie north of B, in A's (2, 1)); at
    ///     (360, 360) not (every corner lies in both parts); at (504, 504) it does (B only, its (1, 1)). From
    ///     (216, 50, 216) a move of (144, 0, 144) is refused whole and its X slide taken: (144, 0, 0). The ground and
    ///     the ceiling still read the first part: <see cref="TravelsJoinedCollision.PartAt" /> at (360, 360) is A, and
    ///     the ceiling at (360, 50, 360) is A's 100. The two holders are counted by their bounds, rock included: with
    ///     <b>B'</b>, B with its (0, 0) rock, A and B' still refuse the body at (360, 360), though only A's cell there is
    ///     walkable. Controls that must fail, production code only: each part alone admits the same body at (360, 360)
    ///     (A's (2, 2) and B's (0, 0) are open), so only the overlap refuses it; the committed rule, which read the first
    ///     part that holds a corner, admitted it as A alone does, with B and with B'; and a rule that counted only the
    ///     holders whose cell is walkable would find one, A, under each corner with B' and admit the body there.
    /// </summary>
    [Fact]
    public void Joined_RefusesAPointTwoPartsHold()
    {
        var token = TestContext.Current.CancellationToken;
        var a = new TravelsGridCollision(new TravelsInteriorGrid(3, AllOpen), Vector3.Zero, 100);
        var b = new TravelsGridCollision(new TravelsInteriorGrid(3, AllOpen), new Vector3(288, 0, 288), 120);
        List<TravelsGridCollision> parts = [a, b];
        var joined = new TravelsJoinedCollision(parts);

        Assert.True(joined.IsClear(216, 216));
        Assert.True(joined.IsClear(360, 216));
        Assert.False(joined.IsClear(360, 360));
        Assert.True(joined.IsClear(504, 504));
        Assert.Equal(new Vector3(144, 0, 0),
            joined.ResolveHorizontal(new Vector3(216, 50, 216), new Vector3(144, 0, 144), Vector3.UnitY, token));
        Assert.Same(a, joined.PartAt(360, 360));
        Assert.Equal(100f, joined.SampleCeiling(new Vector3(360, 50, 360), Vector3.UnitY, token));

        var rockB = new TravelsGridCollision(new TravelsInteriorGrid(3, RockAtOrigin), new Vector3(288, 0, 288), 120);
        List<TravelsGridCollision> withRock = [a, rockB];
        Assert.False(new TravelsJoinedCollision(withRock).IsClear(360, 360));

        List<TravelsGridCollision> onlyA = [a];
        List<TravelsGridCollision> onlyB = [b];
        Assert.True(new TravelsJoinedCollision(onlyA).IsClear(360, 360));
        Assert.True(new TravelsJoinedCollision(onlyB).IsClear(360, 360));
    }

    /// <summary>
    ///     An empty list is refused with <see cref="ArgumentException" />; a null list and a null part with
    ///     <see cref="ArgumentNullException" />.
    /// </summary>
    [Fact]
    public void Joined_RefusesNoPart()
    {
        Assert.Throws<ArgumentException>(() => new TravelsJoinedCollision(Array.Empty<TravelsGridCollision>()));
        Assert.Throws<ArgumentNullException>(() => new TravelsJoinedCollision(null!));
        var withNull = new TravelsGridCollision[1];
        Assert.Throws<ArgumentNullException>(() => new TravelsJoinedCollision(withNull));
    }
}
