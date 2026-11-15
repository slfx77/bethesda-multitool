using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     <see cref="TravelsWallGenerator" /> against 26 shipped maps of the two games (13 each): the grid's digest, the
///     attempts and draws, and the next two draws after the walls; with the orientation, the special cell's value, the
///     inputs that must change a digest, the refusal of map ids outside 2 to 37 and Java's bounded-draw forms.
/// </summary>
/// <remarks>
///     <para>
///         <b>Coverage of the 26.</b> All twelve door-code pairs of the retail rows, the four one-door maps (10, 19, 28,
///         37), Dawnstar's four person maps (3, 12, 21, 30), the fewest and the most attempts of each game, and both
///         maps whose seeds the two games share (Dawnstar 15 and Stormhold 24 at 120,000; Dawnstar 20 and Stormhold 32
///         at 160,000).
///     </para>
///     <para>
///         <b>Door order.</b> Both passages are carved before the first room in either order, so a swapped door order
///         changes only which door corridor takes the first elbow draw: a grid changes only when the two door corridors
///         take different elbow values and the corridor concerned is not a straight line. In Dawnstar's map 3 (codes 1,
///         4) the north door's corridor runs vertical first and the west door's horizontal first, so codes (4, 1) open
///         another cell; no test asserts that a swapped order changes a map 2.
///     </para>
/// </remarks>
public sealed class TravelsWallGeneratorTests
{
    // Digests: Confirmed against the game's own generator (run of 2026-11-15). Retained record:
    // docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar: generated interiors'. Stormhold's next
    // draws: the same sentence; Stormhold's draws and attempts: Follows from the confirmed next draws. Dawnstar's next
    // draws, draws and attempts: Confirmed through the cross-check of the run of 2026-11-15 (Stormhold's wall class with
    // Dawnstar's seeds). Each line is the game's name, a space and the mirror's id= line verbatim; dated pointer:
    // TRAVELS-3D/mirror/out-stormhold.txt and out-dawnstar.txt, line 4 + 36 x (id - 2), 2026-11-15. The door codes are
    // the retail rows' (TravelsWallGeneratorRetailTests checks them against geomin.dat).
    internal static readonly string[] ShippedMapLines =
    [
        "stormhold id=2 door1=2 door2=3 sha256=f0f651638ac1755266559bc9c8162701aff0e42ad9b48494bb404a8ab4ff497a draws=226 attempts=35 walls-only next draws=1997891563,72059023",
        "stormhold id=3 door1=1 door2=4 sha256=2af1bdf1a6380b67e4dd15018b2d8c162c72ae237bac975204395724254a46f1 draws=232 attempts=36 walls-only next draws=1471721470,-317724552",
        "stormhold id=10 door1=-1 door2=3 sha256=f8719a455c6fb0515507b05de7c9b9dbed702a56bde60592fdc73582483aba3b draws=195 attempts=30 walls-only next draws=-1481995249,-1513441996",
        "stormhold id=11 door1=3 door2=4 sha256=5a29f9c121e52aa90f3ac3fabc4fcee2d7096fc5d2e6d42573ec5279ef7dd724 draws=316 attempts=50 walls-only next draws=529139648,-1187847953",
        "stormhold id=12 door1=2 door2=1 sha256=24a4b4a6a78a020c52e6e9444f13beace2631df6b377e76bb349bdb9f39b5300 draws=214 attempts=33 walls-only next draws=1782478085,-1370601136",
        "stormhold id=16 door1=2 door2=1 sha256=e85040e39b8ff1a571eba2bf3f3915201ef3abe467a3371cde1add2ccf13e13d draws=394 attempts=63 walls-only next draws=-348951114,999433906",
        "stormhold id=19 door1=-1 door2=4 sha256=0a9c6130d6eda0c0798920792387abe3ff1ab8d3ddf32a1e1340c41356fec736 draws=165 attempts=25 walls-only next draws=919677090,-418340099",
        "stormhold id=21 door1=3 door2=2 sha256=46fd78e827e14d3fbe13ada079e4a9cd85c93c3af6c0661ed01a623da737d5ee draws=238 attempts=37 walls-only next draws=1257805229,-1404993916",
        "stormhold id=24 door1=4 door2=1 sha256=00e5a6e4e051a302eb3930d7c6ae589883b8ee30a1003ed6ce8b1ae3c8d261ba draws=328 attempts=52 walls-only next draws=1321647300,2136252501",
        "stormhold id=28 door1=-1 door2=1 sha256=a9c8afe9b656e6b4ce470045a92a61ee6aefefdc2c28563822e83452b0b3de6a draws=255 attempts=40 walls-only next draws=828195774,-722092929",
        "stormhold id=29 door1=1 door2=2 sha256=4b84232d254b2aca1552cf2e7c76a0415decd544a0c047248cce79a6d56ff99f draws=178 attempts=27 walls-only next draws=-1616492268,1159086727",
        "stormhold id=32 door1=4 door2=3 sha256=1d5e3931081eca6d2e7add0680a357f1321a484b1f1766c9c0a62be219596cad draws=160 attempts=24 walls-only next draws=-852306638,1534918377",
        "stormhold id=37 door1=-1 door2=2 sha256=aa7515a7f42d224aa62ef4eadd324dc2d1e21ee302cc7bc8ad267d98abbbae3d draws=243 attempts=38 walls-only next draws=1851181098,410363453",
        "dawnstar id=2 door1=2 door2=3 sha256=cce360a764850319d29619ab51fd1d358f9941604e6e5a7aa92239074e08308b draws=178 attempts=27 walls-only next draws=166666135,2001766071",
        "dawnstar id=3 door1=1 door2=4 sha256=92122aedbc1f8b4d905ae551952215d4ded4f847daa0395e3e811e272e9c6e86 draws=274 attempts=43 walls-only next draws=729340029,-372584180",
        "dawnstar id=10 door1=-1 door2=3 sha256=37de52c33d67704c94f849ffa83cb624ba813f2c73246cdd4e0dc1122aadd8db draws=381 attempts=61 walls-only next draws=-554233194,1220824122",
        "dawnstar id=12 door1=2 door2=1 sha256=63ab011c9cf5805ebb84a51afd0deab3f472a9e0f2aecaa0c3dd4179f7491b41 draws=226 attempts=35 walls-only next draws=949124414,-397450502",
        "dawnstar id=14 door1=2 door2=1 sha256=fb6f6aafd6a9bdb3d2732c3ebfc05e97bbef6969e25c267cfc47e6acdcf4c619 draws=142 attempts=21 walls-only next draws=-1460043971,491313384",
        "dawnstar id=15 door1=3 door2=4 sha256=feaeac10353efc1815835938a67cd2227296e28187f8955ab4a4512d229c9f39 draws=328 attempts=52 walls-only next draws=1321647300,2136252501",
        "dawnstar id=19 door1=-1 door2=4 sha256=29931e5ec404185b06c23011f6506fe61c8f8297bde650c454d582ece073101e draws=201 attempts=31 walls-only next draws=1416218558,-1576135591",
        "dawnstar id=20 door1=4 door2=1 sha256=e7c46915fcda575ec0f776fb5e57d8a5db188116beaf910ff54656ae693fa443 draws=160 attempts=24 walls-only next draws=-852306638,1534918377",
        "dawnstar id=21 door1=3 door2=2 sha256=e43971fb4e4e14b17c05dc23f668498aa127a7e3f81e622c9c55d2b5b587e445 draws=268 attempts=42 walls-only next draws=1093558495,1497009647",
        "dawnstar id=28 door1=-1 door2=1 sha256=77aaed3d226684e923aa5e1f59444498059d7a199c4f97909137e9677b0ad029 draws=231 attempts=36 walls-only next draws=-1091363655,-625992042",
        "dawnstar id=29 door1=1 door2=2 sha256=aa1bc1a3ab573a1ef89738e535f3631a85cde6fb212f39de7af8723f6b326f49 draws=196 attempts=30 walls-only next draws=1214708616,2083784178",
        "dawnstar id=30 door1=4 door2=3 sha256=b7d74cc54139d615764d8825a187726133ad1456a953e99a435180724398fbe6 draws=280 attempts=44 walls-only next draws=-2051611236,1312017754",
        "dawnstar id=37 door1=-1 door2=2 sha256=7d43b7c47c219e72706bb94f2619dbde27c1fdd11ad362a9911f81f060dc03a1 draws=183 attempts=28 walls-only next draws=1811779318,-555803860"
    ];

    private static readonly int[] DawnstarPersonMaps = [3, 12, 21, 30];
    private static readonly int[] OutsideMapIds = [1, 38, 0, -3];
    private static readonly int[] MinimumBounds = [2, 3, 4, 5, 25, 26, 27, 28];
    private static readonly int[] FormAAtMinimum = [0, -2, 0, -3, -23, -24, -11, -16];
    private static readonly int[] FormBAtMinimum = [0, 2, 0, 3, 23, 24, 11, 16];

    /// <summary>The 26 shipped lines as theory rows.</summary>
    public static TheoryData<string> ShippedMaps
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var line in ShippedMapLines)
            {
                data.Add(line);
            }

            return data;
        }
    }

    /// <summary>
    ///     Each shipped map's grid, attempts and draws equal the line, and the Random kept by the test gives the line's
    ///     next two draws after the walls. The draw identity (6 x attempts + valid doors + 14) and the agreement of the
    ///     two draw counts are consistency checks only. Control: every rule change of the specification expected to move
    ///     most maps (draw order, bounds, removal, distance, visit order, door point) changes a digest; a door order
    ///     swap changes the Dawnstar map 3 line for certain; an elbow draw on the last visit changes only the next draws.
    /// </summary>
    [Theory]
    [MemberData(nameof(ShippedMaps))]
    public void Generate_ReproducesTheShippedGrids(string line)
    {
        var map = Parse(line);
        var profile = ProfileOf(map);
        var random = new JavaRandom(profile.Seed(map.Id));

        var interior = TravelsWallGenerator.Generate(profile, map.Id, map.Door1, map.Door2, random.NextInt,
            TravelsWallGenerator.AttemptCap);

        Assert.Null(interior.Provenance.Refusal);
        Assert.NotNull(interior.Grid);
        Assert.Equal(map.Sha256, interior.Grid.Sha256);
        Assert.Equal(map.Attempts, interior.Provenance.Attempts);
        Assert.Equal(map.Draws, interior.Provenance.DrawCount);
        Assert.Equal(map.Draws, random.DrawCount);
        Assert.Equal(TravelsWallGenerator.RoomCount, interior.Rooms.Length);
        Assert.Equal(map.NextDraw1, random.NextInt());
        Assert.Equal(map.NextDraw2, random.NextInt());
        Assert.Equal(6 * map.Attempts + ValidDoors(map) + 14, map.Draws);
    }

    /// <summary>
    ///     Stormhold's map 2 (codes 2, 3) and Dawnstar's map 3 (codes 1, 4) keep the game's orientation: the passages on
    ///     their edges, the special cell where the mirror's text grid shows it, and digests of the mirrored and the
    ///     transposed cells unequal to the line's. Control: a mirrored grid moves (4, 21) to (30, 21) and the east passage
    ///     to the west; a transposed grid moves (4, 21) to (21, 4), and for Dawnstar's map 3 it keeps the passages (north
    ///     and west swap) and is caught by (24, 19) against (19, 24).
    /// </summary>
    /// <remarks>
    ///     The passage cells follow from the written specification; the other cells are read off the mirror's text grids
    ///     (TRAVELS-3D/mirror/out-stormhold.txt lines 5 to 39 and out-dawnstar.txt lines 41 to 75, 2026-11-15), whose
    ///     grids' digests are the lines' confirmed ones.
    /// </remarks>
    [Fact]
    public void Generate_KeepsTheGamesOrientation()
    {
        var stormhold = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, 2, 2, 3).Grid;
        Assert.NotNull(stormhold);
        Assert.Equal(TravelsCellBits.Open, stormhold[34, 17]);
        Assert.Equal(TravelsCellBits.Open, stormhold[17, 34]);
        Assert.Equal(TravelsCellBits.Rock, stormhold[0, 17]);
        Assert.Equal(TravelsCellBits.Rock, stormhold[17, 0]);
        Assert.Equal(TravelsCellBits.Warp, stormhold[4, 21]);
        Assert.Equal(TravelsCellBits.Rock, stormhold[30, 21]);
        Assert.Equal(TravelsCellBits.Rock, stormhold[21, 4]);
        var stormholdLine = Line(dawnstar: false, 2);
        Assert.NotEqual(stormholdLine.Sha256, Mirrored(stormhold));
        Assert.NotEqual(stormholdLine.Sha256, Transposed(stormhold));

        var dawnstar = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Dawnstar, 3, 1, 4).Grid;
        Assert.NotNull(dawnstar);
        Assert.Equal(TravelsCellBits.Open, dawnstar[17, 0]);
        Assert.Equal(TravelsCellBits.Open, dawnstar[0, 17]);
        Assert.Equal(TravelsCellBits.Rock, dawnstar[17, 34]);
        Assert.Equal(TravelsCellBits.Rock, dawnstar[34, 17]);
        Assert.Equal(TravelsCellBits.Person, dawnstar[24, 19]);
        Assert.Equal(TravelsCellBits.Open, dawnstar[10, 19]);
        Assert.Equal(TravelsCellBits.Rock, dawnstar[19, 24]);
        var dawnstarLine = Line(dawnstar: true, 3);
        Assert.NotEqual(dawnstarLine.Sha256, Mirrored(dawnstar));
        Assert.NotEqual(dawnstarLine.Sha256, Transposed(dawnstar));
    }

    /// <summary>
    ///     Dawnstar's maps 3, 12, 21 and 30 hold one person cell and no value 8; every other shipped map one value 8 and
    ///     no person cell, at the generator's special cell. Control: Stormhold's value rule in Dawnstar.
    /// </summary>
    [Theory]
    [MemberData(nameof(ShippedMaps))]
    public void SpecialCell_HasTheGamesValue(string line)
    {
        var map = Parse(line);
        var interior = TravelsWallGenerator.Generate(ProfileOf(map), map.Id, map.Door1, map.Door2);
        Assert.NotNull(interior.Grid);
        var person = map.Dawnstar && DawnstarPersonMaps.Contains(map.Id);
        var expected = person ? TravelsCellBits.Person : TravelsCellBits.Warp;

        Assert.Equal(person ? 1 : 0, interior.Grid.Count(TravelsCellBits.Person));
        Assert.Equal(person ? 0 : 1, interior.Grid.Count(TravelsCellBits.Warp));
        var special = Assert.NotNull(interior.Special);
        Assert.Equal(expected, interior.Grid[special.X, special.Y]);
    }

    /// <summary>
    ///     Inputs the shipped digests must tell apart: another seed constant (8,001; Stormhold's 5,000 in Dawnstar), the
    ///     door codes in the other order on Dawnstar's map 3, and a dropped door on Stormhold's map 2. A consistency check
    ///     of the C# against itself: it shows that the outside digests discriminate.
    /// </summary>
    [Fact]
    public void WrongInputs_GiveOtherGrids()
    {
        var dawnstar = TravelsGeneratorProfile.Dawnstar;
        var dawnstarTwo = Line(dawnstar: true, 2).Sha256;
        Assert.NotEqual(dawnstarTwo, Digest(dawnstar with { SeedPerMapId = 8_001 }, 2, 2, 3));
        Assert.NotEqual(dawnstarTwo, Digest(dawnstar with { SeedPerMapId = 5_000 }, 2, 2, 3));
        Assert.NotEqual(Line(dawnstar: true, 3).Sha256, Digest(dawnstar, 3, 4, 1));
        Assert.NotEqual(Line(dawnstar: false, 2).Sha256, Digest(TravelsGeneratorProfile.Stormhold, 2, -1, 3));
    }

    /// <summary>Map ids outside 2 to 37 are refused. Control: a generator that seeds map 1.</summary>
    [Fact]
    public void Generate_RefusesAMapOutsideTwoToThirtySeven()
    {
        foreach (var id in OutsideMapIds)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
                TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, id, 2, 3));
            Assert.Contains("The wall generator builds maps 2 to 37; map 1 is the hub's fixed pattern.", error.Message,
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The two bounded-draw forms at the minimum int (the specification's table, worked by hand) and on ordinary
    ///     draws (its worked attempt and the elbow rule). Control: form B in place of form A is positive at the minimum
    ///     int; a throwing absolute value throws.
    /// </summary>
    [Fact]
    public void Forms_AtTheMinimumInt_AreJavas()
    {
        for (var index = 0; index < MinimumBounds.Length; index++)
        {
            Assert.Equal(FormAAtMinimum[index], TravelsWallGenerator.FormA(int.MinValue, MinimumBounds[index]));
            Assert.Equal(FormBAtMinimum[index], TravelsWallGenerator.FormB(int.MinValue, MinimumBounds[index]));
        }

        Assert.Equal(3, TravelsWallGenerator.FormA(-7, 4));
        Assert.Equal(1, TravelsWallGenerator.FormB(-1, 2));
        Assert.Equal(0, TravelsWallGenerator.FormB(-2, 2));
        Assert.Equal(1, TravelsWallGenerator.FormB(3, 2));
    }

    /// <summary>
    ///     A door code outside 1 to 4 opens no passage: Stormhold's map 10 (codes -1, 3) opens the south passage only.
    ///     Control: a code read as an edge without the validity test.
    /// </summary>
    [Fact]
    public void DoorCodes_OutsideOneToFour_OpenNoPassage()
    {
        var grid = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, 10, -1, 3).Grid;
        Assert.NotNull(grid);

        Assert.Equal(TravelsCellBits.Open, grid[17, 34]);
        Assert.Equal(TravelsCellBits.Rock, grid[17, 0]);
        Assert.Equal(TravelsCellBits.Rock, grid[0, 17]);
        Assert.Equal(TravelsCellBits.Rock, grid[34, 17]);
    }

    /// <summary>
    ///     The public entry seeds its own Random from the map id: Stormhold's map 2 gives the line's digest, attempts and
    ///     draws, seed 10,000 and the profile's rule id. A consistency check of the entry against the seam. Control: an
    ///     entry that seeds with the id alone.
    /// </summary>
    [Fact]
    public void PublicEntry_SeedsItsOwnRandom()
    {
        var map = Line(dawnstar: false, 2);
        var interior = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, 2, 2, 3);

        Assert.NotNull(interior.Grid);
        Assert.Equal(map.Sha256, interior.Grid.Sha256);
        Assert.Equal(map.Attempts, interior.Provenance.Attempts);
        Assert.Equal(map.Draws, interior.Provenance.DrawCount);
        Assert.Equal(10_000L, interior.Provenance.Seed);
        Assert.Equal("stormhold.walls.1", interior.Provenance.RuleId);
    }

    /// <summary>Reads one of <see cref="ShippedMapLines" />.</summary>
    internal static ShippedMap Parse(string line)
    {
        var fields = line.Split(' ');
        Assert.Equal(10, fields.Length);
        Assert.True(fields[0] is "stormhold" or "dawnstar", line);
        Assert.Equal("walls-only", fields[7]);
        Assert.Equal("next", fields[8]);
        var next = Field(fields[9], "draws").Split(',');
        Assert.Equal(2, next.Length);
        return new ShippedMap(
            fields[0] == "dawnstar",
            Number(Field(fields[1], "id")),
            Number(Field(fields[2], "door1")),
            Number(Field(fields[3], "door2")),
            Field(fields[4], "sha256"),
            Number(Field(fields[5], "draws")),
            Number(Field(fields[6], "attempts")),
            Number(next[0]),
            Number(next[1]));
    }

    private static string Field(string token, string name)
    {
        Assert.StartsWith(name + "=", token, StringComparison.Ordinal);
        return token[(name.Length + 1)..];
    }

    private static int Number(string text)
    {
        return int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }

    private static ShippedMap Line(bool dawnstar, int id)
    {
        return ShippedMapLines.Select(Parse).Single(map => map.Dawnstar == dawnstar && map.Id == id);
    }

    private static TravelsGeneratorProfile ProfileOf(ShippedMap map)
    {
        return map.Dawnstar ? TravelsGeneratorProfile.Dawnstar : TravelsGeneratorProfile.Stormhold;
    }

    private static int ValidDoors(ShippedMap map)
    {
        return (map.Door1 is >= 1 and <= 4 ? 1 : 0) + (map.Door2 is >= 1 and <= 4 ? 1 : 0);
    }

    private static string Digest(TravelsGeneratorProfile profile, int id, int door1, int door2)
    {
        var grid = TravelsWallGenerator.Generate(profile, id, door1, door2).Grid;
        Assert.NotNull(grid);
        return grid.Sha256;
    }

    /// <summary>The digest of the cells mirrored east to west (cell (x, y) moved to (34 - x, y)).</summary>
    private static string Mirrored(TravelsInteriorGrid grid)
    {
        var cells = grid.Cells;
        var size = grid.Size;
        var moved = new byte[cells.Length];
        for (var x = 0; x < size; x++)
        {
            for (var y = 0; y < size; y++)
            {
                moved[size * (size - 1 - x) + y] = cells[size * x + y];
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(moved));
    }

    /// <summary>The digest of the cells transposed (cell (x, y) moved to (y, x)).</summary>
    private static string Transposed(TravelsInteriorGrid grid)
    {
        var cells = grid.Cells;
        var size = grid.Size;
        var moved = new byte[cells.Length];
        for (var x = 0; x < size; x++)
        {
            for (var y = 0; y < size; y++)
            {
                moved[size * y + x] = cells[size * x + y];
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(moved));
    }

    /// <summary>One shipped line's fields.</summary>
    internal readonly record struct ShippedMap(
        bool Dawnstar,
        int Id,
        int Door1,
        int Door2,
        string Sha256,
        int Draws,
        int Attempts,
        int NextDraw1,
        int NextDraw2);
}
