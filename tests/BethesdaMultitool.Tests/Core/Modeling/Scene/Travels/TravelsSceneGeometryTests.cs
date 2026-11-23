using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Xunit;
using Xunit.Sdk;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The quads of a map model against lists worked out by hand from the rule (a 3 x 3 grid and a 1 x 1 grid), the
///     fronting and closure of every vertical quad, and the passage rule's reads past the edge.
/// </summary>
/// <remarks>
///     <para>
///         <b>Fixture G</b> (3 x 3, bytes in the engine's order 3 x + y): 1, 0, 1, 0, 32, 8, 1, 1, 1, that is open
///         (0, 1), (1, 0), (1, 1) a person's cell and (1, 2) the special cell; every other cell rock. Outside O: (1, -1)
///         open, (1, -2) gate, (-1, 1) open, (-2, 1) open, (1, 3) rock; any other cell fails the test. Metrics M: wall
///         height 100, wall tile 36 (repeat 4, a count), closing tile 18 (repeat 8), gate from Y 10 to 90 with a
///         72-texel tile (repeat 2); floors and ceilings u 0 to 3.
///     </para>
/// </remarks>
public sealed class TravelsSceneGeometryTests
{
    private static readonly byte[] FixtureCells = [1, 0, 1, 0, 32, 8, 1, 1, 1];

    // G'[x, y] = G[2 - x, y].
    private static readonly byte[] MirroredCells = [1, 1, 1, 0, 32, 8, 1, 0, 1];

    // G[y, x]: byte 3 x + y of the transposed grid is byte 3 y + x of G.
    private static readonly byte[] TransposedCells = [1, 0, 1, 0, 32, 1, 1, 8, 1];

    private static readonly byte[] AllRockCells = [1, 1, 1, 1];

    private static readonly byte[] OneOpenCell = [0];

    private static readonly (int X, int Y)[] FixtureCalls = [(-1, 1), (-2, 1), (1, -1), (1, -2), (1, 3)];

    private static readonly (int X, int Y)[] PassageCalls =
        [(0, -1), (0, -2), (1, 0), (0, 1), (0, 2), (-1, 0), (-2, 0)];

    private static readonly string[] MissingWestSide = ["(0, 1) West"];

    // The four sides and their steps, x east and y south.
    private static readonly (TravelsEdge Side, int Dx, int Dy)[] Sides =
    [
        (TravelsEdge.North, 0, -1),
        (TravelsEdge.East, 1, 0),
        (TravelsEdge.South, 0, 1),
        (TravelsEdge.West, -1, 0)
    ];

    private static readonly TravelsSceneMetrics Metrics = new(100, 36, 18, true, 10, 90, 72, 4);

    private static readonly TravelsSceneMetrics NoGateMetrics = new(100, 36, 18, false, 0, 0, 0, 4);

    /// <summary>An outside that answers rock everywhere.</summary>
    internal static readonly Func<int, int, TravelsCellBits> RockEverywhere = static (_, _) => TravelsCellBits.Rock;

    // The 2.5 table of the D3 design, worked out by hand for G (wall uv repeat 4).
    private static readonly TravelsSceneQuad W1 = Wall(0, 1, TravelsEdge.North, P(0, 0, 144), P(144, 0, 144),
        P(144, 100, 144), P(0, 100, 144), Vector3.UnitZ);

    private static readonly TravelsSceneQuad W2 = Wall(0, 1, TravelsEdge.South, P(144, 0, 288), P(0, 0, 288),
        P(0, 100, 288), P(144, 100, 288), -Vector3.UnitZ);

    private static readonly TravelsSceneQuad W3 = Wall(1, 0, TravelsEdge.East, P(288, 0, 0), P(288, 0, 144),
        P(288, 100, 144), P(288, 100, 0), -Vector3.UnitX);

    private static readonly TravelsSceneQuad W4 = Wall(1, 0, TravelsEdge.West, P(144, 0, 144), P(144, 0, 0),
        P(144, 100, 0), P(144, 100, 144), Vector3.UnitX);

    private static readonly TravelsSceneQuad W5 = Wall(1, 1, TravelsEdge.East, P(288, 0, 144), P(288, 0, 288),
        P(288, 100, 288), P(288, 100, 144), -Vector3.UnitX);

    private static readonly TravelsSceneQuad W6 = Wall(1, 2, TravelsEdge.East, P(288, 0, 288), P(288, 0, 432),
        P(288, 100, 432), P(288, 100, 288), -Vector3.UnitX);

    private static readonly TravelsSceneQuad W7 = Wall(1, 2, TravelsEdge.South, P(288, 0, 432), P(144, 0, 432),
        P(144, 100, 432), P(288, 100, 432), -Vector3.UnitZ);

    private static readonly TravelsSceneQuad W8 = Wall(1, 2, TravelsEdge.West, P(144, 0, 432), P(144, 0, 288),
        P(144, 100, 288), P(144, 100, 432), Vector3.UnitX);

    private static readonly TravelsSceneQuad K1 = new(TravelsSceneFaceKind.Closing, 0, 1, TravelsEdge.West,
        P(0, 0, 288), P(0, 0, 144), P(0, 100, 144), P(0, 100, 288), Vector3.UnitX, new Vector2(0, 1),
        new Vector2(8, 1), new Vector2(8, 0), new Vector2(0, 0));

    private static readonly TravelsSceneQuad T1 = new(TravelsSceneFaceKind.Gate, 1, 0, TravelsEdge.North,
        P(144, 10, 0), P(288, 10, 0), P(288, 90, 0), P(144, 90, 0), Vector3.UnitZ, new Vector2(0, 1),
        new Vector2(2, 1), new Vector2(2, 0), new Vector2(0, 0));

    private static readonly TravelsSceneQuad[] ExpectedWalls = [W1, W2, W3, W4, W5, W6, W7, W8];

    private static readonly TravelsSceneQuad[] ExpectedClosings = [K1];

    private static readonly TravelsSceneQuad[] ExpectedGates = [T1];

    private static readonly TravelsSceneQuad[] ExpectedFloors = [Floor(0, 1), Floor(1, 0), Floor(1, 1), Floor(1, 2)];

    private static readonly TravelsSceneQuad[] ExpectedCeilings =
        [Ceiling(0, 1), Ceiling(1, 0), Ceiling(1, 1), Ceiling(1, 2)];

    /// <summary>
    ///     G gives, in order, walls W1 to W8 (north and south of (0, 1); east and west of (1, 0); east of (1, 1); east,
    ///     south past the edge where O answers rock, and west of (1, 2)), closing K1 (west of (0, 1), O open one and two
    ///     cells past), gate T1 (north of (1, 0), O open then gate), and the floors and ceilings of the four open cells,
    ///     each quad equal to the hand-derived row (kind, cell, side, corners, normal, uv); O is asked exactly (-1, 1),
    ///     (-2, 1), (1, -1), (1, -2), (1, 3), in that order, and never a second time past rock. A code that mirrors X,
    ///     transposes the grid, reorders the sides or reads past rock fails the equalities. Fixture check (it tells
    ///     nothing of the code): the X-mirrored grid's walls are another list, since W1 (X 0 to 144) has no
    ///     counterpart there; W3's corners recur in the mirror, as (1, 0) stays open beside rock.
    /// </summary>
    [Fact]
    public void Build_EmitsTheHandDerivedQuads()
    {
        var outside = FixtureOutside();
        var faces = TravelsSceneGeometry.Build(FixtureGrid(), outside.Read, Metrics);

        Assert.Equal(ExpectedWalls, faces.Walls);
        Assert.Equal(ExpectedClosings, faces.Closings);
        Assert.Equal(ExpectedGates, faces.Gates);
        Assert.Equal(ExpectedFloors, faces.Floors);
        Assert.Equal(ExpectedCeilings, faces.Ceilings);
        Assert.Equal(FixtureCalls, outside.Calls);

        var mirrored = TravelsSceneGeometry.Build(new TravelsInteriorGrid(3, MirroredCells), MirroredOutside().Read,
            Metrics);
        Assert.False(mirrored.Walls.SequenceEqual(ExpectedWalls), "The fixture is symmetric in X.");
        Assert.DoesNotContain(W1, mirrored.Walls);
    }

    /// <summary>
    ///     The wall repeat is a whole count the metrics carry, not 144 / width (TRAVELS-3D D7; a cut face's derived
    ///     count 4, a flattened face's a presentation choice; rule bmt.travels.wall-repeat/2): with an 18-texel
    ///     wall tile,
    ///     fixture G and outside O give the walls W1 to W8 of the 36-texel tile, u 0 to 4; the closing face K1
    ///     (u 8, its own 144 / 18) and the gate T1 (u 2, 144 / 72) are unchanged; every floor's second corner has
    ///     uv (3, 1) on an even row and (3, 0) on an odd one (the mirror of every other row of cells), every ceiling's
    ///     the other. Control that must fail: the committed rule, 144 / width, gives 8 for W1's second corner.
    /// </summary>
    [Fact]
    public void Build_RepeatsTheWallTileFourTimes_WhateverItsWidth()
    {
        var faces = TravelsSceneGeometry.Build(FixtureGrid(), FixtureOutside().Read,
            Metrics with { WallTileWidth = 18 });

        Assert.Equal(ExpectedWalls, faces.Walls);
        Assert.Equal(ExpectedClosings, faces.Closings);
        Assert.Equal(ExpectedGates, faces.Gates);
        Assert.All(faces.Floors, static quad => Assert.Equal(new Vector2(3, quad.Y % 2 == 0 ? 1 : 0), quad.UvB));
        Assert.All(faces.Ceilings, static quad => Assert.Equal(new Vector2(3, quad.Y % 2 == 0 ? 0 : 1), quad.UvB));
        Assert.NotEqual(144f / 18, faces.Walls[0].UvB.X);
    }

    /// <summary>
    ///     Every vertical quad fronts an open cell: its winding gives its stored normal (within 1e-6) and its centroid
    ///     moved half a cell along the normal lies in an open cell of G (10 of 10); every floor faces +Y and every
    ///     ceiling -Y over its own open cell (4 and 4). Controls that must fail: (a) the corners in order a, d, c, b
    ///     front 0 of 10 (the winding no longer gives the normal); (b) every X replaced by 432 - X with the order kept
    ///     fronts fewer than 10, W3 among those that fail (its point lands in rock (0, 0)); (c) the walls facing the
    ///     rock, order a, d, c, b and the normal negated, so the normal check passes: 0 of 10, each point landing in
    ///     rock or outside the grid.
    /// </summary>
    [Fact]
    public void EveryVerticalQuad_FrontsAnOpenCell()
    {
        var faces = TravelsSceneGeometry.Build(FixtureGrid(), FixtureOutside().Read, Metrics);
        var vertical = faces.Walls.Concat(faces.Closings).Concat(faces.Gates).ToList();
        var verticalCount = vertical.Count;
        Assert.Equal(10, verticalCount);

        var fronting = vertical.Count(static quad => Fronts(quad.A, quad.B, quad.C, quad.D, quad.Normal));
        Assert.Equal(10, fronting);
        var floors = faces.Floors.Count(static quad => OverOwnCell(quad, Vector3.UnitY));
        Assert.Equal(4, floors);
        var ceilings = faces.Ceilings.Count(static quad => OverOwnCell(quad, -Vector3.UnitY));
        Assert.Equal(4, ceilings);

        var reversed = vertical.Count(static quad => Fronts(quad.A, quad.D, quad.C, quad.B, quad.Normal));
        Assert.Equal(0, reversed);
        var mirrored = vertical.Count(static quad =>
            Fronts(MirrorX(quad.A), MirrorX(quad.B), MirrorX(quad.C), MirrorX(quad.D), quad.Normal));
        Assert.True(mirrored < 10, $"{mirrored} of 10 mirrored quads still front an open cell.");
        Assert.False(Fronts(MirrorX(W3.A), MirrorX(W3.B), MirrorX(W3.C), MirrorX(W3.D), W3.Normal));
        var facingRock = vertical.Count(static quad => Fronts(quad.A, quad.D, quad.C, quad.B, -quad.Normal));
        Assert.Equal(0, facingRock);
    }

    /// <summary>
    ///     Closure: every side of an open cell whose neighbor is rock or outside the grid has exactly one vertical quad
    ///     with that cell and side, and a side between two open cells has none. Control that must fail: the same faces
    ///     without K1 report the missing west side of (0, 1).
    /// </summary>
    [Fact]
    public void TheOpenCellsAreClosed()
    {
        var faces = TravelsSceneGeometry.Build(FixtureGrid(), FixtureOutside().Read, Metrics);
        var vertical = faces.Walls.Concat(faces.Closings).Concat(faces.Gates).ToList();

        Assert.Empty(Unclosed(FixtureGrid(), vertical));
        Assert.Equal(MissingWestSide, Unclosed(FixtureGrid(), vertical.Where(static quad => quad != K1).ToList()));
    }

    /// <summary>
    ///     The transposed bytes (G[y, x]) with an outside that answers rock everywhere: no quad of the result has W7's
    ///     corners (the south side of (1, 2), which is rock in the transposed grid), so the reading order of the bytes
    ///     matters to the result.
    /// </summary>
    [Fact]
    public void ATransposedGrid_GivesOtherWalls()
    {
        var faces = TravelsSceneGeometry.Build(new TravelsInteriorGrid(3, TransposedCells), RockEverywhere, Metrics);
        var all = faces.Walls.Concat(faces.Closings).Concat(faces.Gates).Concat(faces.Floors).Concat(faces.Ceilings);

        Assert.DoesNotContain(all,
            static quad => quad.A == W7.A && quad.B == W7.B && quad.C == W7.C && quad.D == W7.D);
    }

    /// <summary>
    ///     A 1 x 1 open grid; outside: (0, -1) open, (0, -2) gate, (1, 0) rock, (0, 1) open, (0, 2) open, (-1, 0) a
    ///     person's cell, (-2, 0) rock. Expected: a gate on the north side (open, then gate), a wall on the east (rock,
    ///     no second read), closing faces on the south (open, open) and the west (a person's cell has no rock bit, and
    ///     rock two past is not a gate). The reads are exactly (0, -1), (0, -2), (1, 0), (0, 1), (0, 2), (-1, 0),
    ///     (-2, 0). Control: the same without a gate picture refuses with the north side named.
    /// </summary>
    [Fact]
    public void ThePassageRule_ReadsOneThenTwoCellsPastTheEdge()
    {
        var outside = new RecordingOutside(new Dictionary<(int X, int Y), TravelsCellBits>
        {
            [(0, -1)] = TravelsCellBits.Open,
            [(0, -2)] = TravelsCellBits.Gate,
            [(1, 0)] = TravelsCellBits.Rock,
            [(0, 1)] = TravelsCellBits.Open,
            [(0, 2)] = TravelsCellBits.Open,
            [(-1, 0)] = TravelsCellBits.Person,
            [(-2, 0)] = TravelsCellBits.Rock
        });
        var faces = TravelsSceneGeometry.Build(new TravelsInteriorGrid(1, OneOpenCell), outside.Read, Metrics);

        var gate = Assert.Single(faces.Gates);
        Assert.Equal(TravelsEdge.North, gate.Side);
        var wall = Assert.Single(faces.Walls);
        Assert.Equal(TravelsEdge.East, wall.Side);
        Assert.Equal(2, faces.Closings.Count);
        Assert.Equal(TravelsEdge.South, faces.Closings[0].Side);
        Assert.Equal(TravelsEdge.West, faces.Closings[1].Side);
        Assert.Equal(PassageCalls, outside.Calls);

        var refused = new RecordingOutside(new Dictionary<(int X, int Y), TravelsCellBits>
        {
            [(0, -1)] = TravelsCellBits.Open,
            [(0, -2)] = TravelsCellBits.Gate
        });
        var error = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneGeometry.Build(new TravelsInteriorGrid(1, OneOpenCell), refused.Read, NoGateMetrics));
        Assert.Equal(
            "Two cells past the north side of cell (0, 0) the game shows a gate, but this game has no gate picture.",
            error.Message);
    }

    /// <summary>
    ///     An all-rock grid has no floor to build; a wall height of 0, a gate top above the wall and a wall tile width
    ///     of 0 are out of range; null arguments are refused.
    /// </summary>
    [Fact]
    public void Refusals()
    {
        var rock = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneGeometry.Build(new TravelsInteriorGrid(2, AllRockCells), RockEverywhere, Metrics));
        Assert.Equal("The map has no cell without the rock bit, so it has no floor to build.", rock.Message);

        var grid = FixtureGrid();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TravelsSceneGeometry.Build(grid, RockEverywhere, Metrics with { WallHeight = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TravelsSceneGeometry.Build(grid, RockEverywhere, Metrics with { GateTop = 101 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TravelsSceneGeometry.Build(grid, RockEverywhere, Metrics with { WallTileWidth = 0 }));
        Assert.Throws<ArgumentNullException>(() => TravelsSceneGeometry.Build(null!, RockEverywhere, Metrics));
        Assert.Throws<ArgumentNullException>(() => TravelsSceneGeometry.Build(grid, null!, Metrics));
        Assert.Throws<ArgumentNullException>(() => TravelsSceneGeometry.Build(grid, RockEverywhere, null!));
    }

    /// <summary>
    ///     The wall repeat is the metrics' (T3D-WALLREPEAT): with the repeat r, fixture G and outside O give the walls
    ///     W1 to W8 at their own corners with uv (0, 1) (r, 1) (r, 0) (0, 0), while the closing face K1 (u 8), the gate
    ///     T1 (u 2), the floors and the ceilings are unchanged. At r = 4 the walls are the hand-derived W1 to W8
    ///     themselves. Catches the repeat left on the constant (r = 1, 2 and 7 then give u 4) and a repeat applied to
    ///     the closing faces or the gate.
    /// </summary>
    /// <param name="repeat">The wall repeat.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(7)]
    public void Build_TakesTheWallRepeatFromTheMetrics(int repeat)
    {
        var faces = TravelsSceneGeometry.Build(FixtureGrid(), FixtureOutside().Read,
            Metrics with { WallRepeat = repeat });

        TravelsSceneQuad[] expected =
        [
            .. ExpectedWalls.Select(quad => quad with { UvB = new Vector2(repeat, 1), UvC = new Vector2(repeat, 0) })
        ];
        Assert.Equal(expected, faces.Walls);
        Assert.Equal(ExpectedClosings, faces.Closings);
        Assert.Equal(ExpectedGates, faces.Gates);
        Assert.Equal(ExpectedFloors, faces.Floors);
        Assert.Equal(ExpectedCeilings, faces.Ceilings);
    }

    /// <summary>
    ///     A wall repeat below 1 (0, -1 and int.MinValue) is refused before the outside is read, with the metrics named
    ///     and the repeat given as the actual value; 1 is accepted (the theory above).
    /// </summary>
    /// <param name="repeat">The wall repeat.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Build_RefusesAWallRepeatBelowOne(int repeat)
    {
        var outside = FixtureOutside();

        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            TravelsSceneGeometry.Build(FixtureGrid(), outside.Read, Metrics with { WallRepeat = repeat }));

        Assert.Equal("metrics", error.ParamName);
        Assert.Equal(repeat, Assert.IsType<int>(error.ActualValue));
        Assert.Empty(outside.Calls);
    }

    /// <summary>
    ///     A fractional repeat cannot be stated: the metrics carry the repeat as an int (a face's u runs from 0 to the
    ///     repeat, so a fraction would break the picture at every cell edge). Catches the member retyped as float or
    ///     double, which would let a repeat such as 4.2 through.
    /// </summary>
    [Fact]
    public void TheWallRepeat_IsAWholeNumber()
    {
        var property = typeof(TravelsSceneMetrics).GetProperty(nameof(TravelsSceneMetrics.WallRepeat));

        Assert.NotNull(property);
        Assert.Equal(typeof(int), property.PropertyType);
    }

    /// <summary>Fixture G (see the type remarks).</summary>
    /// <returns>The grid.</returns>
    internal static TravelsInteriorGrid FixtureGrid()
    {
        return new TravelsInteriorGrid(3, FixtureCells);
    }

    /// <summary>Outside O (see the type remarks), recording its reads.</summary>
    /// <returns>The outside.</returns>
    internal static RecordingOutside FixtureOutside()
    {
        return new RecordingOutside(new Dictionary<(int X, int Y), TravelsCellBits>
        {
            [(1, -1)] = TravelsCellBits.Open,
            [(1, -2)] = TravelsCellBits.Gate,
            [(-1, 1)] = TravelsCellBits.Open,
            [(-2, 1)] = TravelsCellBits.Open,
            [(1, 3)] = TravelsCellBits.Rock
        });
    }

    /// <summary>O mirrored in X with G: O'(x, y) = O(2 - x, y).</summary>
    private static RecordingOutside MirroredOutside()
    {
        return new RecordingOutside(new Dictionary<(int X, int Y), TravelsCellBits>
        {
            [(1, -1)] = TravelsCellBits.Open,
            [(1, -2)] = TravelsCellBits.Gate,
            [(3, 1)] = TravelsCellBits.Open,
            [(4, 1)] = TravelsCellBits.Open,
            [(1, 3)] = TravelsCellBits.Rock
        });
    }

    private static Vector3 P(float x, float y, float z)
    {
        return new Vector3(x, y, z);
    }

    private static Vector3 MirrorX(Vector3 point)
    {
        return point with { X = 432 - point.X };
    }

    private static TravelsSceneQuad Wall(int x, int y, TravelsEdge side, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 normal)
    {
        return new TravelsSceneQuad(TravelsSceneFaceKind.Wall, x, y, side, a, b, c, d, normal, new Vector2(0, 1),
            new Vector2(4, 1), new Vector2(4, 0), new Vector2(0, 0));
    }

    // The table's floor and ceiling rows, written out: X0 = 144 x, X1 = 144 (x + 1), Z0 = 144 y, Z1 = 144 (y + 1).
    // The tile's v is 0 at the north edge (Z0) and 1 at the south edge (Z1) on an even row, the reverse on an odd row
    // (every other row of cells shows the tile's mirror image, since November 20, 2026).
    private static TravelsSceneQuad Floor(int x, int y)
    {
        float x0 = 144 * x;
        float x1 = 144 * (x + 1);
        float z0 = 144 * y;
        float z1 = 144 * (y + 1);
        float north = y % 2 == 0 ? 0 : 1;
        float south = 1 - north;
        return new TravelsSceneQuad(TravelsSceneFaceKind.Floor, x, y, null, P(x0, 0, z1), P(x1, 0, z1), P(x1, 0, z0),
            P(x0, 0, z0), Vector3.UnitY, new Vector2(0, south), new Vector2(3, south), new Vector2(3, north),
            new Vector2(0, north));
    }

    private static TravelsSceneQuad Ceiling(int x, int y)
    {
        float x0 = 144 * x;
        float x1 = 144 * (x + 1);
        float z0 = 144 * y;
        float z1 = 144 * (y + 1);
        float north = y % 2 == 0 ? 0 : 1;
        float south = 1 - north;
        return new TravelsSceneQuad(TravelsSceneFaceKind.Ceiling, x, y, null, P(x0, 100, z0), P(x1, 100, z0),
            P(x1, 100, z1), P(x0, 100, z1), -Vector3.UnitY, new Vector2(0, north), new Vector2(3, north),
            new Vector2(3, south), new Vector2(0, south));
    }

    /// <summary>Whether a quad's winding gives the normal and half a cell along it lies in an open cell of G.</summary>
    private static bool Fronts(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
    {
        var computed = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        if (Vector3.Distance(computed, normal) > 1e-6f)
        {
            return false;
        }

        var point = (a + b + c + d) / 4f + 72f * normal;
        var x = (int)MathF.Floor(point.X / 144f);
        var y = (int)MathF.Floor(point.Z / 144f);
        return x >= 0 && y >= 0 && x < 3 && y < 3 && !FixtureGrid().IsRock(x, y);
    }

    /// <summary>Whether a floor or ceiling has the given normal by its winding and lies over its own open cell.</summary>
    private static bool OverOwnCell(TravelsSceneQuad quad, Vector3 normal)
    {
        var computed = Vector3.Normalize(Vector3.Cross(quad.B - quad.A, quad.C - quad.A));
        if (Vector3.Distance(computed, normal) > 1e-6f || quad.Normal != normal)
        {
            return false;
        }

        var center = (quad.A + quad.B + quad.C + quad.D) / 4f;
        var x = (int)MathF.Floor(center.X / 144f);
        var y = (int)MathF.Floor(center.Z / 144f);
        return x == quad.X && y == quad.Y && !FixtureGrid().IsRock(x, y);
    }

    /// <summary>Every side of an open cell whose vertical quad count is not the closure rule's, as "(x, y) Side".</summary>
    private static List<string> Unclosed(TravelsInteriorGrid grid, IReadOnlyList<TravelsSceneQuad> vertical)
    {
        var problems = new List<string>();
        for (var x = 0; x < grid.Size; x++)
        {
            for (var y = 0; y < grid.Size; y++)
            {
                if (grid.IsRock(x, y))
                {
                    continue;
                }

                foreach (var (side, dx, dy) in Sides)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    var outside = nx < 0 || ny < 0 || nx >= grid.Size || ny >= grid.Size;
                    var expected = 0;
                    if (outside || grid.IsRock(nx, ny))
                    {
                        expected = 1;
                    }

                    var cellX = x;
                    var cellY = y;
                    var actual = vertical.Count(quad => quad.X == cellX && quad.Y == cellY && quad.Side == side);
                    if (actual != expected)
                    {
                        problems.Add($"({x}, {y}) {side}");
                    }
                }
            }
        }

        return problems;
    }

    /// <summary>An outside that answers from a table, records every read and fails on a cell it does not hold.</summary>
    internal sealed class RecordingOutside
    {
        private readonly Dictionary<(int X, int Y), TravelsCellBits> _cells;

        /// <summary>Takes the cells it answers.</summary>
        /// <param name="cells">The cells past the edge.</param>
        public RecordingOutside(Dictionary<(int X, int Y), TravelsCellBits> cells)
        {
            _cells = cells;
        }

        /// <summary>The reads, in order.</summary>
        public List<(int X, int Y)> Calls { get; } = [];

        /// <summary>One read.</summary>
        /// <param name="x">The column.</param>
        /// <param name="y">The row.</param>
        /// <returns>The cell.</returns>
        /// <exception cref="XunitException">The table does not hold the cell.</exception>
        public TravelsCellBits Read(int x, int y)
        {
            Calls.Add((x, y));
            if (_cells.TryGetValue((x, y), out var cell))
            {
                return cell;
            }

            throw new XunitException($"asked ({x}, {y})");
        }
    }
}
