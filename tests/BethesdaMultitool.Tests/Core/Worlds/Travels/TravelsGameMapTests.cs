using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Stormhold's and Dawnstar's own in-game map (<see cref="TravelsGameMap" />) over synthetic grids built here:
///     the draw both games share, each game's value rule, the records each reads, the picture's row and column order and
///     the refusals.
/// </summary>
/// <remarks>
///     <para>
///         <b>Where the literals come from.</b> The colors and their test order are the games' own literals as the
///         listings give them: exactly 1 black, exactly 0 white, then bit 2 red (255, 0, 0), bit 4 blue (0, 0, 255),
///         bit 8 (204, 0, 255) (TRAVELS-3D javap/stormhold/e.txt 2713-2798; javap/dawnstar/e.txt 3018-3074). Dawnstar's
///         value: rock first, then any of 4, 16, 32 as 4 with bit 8 dropped, else bit 8 (javap/dawnstar/i.txt
///         1205-1253). Stormhold's: the grid's bit 1, else its bit 8, then 4 at every chest record of a dungeon or every
///         person record of the camp, chosen by the map id (javap/stormhold/i.txt 2698-2765, 2826-2885, 2955-3016). The
///         expected color of every fixture cell below was worked by hand from those sentences (TRAVELS-3D p6 API.md
///         2.5 and 4.1.1; the verifiers' literals, p6 VERIFY-stormhold.md 223-225 and VERIFY-dawnstar.md 228-244), not
///         read back from the code under test.
///     </para>
///     <para>
///         <b>Fixtures.</b> Every cell the tables do not list is 1 (rock). The grid bytes are written here in the
///         engine's order, byte <c>size * x + y</c> for cell (x, y), and the cells are asymmetric, so a transposed
///         reading moves a color. No monster record is flagged: these are the objects of a new game, before any view
///         pass, so neither game colors a monster red.
///     </para>
/// </remarks>
public sealed class TravelsGameMapTests
{
    private const int DungeonSize = 35;
    private const int HubSize = 19;
    private const int DungeonId = 2;
    private const int HubId = 1;

    // The games' colors, as literals.
    private static readonly (byte R, byte G, byte B) Black = (0, 0, 0);
    private static readonly (byte R, byte G, byte B) White = (255, 255, 255);
    private static readonly (byte R, byte G, byte B) Red = (255, 0, 0);
    private static readonly (byte R, byte G, byte B) Blue = (0, 0, 255);
    private static readonly (byte R, byte G, byte B) Purple = (204, 0, 255);

    // The same two as RGBA bytes, for the chirality pin.
    private static readonly byte[] PurplePixel = [204, 0, 255, 255];
    private static readonly byte[] BluePixel = [0, 0, 255, 255];

    /// <summary>Both games, for the facts that hold in each.</summary>
    private static readonly BethesdaGame[] BothGames = [BethesdaGame.Stormhold, BethesdaGame.Dawnstar];

    /// <summary>
    ///     The 35 x 35 dungeon (map 2): row y = 2 is the grid 0, 1, 2, 8, 16, 24, 32, 64 as the object step leaves it
    ///     (chests on their 16 cells), row y = 4 the cells on which the two rules part, (1, 0) and (0, 1) the chirality
    ///     pair. Each cell's colors: Stormhold's, then Dawnstar's.
    /// </summary>
    private static readonly FixtureCell[] DungeonCells =
    [
        new(1, 0, 8, Placed.None, 0, Purple, Purple),
        new(0, 1, 16, Placed.Chest, 0, Blue, Blue),
        new(0, 2, 0, Placed.None, 0, White, White),
        new(1, 2, 1, Placed.None, 0, Black, Black),
        new(2, 2, 2, Placed.Monster, 0, White, White),
        new(3, 2, 8, Placed.None, 0, Purple, Purple),
        new(4, 2, 16, Placed.Chest, 0, Blue, Blue),
        new(5, 2, 24, Placed.Chest, 0, Blue, Blue),
        new(6, 2, 32, Placed.None, 0, White, Blue),
        new(7, 2, 64, Placed.None, 0, White, White),
        new(0, 4, 16, Placed.None, 0, White, Blue),
        new(1, 4, 0, Placed.Chest, 0, Blue, White),
        new(2, 4, 1, Placed.Chest, 0, Blue, Black),
        new(3, 4, 17, Placed.Chest, 0, Blue, Black),
        new(4, 4, 4, Placed.None, 0, White, Blue),
        new(5, 4, 10, Placed.Monster, 0, Purple, Purple),
        new(6, 4, 18, Placed.Chest | Placed.Monster, 0, Blue, Blue),
        new(7, 4, 32, Placed.Person, 0, White, Blue)
    ];

    /// <summary>
    ///     The 19 x 19 hub (map 1): a chest record and grid bit 16 at (3, 2), people rows 0 and 1 at (4, 2) and (6, 2),
    ///     grid bit 32 without a record at (5, 2), and the Warden's cell (9, 9) open with no record. Each cell's colors:
    ///     Stormhold's, then Dawnstar's.
    /// </summary>
    private static readonly FixtureCell[] HubCells =
    [
        new(0, 2, 0, Placed.None, 0, White, White),
        new(1, 2, 1, Placed.None, 0, Black, Black),
        new(2, 2, 8, Placed.None, 0, Purple, Purple),
        new(3, 2, 16, Placed.Chest, 0, White, Blue),
        new(4, 2, 32, Placed.Person, 0, Blue, Blue),
        new(5, 2, 32, Placed.None, 0, White, Blue),
        new(6, 2, 0, Placed.Person, 1, Blue, White),
        new(9, 9, 0, Placed.None, 0, White, White)
    ];

    /// <summary>
    ///     The draw: exactly 1 black, exactly 0 white, then bit 2 red, bit 4 blue, bit 8 0xCC00FF, the first that holds
    ///     painting the cell. Controls: 3 and 9 fail a bit test for rock (it gives black); 6 fails blue tested before
    ///     red; 12 fails 8 tested before 4; 10 and 14 fail 4 or 8 tested before 2.
    /// </summary>
    /// <param name="value">The map value.</param>
    /// <param name="red">The expected red.</param>
    /// <param name="green">The expected green.</param>
    /// <param name="blue">The expected blue.</param>
    [Theory]
    [InlineData((byte)0, 255, 255, 255)]
    [InlineData((byte)1, 0, 0, 0)]
    [InlineData((byte)2, 255, 0, 0)]
    [InlineData((byte)3, 255, 0, 0)]
    [InlineData((byte)4, 0, 0, 255)]
    [InlineData((byte)5, 0, 0, 255)]
    [InlineData((byte)6, 255, 0, 0)]
    [InlineData((byte)8, 204, 0, 255)]
    [InlineData((byte)9, 204, 0, 255)]
    [InlineData((byte)10, 255, 0, 0)]
    [InlineData((byte)12, 0, 0, 255)]
    [InlineData((byte)14, 255, 0, 0)]
    public void Color_IsTheGamesDrawOrder(byte value, int red, int green, int blue)
    {
        var (r, g, b) = TravelsGameMap.Color(value);

        Assert.Equal((red, green, blue), ((int)r, (int)g, (int)b));
    }

    /// <summary>
    ///     A value that is not 0 or 1 and has none of the bits 2, 4 and 8 is painted nothing by the games (the cell
    ///     shows a backdrop that differs by game and map size), and neither value rule makes one. Control: a raw draw of
    ///     the stored grid, which would have to color the chest and person bits 16 and 32 and rock with a chest (17).
    /// </summary>
    /// <param name="value">The map value.</param>
    [Theory]
    [InlineData((byte)16)]
    [InlineData((byte)17)]
    [InlineData((byte)32)]
    [InlineData((byte)48)]
    [InlineData((byte)64)]
    public void Color_RefusesAValueTheGamePaintsNothingFor(byte value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsGameMap.Color(value));
    }

    /// <summary>
    ///     Dawnstar's value of a stored cell: rock first (1), then any of 4, 16 or 32 as 4 with bit 8 dropped, else the
    ///     stored bit 8. Controls: 17 fails the merge tested before the rock test (it gives 4); 12 and 24 fail 8 tested
    ///     before 4 (they give 8); 2 and 10 fail a value that keeps the unflagged monster bit (2 and 10).
    /// </summary>
    /// <param name="stored">The stored cell.</param>
    /// <param name="expected">The map value.</param>
    [Theory]
    [InlineData((byte)0, (byte)0)]
    [InlineData((byte)1, (byte)1)]
    [InlineData((byte)2, (byte)0)]
    [InlineData((byte)4, (byte)4)]
    [InlineData((byte)6, (byte)4)]
    [InlineData((byte)8, (byte)8)]
    [InlineData((byte)10, (byte)8)]
    [InlineData((byte)12, (byte)4)]
    [InlineData((byte)16, (byte)4)]
    [InlineData((byte)17, (byte)1)]
    [InlineData((byte)18, (byte)4)]
    [InlineData((byte)20, (byte)4)]
    [InlineData((byte)24, (byte)4)]
    [InlineData((byte)32, (byte)4)]
    [InlineData((byte)48, (byte)4)]
    [InlineData((byte)64, (byte)0)]
    public void DawnstarValue_IsRockThenTheMergeThenTheSpecialCell(byte stored, byte expected)
    {
        Assert.Equal(expected, TravelsGameMap.DawnstarValue(stored));
    }

    /// <summary>
    ///     Stormhold's base value of a stored cell: its bit 1 when set, else its bit 8; every other bit is dropped (the
    ///     objects come from the records). Controls: 16 and 32 fail Dawnstar's merge (it gives 4); 4 fails a base that
    ///     keeps bit 4; 24 fails a base that keeps the chest bit.
    /// </summary>
    /// <param name="stored">The stored cell.</param>
    /// <param name="expected">The base value.</param>
    [Theory]
    [InlineData((byte)0, (byte)0)]
    [InlineData((byte)1, (byte)1)]
    [InlineData((byte)2, (byte)0)]
    [InlineData((byte)4, (byte)0)]
    [InlineData((byte)8, (byte)8)]
    [InlineData((byte)9, (byte)1)]
    [InlineData((byte)16, (byte)0)]
    [InlineData((byte)17, (byte)1)]
    [InlineData((byte)24, (byte)8)]
    [InlineData((byte)32, (byte)0)]
    [InlineData((byte)64, (byte)0)]
    public void StormholdBase_IsRockElseTheSpecialCell(byte stored, byte expected)
    {
        Assert.Equal(expected, TravelsGameMap.StormholdBase(stored));
    }

    /// <summary>
    ///     The dungeon fixture through <see cref="TravelsGameMap.Picture" />: every listed cell in its game's color
    ///     (<see cref="DungeonCells" />), every other cell black, alpha 255. Controls, Stormhold: a grid-bit stand-in
    ///     (Dawnstar's rule for both games) colors (6, 2), (0, 4), (4, 4) and (7, 4) blue and (1, 4), (2, 4) and (3, 4)
    ///     white or black; Dawnstar: Stormhold's rule colors (6, 2), (0, 4), (4, 4) and (7, 4) white, and a merge before
    ///     the rock test colors (3, 4) blue.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dungeon_TakesEachGamesRule(bool dawnstar)
    {
        var picture = TravelsGameMap.Picture(Game(dawnstar), Dungeon());

        Assert.Equal((DungeonSize, DungeonSize), (picture.Width, picture.Height));
        Assert.Empty(Mismatches(picture, DungeonCells, dawnstar));
    }

    /// <summary>
    ///     The hub fixture through <see cref="TravelsGameMap.Picture" />: every listed cell in its game's color
    ///     (<see cref="HubCells" />), every other cell black. Stormhold's camp colors its two person records blue and
    ///     neither its chest record with grid bit 16 nor grid bit 32 without a record; Dawnstar reads the grid alone.
    ///     Controls: the camp chest (3, 2) and the record-less 32 (5, 2) fail a grid-bit stand-in for Stormhold; (6, 2)
    ///     fails a Dawnstar that reads people records; (9, 9) white with every unlisted cell black fails a Stormhold
    ///     that marks a people table of its own (the game's seven rows, row 6 at (9, 9)) instead of the people it is
    ///     given.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hub_TakesEachGamesRule(bool dawnstar)
    {
        var picture = TravelsGameMap.Picture(Game(dawnstar), Hub());

        Assert.Equal((HubSize, HubSize), (picture.Width, picture.Height));
        Assert.Empty(Mismatches(picture, HubCells, dawnstar));
    }

    /// <summary>
    ///     Stormhold chooses the records by the map id, never by the grid's size: the dungeon fixture labeled map 1
    ///     takes the camp's people and drops its chests, so the person cell (7, 4) is blue and the chest cells (0, 1)
    ///     and (1, 4) are white. Control: a branch on the size (19 the hub) treats this 35-cell grid as a dungeon and
    ///     colors the chests blue and the person white.
    /// </summary>
    [Fact]
    public void Stormhold_ChoosesTheRecordsByTheMapId()
    {
        var picture = TravelsGameMap.Picture(BethesdaGame.Stormhold, Dungeon() with { MapId = HubId });

        Assert.Equal(Opaque(Blue), Pixel(picture, 7, 4));
        Assert.Equal(Opaque(White), Pixel(picture, 0, 1));
        Assert.Equal(Opaque(White), Pixel(picture, 1, 4));
    }

    /// <summary>
    ///     <see cref="TravelsGameMap.Values" /> draws exactly the people it is given: the hub fixture with a row-6
    ///     record at (9, 9) (the Warden visiting) gives Stormhold the value 4 there, blue, and Dawnstar, which reads no
    ///     record, 0, white; without that record both are white. Controls: a row filter that drops row 6 leaves
    ///     Stormhold white with the record; a Dawnstar that reads people records turns the cell blue.
    /// </summary>
    [Fact]
    public void Values_DrawsExactlyThePeopleItIsGiven()
    {
        var at = HubSize * 9 + 9;
        var visiting = Hub(new TravelsPersonRecord(HubId, 6, "p", "p", 9, 9));

        Assert.Equal((byte)4, TravelsGameMap.Values(BethesdaGame.Stormhold, visiting)[at]);
        Assert.Equal(Opaque(Blue), Pixel(TravelsGameMap.Picture(BethesdaGame.Stormhold, visiting), 9, 9));
        Assert.Equal((byte)0, TravelsGameMap.Values(BethesdaGame.Dawnstar, visiting)[at]);
        Assert.Equal(Opaque(White), Pixel(TravelsGameMap.Picture(BethesdaGame.Dawnstar, visiting), 9, 9));

        var absent = Hub();
        Assert.Equal((byte)0, TravelsGameMap.Values(BethesdaGame.Stormhold, absent)[at]);
        Assert.Equal(Opaque(White), Pixel(TravelsGameMap.Picture(BethesdaGame.Stormhold, absent), 9, 9));
        Assert.Equal(Opaque(White), Pixel(TravelsGameMap.Picture(BethesdaGame.Dawnstar, absent), 9, 9));
    }

    /// <summary>
    ///     <see cref="TravelsGameMap.Values" /> hands its values out in the engine's order, byte <c>size * x + y</c> for
    ///     cell (x, y), read at an asymmetric pair of the hub fixture: cell (6, 2), open with person row 1, is byte
    ///     19 x 6 + 2 = 116, value 4 in Stormhold and 0 in Dawnstar; cell (2, 6), an unlisted rock cell, is byte
    ///     19 x 2 + 6 = 44, value 1 in both. Control: row-major values (byte <c>size * y + x</c>) give 1 at byte 116 in
    ///     both games, and 4 (Stormhold) or 0 (Dawnstar) at byte 44; the picture alone cannot see it when the picture
    ///     reads the same order.
    /// </summary>
    [Fact]
    public void Values_AreInTheEnginesOrder()
    {
        var hub = Hub();
        var stormhold = TravelsGameMap.Values(BethesdaGame.Stormhold, hub);
        var dawnstar = TravelsGameMap.Values(BethesdaGame.Dawnstar, hub);

        Assert.Equal(HubSize * HubSize, stormhold.Length);
        Assert.Equal((byte)4, stormhold[116]);
        Assert.Equal((byte)1, stormhold[44]);
        Assert.Equal((byte)0, dawnstar[116]);
        Assert.Equal((byte)1, dawnstar[44]);
    }

    /// <summary>
    ///     The picture's row y is the map's row y and its column x the map's column x: in the dungeon fixture, cell
    ///     (1, 0) holds 8 and cell (0, 1) a chest on 16, so byte offset 4 (pixel x 1, y 0) is (204, 0, 255, 255) and
    ///     offset 140 (pixel x 0, y 1) is (0, 0, 255, 255), in both games. Control: a transposed or column-major picture
    ///     swaps the two.
    /// </summary>
    [Fact]
    public void Picture_IsRowYColumnX()
    {
        foreach (var game in BothGames)
        {
            var pixels = TravelsGameMap.Picture(game, Dungeon()).Pixels;

            Assert.Equal(PurplePixel, pixels.Slice(4, 4).ToArray());
            Assert.Equal(BluePixel, pixels.Slice(140, 4).ToArray());
        }
    }

    /// <summary>
    ///     No value has bit 2 and no pixel is red, in both games, though the dungeon fixture holds three monster records
    ///     on cells with grid bit 2 ((2, 2) on 2, (5, 4) on 10, (6, 4) on 18): no view pass has flagged them. The draw
    ///     itself still paints a value with bit 2 red, as the games do. Control: a port that marks every monster (2
    ///     ORed at each record or each grid bit 2) turns (2, 2) and (5, 4) red.
    /// </summary>
    [Fact]
    public void Values_NeverDrawsAMonsterRed()
    {
        foreach (var game in BothGames)
        {
            var objects = Dungeon();
            Assert.Equal(3, objects.Monsters.Length);

            Assert.All(TravelsGameMap.Values(game, objects), static value => Assert.Equal(0, value & 2));
            var pixels = TravelsGameMap.Picture(game, objects).Pixels.ToArray();
            for (var at = 0; at < pixels.Length; at += 4)
            {
                Assert.False(pixels[at] == 255 && pixels[at + 1] == 0 && pixels[at + 2] == 0,
                    string.Create(CultureInfo.InvariantCulture, $"{game} pixel {at / 4} is red"));
            }
        }

        Assert.Equal(Red, TravelsGameMap.Color(2));
    }

    /// <summary>
    ///     The refusals, each of its exact type: null objects (<see cref="ArgumentNullException" />); a map whose walls
    ///     were refused, no grid, in either game (<see cref="ArgumentException" />); another game
    ///     (<see cref="ArgumentOutOfRangeException" />); a record Stormhold reads standing outside the map, a dungeon
    ///     chest at (35, 0) or (0, -1) or a camp person at (0, 19) (<see cref="ArgumentException" />). Dawnstar reads no
    ///     record, so its dungeon with the chest at (35, 0) draws its 1,225 values. Stormhold checks exactly the records
    ///     it reads: an off-map person or monster in a dungeon, or an off-map chest in the camp, is not read and does not
    ///     throw (1,225 and 361 values). Controls: a null check of the grid that throws
    ///     <see cref="ArgumentNullException" />; a record left to the grid's indexer
    ///     (<see cref="ArgumentOutOfRangeException" />) or to an unchecked offset (an index error at (35, 0), and for
    ///     the camp's (0, 19) the silent write of cell (1, 0)); a Dawnstar that checks records it never reads; a
    ///     Stormhold that checks record lists it never reads (a dungeon's people or monsters, the camp's chests).
    /// </summary>
    [Fact]
    public void Values_RefusesWhatIsNotOneOfTheseMaps()
    {
        var dungeon = Dungeon();
        var walled = dungeon with { Grid = null };
        var eastOfTheMap = dungeon with { Chests = [.. dungeon.Chests, Chest(DungeonId, 35, 0)] };
        var northOfTheMap = dungeon with { Chests = [.. dungeon.Chests, Chest(DungeonId, 0, -1)] };
        var personEastOfTheMap = dungeon with
        {
            People = [.. dungeon.People, new TravelsPersonRecord(DungeonId, 0, "p", "p", 35, 0)]
        };
        var monsterEastOfTheMap = dungeon with
        {
            Monsters = [.. dungeon.Monsters, new TravelsMonsterRecord(DungeonId, 0, 35, 0, 1, "m", 0, null)]
        };
        var hub = Hub();
        var southOfTheCamp = hub with { People = [.. hub.People, new TravelsPersonRecord(HubId, 5, "p", "p", 0, 19)] };
        var chestSouthOfTheCamp = hub with { Chests = [.. hub.Chests, Chest(HubId, 0, 19)] };

        Assert.Throws<ArgumentNullException>(() => TravelsGameMap.Values(BethesdaGame.Stormhold, null!));
        Assert.Throws<ArgumentException>(() => TravelsGameMap.Values(BethesdaGame.Stormhold, walled));
        Assert.Throws<ArgumentException>(() => TravelsGameMap.Values(BethesdaGame.Dawnstar, walled));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsGameMap.Values(BethesdaGame.Shadowkey, dungeon));
        Assert.Throws<ArgumentException>(() => TravelsGameMap.Values(BethesdaGame.Stormhold, eastOfTheMap));
        Assert.Throws<ArgumentException>(() => TravelsGameMap.Values(BethesdaGame.Stormhold, northOfTheMap));
        Assert.Throws<ArgumentException>(() => TravelsGameMap.Values(BethesdaGame.Stormhold, southOfTheCamp));
        Assert.Throws<ArgumentException>(() => TravelsGameMap.Picture(BethesdaGame.Stormhold, eastOfTheMap));
        Assert.Equal(DungeonSize * DungeonSize, TravelsGameMap.Values(BethesdaGame.Dawnstar, eastOfTheMap).Length);
        Assert.Equal(1225, TravelsGameMap.Values(BethesdaGame.Stormhold, personEastOfTheMap).Length);
        Assert.Equal(1225, TravelsGameMap.Values(BethesdaGame.Stormhold, monsterEastOfTheMap).Length);
        Assert.Equal(361, TravelsGameMap.Values(BethesdaGame.Stormhold, chestSouthOfTheCamp).Length);
    }

    /// <summary>The game of a theory's arm.</summary>
    private static BethesdaGame Game(bool dawnstar)
    {
        return dawnstar ? BethesdaGame.Dawnstar : BethesdaGame.Stormhold;
    }

    /// <summary>The dungeon fixture (<see cref="DungeonCells" />), map 2.</summary>
    private static TravelsMapObjects Dungeon()
    {
        return Fixture(DungeonId, DungeonSize, DungeonCells, null);
    }

    /// <summary>The hub fixture (<see cref="HubCells" />), map 1, with an optional extra person.</summary>
    private static TravelsMapObjects Hub(TravelsPersonRecord? extra = null)
    {
        return Fixture(HubId, HubSize, HubCells, extra);
    }

    /// <summary>
    ///     A map's objects: every cell rock but the listed ones, written in the engine's order here (byte
    ///     <c>size * x + y</c>), and one record per listed chest, monster and person.
    /// </summary>
    private static TravelsMapObjects Fixture(int mapId, int size, IReadOnlyList<FixtureCell> cells,
        TravelsPersonRecord? extra)
    {
        var bytes = new byte[size * size];
        Array.Fill(bytes, (byte)1);
        var monsters = ImmutableArray.CreateBuilder<TravelsMonsterRecord>();
        var chests = ImmutableArray.CreateBuilder<TravelsChestRecord>();
        var people = ImmutableArray.CreateBuilder<TravelsPersonRecord>();
        foreach (var cell in cells)
        {
            bytes[size * cell.X + cell.Y] = cell.Stored;
            if ((cell.Records & Placed.Chest) != 0)
            {
                chests.Add(Chest(mapId, cell.X, cell.Y));
            }

            if ((cell.Records & Placed.Monster) != 0)
            {
                monsters.Add(new TravelsMonsterRecord(mapId, 0, cell.X, cell.Y, 1, "m", 0, null));
            }

            if ((cell.Records & Placed.Person) != 0)
            {
                people.Add(new TravelsPersonRecord(mapId, cell.PersonRow, "p", "p", cell.X, cell.Y));
            }
        }

        if (extra is not null)
        {
            people.Add(extra);
        }

        return new TravelsMapObjects(mapId, TravelsObjectState.NewGame, monsters.ToImmutable(), chests.ToImmutable(),
            people.ToImmutable(), new TravelsInteriorGrid(size, bytes), new TravelsObjectProvenance("test", 0, 0, null));
    }

    /// <summary>A chest record on a cell.</summary>
    private static TravelsChestRecord Chest(int mapId, int x, int y)
    {
        return new TravelsChestRecord(mapId, 0, 0, x, y, 0, 1, 0, "no item", null, 1);
    }

    /// <summary>
    ///     Every cell of a picture whose RGBA is not the expected one: a listed cell's color for the game, every other
    ///     cell black, alpha 255 throughout.
    /// </summary>
    private static List<string> Mismatches(DecodedImage picture, IReadOnlyList<FixtureCell> cells, bool dawnstar)
    {
        var listed = cells.ToDictionary(static cell => (cell.X, cell.Y),
            cell => dawnstar ? cell.Dawnstar : cell.Stormhold);
        var mismatches = new List<string>();
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                var expected = Opaque(listed.TryGetValue((x, y), out var color) ? color : Black);
                var actual = Pixel(picture, x, y);
                if (actual != expected)
                {
                    mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                        $"({x}, {y}): {actual} where {expected} is expected"));
                }
            }
        }

        return mismatches;
    }

    /// <summary>A color with alpha 255.</summary>
    private static (byte R, byte G, byte B, byte A) Opaque((byte R, byte G, byte B) color)
    {
        return (color.R, color.G, color.B, 255);
    }

    /// <summary>The RGBA of pixel (x, y), read at <c>(y * width + x) * 4</c>.</summary>
    private static (byte R, byte G, byte B, byte A) Pixel(DecodedImage picture, int x, int y)
    {
        var pixels = picture.Pixels.Span;
        var at = (y * picture.Width + x) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
    }

    /// <summary>The records a fixture cell carries.</summary>
    [Flags]
    private enum Placed
    {
        None = 0,
        Chest = 1,
        Monster = 2,
        Person = 4
    }

    /// <summary>One listed fixture cell: its stored value, its records and its expected color in each game.</summary>
    /// <param name="X">The column.</param>
    /// <param name="Y">The row.</param>
    /// <param name="Stored">The stored cell.</param>
    /// <param name="Records">The records on it.</param>
    /// <param name="PersonRow">The people-table row of its person record.</param>
    /// <param name="Stormhold">Stormhold's color.</param>
    /// <param name="Dawnstar">Dawnstar's color.</param>
    private sealed record FixtureCell(
        int X,
        int Y,
        byte Stored,
        Placed Records,
        int PersonRow,
        (byte R, byte G, byte B) Stormhold,
        (byte R, byte G, byte B) Dawnstar);
}
