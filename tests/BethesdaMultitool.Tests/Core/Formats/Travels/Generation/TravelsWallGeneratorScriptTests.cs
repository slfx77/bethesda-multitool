using BethesdaMultitool.Core.Formats.Travels.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     <see cref="TravelsWallGenerator" /> through its draw seam with scripted draws, chosen so that every room draw's
///     form A result is the draw itself: the special-cell, distance-tie, elbow, equal-door and minimum-int rules, and the
///     refusals. Expected grids: Derived by hand from the specification; not from a run (three independent derivations
///     of the lattice by the design's writer, a reviewer and a confirmer). Consistency checks of the C# against the
///     written rules, not against the games.
/// </summary>
/// <remarks>
///     <para>
///         <b>The lattice</b> (door codes 0 and 0, so no passage and no door point): 15 attempts of six draws, all
///         accepted, then 14 elbow draws of 0 (104 draws). Rooms 1 to 5 run along row 4, 6 to 10 back along row 14, 11
///         to 14 along row 24 and room 15 sits at x 4 to 5, y 10 to 11. Room 2's center is its point, so the special cell
///         goes to room 3, (18, 4). Visit 1 at (4, 4) finds (10, 4) and (4, 10) both at squared distance 36 and the
///         earlier entry wins; visit 14 joins (22, 24) to (4, 10) along row 24 and then column 4. Visit 3's row crosses
///         the special cell, which stays.
///     </para>
/// </remarks>
public sealed class TravelsWallGeneratorScriptTests
{
    private const string Solid = "###################################";

    /// <summary>A side-2 room whose origin x is drawn from the minimum int: x -13 to -12.</summary>
    private static readonly int[] OriginOnXDraws = [0, 0, int.MinValue, 0, 0, 0];

    /// <summary>A side-3 room whose origin y is drawn from the minimum int: y -8 to -6.</summary>
    private static readonly int[] OriginOnYDraws = [1, 1, 0, int.MinValue, 0, 0];

    private static readonly int[][] LatticeRooms =
    [
        [1, 1, 1, 1, 0, 0],
        [1, 1, 6, 0, 1, 1],
        [2, 1, 13, 0, 0, 1],
        [0, 0, 19, 1, 0, 0],
        [0, 0, 25, 1, 0, 0],
        [0, 0, 25, 11, 0, 0],
        [0, 0, 19, 11, 0, 0],
        [0, 0, 13, 11, 0, 0],
        [0, 0, 7, 11, 0, 0],
        [0, 0, 1, 11, 0, 0],
        [0, 0, 1, 21, 0, 0],
        [0, 0, 7, 21, 0, 0],
        [0, 0, 13, 21, 0, 0],
        [0, 0, 19, 21, 0, 0],
        [0, 0, 1, 7, 0, 0]
    ];

    /// <summary>The lattice's rows (y from 0), derived by hand from the specification; not from a run.</summary>
    private static readonly string[] LatticeRows =
    [
        Solid,
        Solid,
        Solid,
        "#########...####....###############",
        "####..............W...........#####",
        "####...##...####....##..####..#####",
        "####...#####################.######",
        "############################.######",
        "############################.######",
        "############################.######",
        "####..######################.######",
        "####..######################.######",
        "####.#######################.######",
        "####.#######################.######",
        "####..........................#####",
        "####..####..####..####..####..#####",
        "####.##############################",
        "####.##############################",
        "####.##############################",
        "####.##############################",
        "####.##############################",
        "####.##############################",
        "####.##############################",
        "####.##############################",
        "####....................###########",
        "####..####..####..####..###########",
        Solid,
        Solid,
        Solid,
        Solid,
        Solid,
        Solid,
        Solid,
        Solid,
        Solid
    ];

    /// <summary>
    ///     The lattice gives the hand-derived grid, 15 attempts, 104 draws, the special cell (18, 4) in room 3, and the
    ///     tie to the earlier entry. Control: a non-strict tie joins (4, 4) to (4, 10) ((7, 4) rock, (4, 7) open); the
    ///     special cell allowed from the first room lands on (5, 5); no center-differs-from-point test puts it on
    ///     (10, 4); a center from (side - 1) / 2 or the far corner moves it to (17, 4); an elbow draw on the last visit
    ///     asks for a 105th draw and the script throws.
    /// </summary>
    [Fact]
    public void Lattice_GivesTheHandDerivedGrid()
    {
        var script = new ScriptedDraws(Lattice(LatticeRooms, Zeros(14)));

        var interior = Run(TravelsGeneratorProfile.Stormhold, 2, 0, 0, script);

        Assert.NotNull(interior.Grid);
        Assert.Equal(LatticeRows, TravelsGridText.Rows(interior.Grid));
        Assert.Equal(136, NotRock(interior.Grid));
        Assert.Equal(15, interior.Provenance.Attempts);
        Assert.Equal(104, interior.Provenance.DrawCount);
        Assert.Equal(0, script.Remaining);
        Assert.Equal(new TravelsCell(18, 4), Assert.NotNull(interior.Special));
        Assert.Equal(new TravelsRoom(16, 3, 19, 5, 16, 4), interior.Rooms[2]);
        Assert.Equal(TravelsCellBits.Open, interior.Grid[7, 4]);
        Assert.Equal(TravelsCellBits.Rock, interior.Grid[4, 7]);
        Assert.Equal(TravelsCellBits.Open, interior.Grid[5, 5]);
        Assert.Equal(TravelsCellBits.Open, interior.Grid[10, 4]);
        Assert.Equal(TravelsCellBits.Open, interior.Grid[17, 4]);
        Assert.Equal(TravelsCellBits.Warp, interior.Grid[18, 4]);
    }

    /// <summary>
    ///     In a Dawnstar person map the lattice's special cell is a person's cell that visit 3's corridor leaves as it is;
    ///     with the guard of 8 only it is erased, which shows the fixture reaches the case. Control: the other game's
    ///     guard fails the first assertion.
    /// </summary>
    [Fact]
    public void Lattice_DawnstarPersonMap_KeepsItsCellUnderACorridor()
    {
        var guarded = Run(TravelsGeneratorProfile.Dawnstar, 3, 0, 0,
            new ScriptedDraws(Lattice(LatticeRooms, Zeros(14))));
        Assert.NotNull(guarded.Grid);
        Assert.Equal(TravelsCellBits.Person, guarded.Grid[18, 4]);

        var unguarded = Run(TravelsGeneratorProfile.Dawnstar with { GuardsPersonCells = false }, 3, 0, 0,
            new ScriptedDraws(Lattice(LatticeRooms, Zeros(14))));
        Assert.NotNull(unguarded.Grid);
        Assert.Equal(TravelsCellBits.Open, unguarded.Grid[18, 4]);
    }

    /// <summary>
    ///     Minimum-int draws as Java takes them: (i) room 1's point-x draw puts its point at (2, 4), outside its room, and
    ///     visit 1 joins it to (4, 10) (squared distance 40 against 64); (ii) room 5's width draw and the last elbow draw
    ///     at the minimum int act as 0. Control: (i) form B for rooms puts the point at (6, 4); a throwing absolute value
    ///     throws; a port that refuses or clamps the point; (ii) a port that treats the minimum int as an error.
    /// </summary>
    [Fact]
    public void Lattice_MinimumIntDraws_AreJavas()
    {
        var pointRooms = CopyOf(LatticeRooms);
        pointRooms[0][4] = int.MinValue;
        var point = Run(TravelsGeneratorProfile.Stormhold, 2, 0, 0,
            new ScriptedDraws(Lattice(pointRooms, Zeros(14))));
        Assert.Null(point.Provenance.Refusal);
        Assert.NotNull(point.Grid);
        var expected = Replace(LatticeRows, 4, 4, "##.....##.........W...........#####");
        expected = Replace(expected, 7, 9, "####.#######################.######");
        Assert.Equal(expected, TravelsGridText.Rows(point.Grid));
        Assert.Equal(139, NotRock(point.Grid));

        var widthRooms = CopyOf(LatticeRooms);
        widthRooms[4][0] = int.MinValue;
        var elbows = Zeros(14);
        elbows[13] = int.MinValue;
        var width = Run(TravelsGeneratorProfile.Stormhold, 2, 0, 0, new ScriptedDraws(Lattice(widthRooms, elbows)));
        Assert.Null(width.Provenance.Refusal);
        Assert.NotNull(width.Grid);
        Assert.Equal(LatticeRows, TravelsGridText.Rows(width.Grid));
    }

    /// <summary>
    ///     An odd elbow draw (-1) on the last visit goes vertical first: column 22 for y 10 to 24, then row 10 for x 4 to
    ///     22. Control: an inverted elbow; an "even or odd" read from the sign fails on -1.
    /// </summary>
    [Fact]
    public void Lattice_AnOddElbowDrawGoesVerticalFirst()
    {
        var elbows = Zeros(14);
        elbows[13] = -1;
        var interior = Run(TravelsGeneratorProfile.Stormhold, 2, 0, 0,
            new ScriptedDraws(Lattice(LatticeRooms, elbows)));

        Assert.NotNull(interior.Grid);
        var expected = Replace(LatticeRows, 10, 10, "####...................#####.######");
        expected = Replace(expected, 11, 11, "####..################.#####.######");
        expected = Replace(expected, 12, 13, "####.#################.#####.######");
        expected = Replace(expected, 16, 23, "######################.############");
        Assert.Equal(expected, TravelsGridText.Rows(interior.Grid));
        Assert.Equal(156, NotRock(interior.Grid));
    }

    /// <summary>
    ///     Equal door codes (3, 3) list two equal points (17, 30); both join (16, 24), with elbow draws 0 and 1, then the
    ///     lattice's 14 visits: 106 draws. Control: a port that lists one point for equal codes makes 105 draws (one draw
    ///     left) and leaves (17, 28) rock.
    /// </summary>
    [Fact]
    public void Lattice_EqualDoorCodes_ListTwoPoints()
    {
        var elbows = new int[16];
        elbows[1] = 1;
        var script = new ScriptedDraws(Lattice(LatticeRooms, elbows));

        var interior = Run(TravelsGeneratorProfile.Stormhold, 2, 3, 3, script);

        Assert.NotNull(interior.Grid);
        var expected = Replace(LatticeRows, 26, 30, "################..#################");
        expected = Replace(expected, 31, 34, "#################.#################");
        Assert.Equal(expected, TravelsGridText.Rows(interior.Grid));
        Assert.Equal(150, NotRock(interior.Grid));
        Assert.Equal(106, interior.Provenance.DrawCount);
        Assert.Equal(0, script.Remaining);
        Assert.Equal(TravelsCellBits.Open, interior.Grid[17, 28]);
    }

    /// <summary>
    ///     A minimum-int origin draw puts a room at a negative origin, which the acceptance test passes without reading a
    ///     cell; the map is refused before any write (side 2: x -13 to -12; side 3: y -8 to -6). Control: a port that
    ///     clamps the room produces a grid; a port that rejects the attempt asks for a seventh draw and the script throws.
    /// </summary>
    [Fact]
    public void MinimumIntOrigin_RefusesTheMap()
    {
        var onX = new ScriptedDraws(OriginOnXDraws);
        var refusedX = Run(TravelsGeneratorProfile.Stormhold, 2, 0, 0, onX);
        AssertRefused(refusedX, 1, 6);
        Assert.Equal(
            "attempt 1 draws a room at x -13 to -12, y 3 to 4, outside the 35 x 35 grid; the game's own generator " +
            "fails on such a draw and builds no map", refusedX.Provenance.Refusal);
        Assert.Equal(0, onX.Remaining);

        var onY = new ScriptedDraws(OriginOnYDraws);
        var refusedY = Run(TravelsGeneratorProfile.Stormhold, 2, 0, 0, onY);
        AssertRefused(refusedY, 1, 6);
        Assert.Equal(
            "attempt 1 draws a room at x 3 to 5, y -8 to -6, outside the 35 x 35 grid; the game's own generator " +
            "fails on such a draw and builds no map", refusedY.Provenance.Refusal);
        Assert.Equal(0, onY.Remaining);
    }

    /// <summary>
    ///     A draw source that always returns 0 draws the room x 3 to 4, y 3 to 4 on every attempt: the first is accepted
    ///     and every later one meets its open cells, so the loop stops at the cap and refuses the map. Control: an
    ///     unbounded loop never returns; a cap that counts accepted rooms.
    /// </summary>
    [Fact]
    public void RoomLoop_StopsAtTheCap()
    {
        Assert.Equal(100_000, TravelsWallGenerator.AttemptCap);

        var refused = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, 2, 0, 0, static () => 0,
            TravelsWallGenerator.AttemptCap);

        AssertRefused(refused, 100_000, 600_000);
        Assert.Equal(
            "the room loop made 100,000 attempts and accepted 1 of 15 rooms; the game's own loop has no limit, this " +
            "port stops at 100,000", refused.Provenance.Refusal);
    }

    /// <summary>
    ///     Stormhold's map 32 needs 24 attempts (its shipped line; follows from the confirmed next draws): a cap of 24
    ///     still builds it, a cap of 23 refuses it with 14 rooms accepted. Control: a cap tested after the attempt, or
    ///     with one attempt fewer.
    /// </summary>
    [Fact]
    public void TheCap_AllowsItsLastAttempt()
    {
        var built = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, 32, 4, 3,
            new JavaRandom(160_000).NextInt, 24);
        Assert.NotNull(built.Grid);
        Assert.Equal("1d5e3931081eca6d2e7add0680a357f1321a484b1f1766c9c0a62be219596cad", built.Grid.Sha256);

        var refused = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, 32, 4, 3,
            new JavaRandom(160_000).NextInt, 23);
        AssertRefused(refused, 23, 138);
        Assert.Equal(
            "the room loop made 23 attempts and accepted 14 of 15 rooms; the game's own loop has no limit, this port " +
            "stops at 23", refused.Provenance.Refusal);
    }

    private static TravelsInterior Run(TravelsGeneratorProfile profile, int id, int door1, int door2,
        ScriptedDraws script)
    {
        return TravelsWallGenerator.Generate(profile, id, door1, door2, script.Next, TravelsWallGenerator.AttemptCap);
    }

    private static void AssertRefused(TravelsInterior interior, int attempts, int draws)
    {
        Assert.Null(interior.Grid);
        Assert.False(interior.IsGenerated);
        Assert.Empty(interior.Rooms);
        Assert.Null(interior.Special);
        Assert.Equal(attempts, interior.Provenance.Attempts);
        Assert.Equal(draws, interior.Provenance.DrawCount);
        Assert.NotNull(interior.Provenance.Refusal);
    }

    private static int NotRock(TravelsInteriorGrid grid)
    {
        return grid.Size * grid.Size - grid.Count(TravelsCellBits.Rock);
    }

    private static int[] Zeros(int count)
    {
        return new int[count];
    }

    private static int[][] CopyOf(int[][] rooms)
    {
        return rooms.Select(static room => room.ToArray()).ToArray();
    }

    private static int[] Lattice(int[][] rooms, int[] elbows)
    {
        var draws = new List<int>(rooms.Length * 6 + elbows.Length);
        foreach (var room in rooms)
        {
            draws.AddRange(room);
        }

        draws.AddRange(elbows);
        return draws.ToArray();
    }

    private static string[] Replace(string[] rows, int fromY, int toY, string row)
    {
        var copy = rows.ToArray();
        for (var y = fromY; y <= toY; y++)
        {
            copy[y] = row;
        }

        return copy;
    }

    /// <summary>Hands out a fixed list of draws and throws when asked for one more.</summary>
    private sealed class ScriptedDraws
    {
        private readonly int[] _draws;
        private int _next;

        public ScriptedDraws(int[] draws)
        {
            _draws = draws;
        }

        /// <summary>The draws not yet taken.</summary>
        public int Remaining => _draws.Length - _next;

        /// <summary>The next draw.</summary>
        public int Next()
        {
            if (_next == _draws.Length)
            {
                throw new InvalidOperationException("The script holds no more draws.");
            }

            return _draws[_next++];
        }
    }
}
