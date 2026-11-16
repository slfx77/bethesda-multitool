using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     <see cref="TravelsObjectGenerator" /> on the synthetic dungeon and its scripted draws
///     (<see cref="TravelsObjectTestData" />): every expected record, cell and count is worked out by hand from the
///     specifications (TRAVELS-3D S3-objects-dawnstar and S3-objects-stormhold); not from a run. Consistency checks of
///     the C# against the written rules, not against the games (the opt-in <see cref="TravelsObjectRetailTests" /> are).
/// </summary>
public sealed class TravelsObjectGeneratorTests
{
    /// <summary>The monster types of rooms 0 to 14 (S3-objects-dawnstar 1.7 row 8, tiers of the scripted rolls).</summary>
    private static readonly int[] ExpectedTypes = [13, 5, 4, 12, 12, 5, 4, 5, 5, 12, 4, 4, 13, 4, 5];

    /// <summary>The room points, rooms 0 to 14.</summary>
    private static readonly (int X, int Y)[] Points =
    [
        (5, 4), (10, 4), (16, 4), (22, 4), (28, 4), (4, 10), (10, 10), (16, 10), (22, 10), (28, 10), (4, 16),
        (10, 16), (16, 16), (22, 16), (28, 16)
    ];

    /// <summary>The scripted keys, rooms 0 to 14.</summary>
    private static readonly int[] Keys = [500, 900, 100, 900, 50, 700, 10, 20, 800, 30, 40, 60, 70, 80, 90];

    /// <summary>Every room index after the stable descending sort of <see cref="Keys" />.</summary>
    private static readonly int[] SortedRooms = [1, 3, 8, 5, 0, 2, 14, 13, 12, 11, 4, 10, 9, 7, 6];

    /// <summary>The chest rooms, positions 0 to 4.</summary>
    private static readonly int[] ChestRooms = [1, 3, 8, 5, 0];

    /// <summary>The chest positions in order.</summary>
    private static readonly int[] Positions = [0, 1, 2, 3, 4];

    /// <summary>Equal keys keep the lower room first.</summary>
    private static readonly int[] TiedKeys = [7, 7, 9, 7];

    /// <summary>The stable descending order of <see cref="TiedKeys" />.</summary>
    private static readonly int[] TiedOrder = [2, 0, 1, 3];

    /// <summary>Dawnstar's five chest records in position order.</summary>
    private static readonly byte[][] DawnstarChests =
    [
        [10, 3, 0, 0x89, 4, 0, 11, 0],
        [21, 4, 0, 9, 86, 0, 12, 2],
        [22, 10, 0, 0x49, 0xC8, 0, 13, 0],
        [3, 9, 0, 0x49, 77, 0, 14, 0],
        [4, 3, 0, 0x89, 5, 0, 15, 0]
    ];

    /// <summary>Stormhold's chest 4 after its redraw.</summary>
    private static readonly byte[] StormholdChest4 = [5, 4, 0, 0x89, 5, 0, 15, 0];

    /// <summary>Room 0's monster: serial 31, type 13, byte 113, (5, 4), flag 0, map 4, 20 zeros.</summary>
    private static readonly byte[] Room0Monster = [0, 31, 13, 113, 5, 4, 0, 4, .. new byte[20]];

    /// <summary>Room 8's monster: serial 39, type 5, byte 105, (22, 10), flag 0, map 4, 20 zeros.</summary>
    private static readonly byte[] Room8Monster = [0, 39, 5, 105, 22, 10, 0, 4, .. new byte[20]];

    /// <summary>Map 37's types, rooms 0 to 14 (row 35: 38, 39, 40, 35; room 14 the fixed 41).</summary>
    private static readonly int[] Map37Types = [35, 39, 38, 40, 40, 39, 38, 39, 39, 40, 38, 38, 35, 38, 41];

    /// <summary>A 130-row loot table's non-zero cells: row 0 column 1 = 7; row 10 columns 1 and 2 = 86 and 2.</summary>
    private static readonly (int Row, int Column, int Value)[] TallDropCells = [(0, 1, 7), (10, 1, 86), (10, 2, 2)];

    /// <summary>A two-column loot table's non-zero cell: row 10 column 1 = 86.</summary>
    private static readonly (int Row, int Column, int Value)[] NarrowDropCells = [(10, 1, 86)];

    /// <summary>
    ///     Dawnstar's 15 monsters stand on the room points in room order, with the scripted types, the serials 31 to 45
    ///     (counters at 30) and byte 3 = 100 + type; rooms 0 and 8 byte for byte. Control: a monster on the room's origin
    ///     (x0, y0) gives (3, 3) for room 0 (S3-objects-dawnstar 9, mutation 5).
    /// </summary>
    [Fact]
    public void Dawnstar_PlacesTheScriptedMonstersInRoomOrder()
    {
        var objects = Place(TravelsObjectRules.Dawnstar, TravelsObjectTestData.DawnstarDraws);

        Assert.True(objects.IsPlaced);
        Assert.Equal(15, objects.Monsters.Length);
        for (var room = 0; room < 15; room++)
        {
            var monster = objects.Monsters[room];
            Assert.Equal(room, monster.Room);
            Assert.Equal(Points[room], (monster.X, monster.Y));
            Assert.Equal(ExpectedTypes[room], monster.Type);
            Assert.Equal((byte)(100 + ExpectedTypes[room]), monster.TableByte);
            Assert.Equal((short)(31 + room), monster.Serial);
            Assert.Equal(TravelsObjectTestData.MapId, monster.MapId);
        }

        Assert.Equal(Room0Monster, Bytes(objects.Monsters[0].Bytes()));
        Assert.Equal(Room8Monster, Bytes(objects.Monsters[8].Bytes()));
        Assert.Equal("M13", objects.Monsters[0].TypeName);
    }

    /// <summary>
    ///     Room 4's roll comes from the minimum int: form C gives 9, tier 2, type 12. Control: form A (the absolute
    ///     value before the remainder keeps the minimum int, remainder -8, roll -7, tier 0) gives type 4.
    /// </summary>
    [Fact]
    public void Dawnstar_TheMinDrawRollsNine()
    {
        var objects = Place(TravelsObjectRules.Dawnstar, TravelsObjectTestData.DawnstarDraws);

        Assert.Equal(9, TravelsObjectMath.FormC(int.MinValue, 10));
        Assert.Equal(2, TravelsObjectRules.Tier(9));
        Assert.Equal(12, objects.Monsters[4].Type);
        var formA = 1 + JavaInt.Remainder(JavaInt.Abs(int.MinValue), 10);
        Assert.Equal(-7, formA);
        Assert.Equal(4, TravelsObjectRules.MonsterType(9, TravelsObjectRules.Tier(formA)));
    }

    /// <summary>
    ///     The chest rooms are the first five of the stable descending order: rooms 1, 3, 8, 5, 0; equal keys keep the
    ///     lower room first. Controls: ascending gives 6, 7, 9, 10, 4; moving past "less or equal" puts room 3 first;
    ///     positions 1 to 5 give 3, 8, 5, 0, 2 (S3-objects-dawnstar 9, mutations 1, 2, 4).
    /// </summary>
    [Fact]
    public void Dawnstar_ChestRooms_AreTheStableDescendingOrder()
    {
        Assert.Equal(SortedRooms, TravelsObjectGenerator.ChestOrder(Keys));
        Assert.Equal(TiedOrder, TravelsObjectGenerator.ChestOrder(TiedKeys));

        var objects = Place(TravelsObjectRules.Dawnstar, TravelsObjectTestData.DawnstarDraws);
        Assert.Equal(ChestRooms, objects.Chests.Select(static chest => chest.Room).ToArray());
        Assert.Equal(Positions, objects.Chests.Select(static chest => chest.Position).ToArray());
    }

    /// <summary>
    ///     The first chest takes the span from the first to the last matching item (items 2 and 5, span 4): draw 6
    ///     gives index 2 of the span, item 4, which does not match. Control: the filtered list of the two matches gives
    ///     index 0, item 2 (S3-objects-dawnstar 8.7; S3-objects-stormhold mutation 20).
    /// </summary>
    [Fact]
    public void Dawnstar_TheFirstChest_TakesTheSpanNotTheMatches()
    {
        var objects = Place(TravelsObjectRules.Dawnstar, TravelsObjectTestData.DawnstarDraws);

        var gift = objects.Chests[0];
        Assert.Equal(4, gift.Contents);
        Assert.Equal(4, gift.ContentsByte);
        Assert.Equal(0, gift.SecondByte);
        Assert.Equal("I4", gift.ContentsName);
    }

    /// <summary>
    ///     The five chest records byte for byte. Controls, each a rule change that moves one byte: byte 2 = 1 for chest 0
    ///     (mutation 16); level shifted 6 OR tier gives 0x42 for chest 0's byte 3 (mutation 17); byte 7 always the second
    ///     byte gives 255 for chest 2 (mutation 15); column 2 for P 76 to 90 gives 33 for chest 3 (mutation 13); row =
    ///     roll + level - 1 gives row 11 for chest 1, byte 4 0 (mutation 14).
    /// </summary>
    [Fact]
    public void Dawnstar_Chests_ByteForByte()
    {
        var objects = Place(TravelsObjectRules.Dawnstar, TravelsObjectTestData.DawnstarDraws);

        Assert.Equal(5, objects.Chests.Length);
        for (var position = 0; position < 5; position++)
        {
            Assert.Equal(DawnstarChests[position], Bytes(objects.Chests[position].Bytes()));
            Assert.Equal(9, objects.Chests[position].Level);
            Assert.Equal(1, objects.Chests[position].CellAttempts);
        }

        Assert.Equal(598, objects.Chests[1].Contents);
        Assert.Equal(-56, objects.Chests[2].Contents);
        Assert.Equal("no item", objects.Chests[2].ContentsName);
        Assert.Equal("I5", objects.Chests[4].ContentsName);
    }

    /// <summary>
    ///     Dawnstar keeps a chest drawn on the special cell (its retry needs bits 8 AND 32): chest 4 at (4, 3), cell 24,
    ///     one attempt, 58 draws. The 60-draw Stormhold script is fed so that the control has its draws. Control:
    ///     Stormhold's retry rule in Dawnstar takes 2 more draws (60) and moves the chest (S3-objects-dawnstar 8.2).
    /// </summary>
    [Fact]
    public void Dawnstar_ChestOnTheSpecialCell_IsKept()
    {
        var objects = Place(TravelsObjectRules.Dawnstar, TravelsObjectTestData.StormholdDraws);

        Assert.Equal((4, 3), (objects.Chests[4].X, objects.Chests[4].Y));
        Assert.Equal(1, objects.Chests[4].CellAttempts);
        Assert.Equal(58, objects.Provenance.DrawCount);
        Assert.Equal(5, objects.Provenance.CellAttempts);
        Assert.NotNull(objects.Grid);
        Assert.Equal((TravelsCellBits)24, objects.Grid[4, 3]);
    }

    /// <summary>
    ///     Stormhold redraws a chest drawn on the special cell (its retry needs bit 8): chest 4 goes to (5, 4), room 0's
    ///     point (cell 18), after two attempts; 60 draws, A = 6 (48 + 2A). Control: Dawnstar's rule leaves it at (4, 3).
    /// </summary>
    [Fact]
    public void Stormhold_RedrawsOnTheSpecialCell()
    {
        var objects = Place(TravelsObjectRules.Stormhold, TravelsObjectTestData.StormholdDraws);

        Assert.Equal(StormholdChest4, Bytes(objects.Chests[4].Bytes()));
        Assert.Equal(2, objects.Chests[4].CellAttempts);
        Assert.Equal(60, objects.Provenance.DrawCount);
        Assert.Equal(6, objects.Provenance.CellAttempts);
        Assert.Equal(48 + 2 * objects.Provenance.CellAttempts, objects.Provenance.DrawCount);
        Assert.NotNull(objects.Grid);
        Assert.Equal(TravelsCellBits.Warp, objects.Grid[4, 3]);
        Assert.Equal((TravelsCellBits)18, objects.Grid[5, 4]);
        for (var position = 0; position < 4; position++)
        {
            Assert.Equal(DawnstarChests[position], Bytes(objects.Chests[position].Bytes()));
        }
    }

    /// <summary>
    ///     Stormhold's map 37 (level 36, row 35: 38, 39, 40, 35; 41 monster types, row 40 byte 14 = 141) gives its last
    ///     room type 41 with no draw: the script without draw 15 places the same rooms' types 35, 39, 38, 40, 40, 39, 38,
    ///     39, 39, 40, 38, 38, 35, 38 and then 41, 59 draws; chest 0's lock byte (2 &lt;&lt; 6) OR 36 = 0xA4 and its
    ///     contents 0, "no item" (no item has type 11 and value 5). The tier rule reads "1 to 4" as "at most 4" so that
    ///     any roll is defined (a choice; only form A could give less than 1). Control: a roll for room 14 takes draw 16
    ///     as a roll and shifts every chest (S3-objects-stormhold 8.10, mutation 9).
    /// </summary>
    [Fact]
    public void Stormhold_Map37_LastRoomIsType41WithoutADraw()
    {
        var objects = TravelsObjectGenerator.Place(TravelsObjectRules.Stormhold, TravelsObjectTestData.Interior(37),
            TravelsObjectTestData.Script(TravelsObjectTestData.Map37Draws),
            TravelsObjectTestData.Tables(TravelsObjectTestData.WorldMonsterTypes), new TravelsObjectCounters(0, 0),
            TravelsObjectState.NewGame);

        Assert.True(objects.IsPlaced);
        Assert.Equal(Map37Types, objects.Monsters.Select(static monster => monster.Type).ToArray());
        Assert.Equal(141, objects.Monsters[14].TableByte);
        Assert.Equal(59, objects.Provenance.DrawCount);
        Assert.Equal(0xA4, objects.Chests[0].LockByte);
        Assert.Equal(36, objects.Chests[0].Level);
        Assert.Equal(0, objects.Chests[0].Contents);
        Assert.Equal("no item", objects.Chests[0].ContentsName);
        Assert.Equal(TravelsObjectRules.FixedLastType, TravelsObjectRules.Stormhold.FixedType(37, 14));
        Assert.Null(TravelsObjectRules.Dawnstar.FixedType(37, 14));
    }

    /// <summary>
    ///     The serial counters narrow to a short: after 32,767 the next monster serial is -32,768, record bytes 0x80
    ///     0x00 (S3-objects-stormhold 8.8). Control: an int counter gives 32,768, whose bytes are the same; the serial
    ///     itself tells them apart.
    /// </summary>
    [Fact]
    public void Counters_NarrowToAShort()
    {
        var counters = new TravelsObjectCounters(short.MaxValue, short.MaxValue);
        var serial = counters.NextMonster();

        Assert.Equal(short.MinValue, serial);
        Assert.Equal(short.MinValue, counters.Monster);
        Assert.Equal(short.MinValue, counters.NextItem());
        var bytes = Bytes(new TravelsMonsterRecord(4, 0, 5, 4, 13, "M13", 113, serial).Bytes());
        Assert.Equal(0x80, bytes[0]);
        Assert.Equal(0x00, bytes[1]);
    }

    /// <summary>
    ///     The objects' grid carries bit 2 on the 15 points and bit 16 on the five chest cells: (10, 3), (21, 4), (3, 9)
    ///     16; (22, 10) 18; Dawnstar's (4, 3) 24; every other cell as the walls left it. The interior's own grid is
    ///     unchanged (the bits go to a copy). Control: writing into the interior's grid changes its digest.
    /// </summary>
    [Fact]
    public void Grid_CarriesTheObjectBits()
    {
        var interior = TravelsObjectTestData.Interior(TravelsObjectTestData.MapId);
        var walls = interior.Grid;
        Assert.NotNull(walls);
        var before = walls.Sha256;
        var objects = TravelsObjectGenerator.Place(TravelsObjectRules.Dawnstar, interior,
            TravelsObjectTestData.Script(TravelsObjectTestData.DawnstarDraws),
            TravelsObjectTestData.Tables(TravelsObjectTestData.DungeonMonsterTypes), new TravelsObjectCounters(30, 10),
            TravelsObjectState.NewGame);

        var expected = TravelsObjectTestData.GridBytes();
        foreach (var (x, y) in Points)
        {
            expected[TravelsInteriorGrid.Offset(TravelsObjectTestData.Size, x, y)] |= (byte)TravelsCellBits.Monster;
        }

        foreach (var chest in DawnstarChests)
        {
            expected[TravelsInteriorGrid.Offset(TravelsObjectTestData.Size, chest[0], chest[1])] |=
                (byte)TravelsCellBits.Chest;
        }

        Assert.NotNull(objects.Grid);
        Assert.Equal(expected, objects.Grid.Cells.ToArray());
        Assert.Equal((TravelsCellBits)18, objects.Grid[22, 10]);
        Assert.Equal((TravelsCellBits)24, objects.Grid[4, 3]);
        Assert.Equal(TravelsCellBits.Monster, objects.Grid[5, 4]);
        Assert.Equal(before, walls.Sha256);
        Assert.Equal(TravelsCellBits.Open, walls[5, 4]);
    }

    /// <summary>
    ///     A type above the monster table's count is where the game throws (S3-objects-dawnstar 8.8): with 12 types,
    ///     room 0's type 13 refuses the map with the exact reason, no records, the walls' grid, one draw made. Control:
    ///     a throw out of <see cref="TravelsObjectGenerator.Place" />.
    /// </summary>
    [Fact]
    public void RefusesATypeAboveTheTable()
    {
        var interior = TravelsObjectTestData.Interior(TravelsObjectTestData.MapId);
        var objects = TravelsObjectGenerator.Place(TravelsObjectRules.Dawnstar, interior,
            TravelsObjectTestData.Script(TravelsObjectTestData.DawnstarDraws), TravelsObjectTestData.Tables(12),
            new TravelsObjectCounters(30, 10), TravelsObjectState.NewGame);

        Assert.False(objects.IsPlaced);
        Assert.Equal("the game would stop here: monstersin.dat has 12 types and map 4 draws type 13",
            objects.Provenance.Refusal);
        Assert.Empty(objects.Monsters);
        Assert.Empty(objects.Chests);
        Assert.Same(interior.Grid, objects.Grid);
        Assert.Equal(1, objects.Provenance.DrawCount);
        Assert.True(TravelsObjectGenerator.TryGameStop(objects, out var detail));
        Assert.Equal("monstersin.dat has 12 types and map 4 draws type 13", detail);
    }

    /// <summary>
    ///     A dungeon of fewer than five rooms is refused loudly (the game always has 15 and would throw choosing the
    ///     chest rooms, S3-objects-dawnstar 8.10). Control: five rooms are accepted.
    /// </summary>
    [Fact]
    public void RefusesFewerThanFiveRooms()
    {
        var four = TravelsObjectTestData.InteriorWithRooms(TravelsObjectTestData.MapId,
            [.. TravelsObjectTestData.Rooms().Take(4)]);

        Assert.Throws<ArgumentException>(() => TravelsObjectGenerator.Place(TravelsObjectRules.Dawnstar, four,
            TravelsObjectTestData.Script(TravelsObjectTestData.DawnstarDraws),
            TravelsObjectTestData.Tables(TravelsObjectTestData.DungeonMonsterTypes), null, TravelsObjectState.NewGame));
    }

    /// <summary>
    ///     The row clamp narrows the row count to a signed byte (S3-objects-dawnstar 8.8; S3-objects-stormhold 8.7): a
    ///     130-row table narrows to -126, the high clamp gives -127 and the low clamp 0, so chest 1 (P 75 column 1, row
    ///     10) reads row 0: contents 7. Control: the row count unnarrowed, or narrowed to an unsigned byte (130), reads
    ///     row 10: 86 OR 2 &lt;&lt; 8 = 598.
    /// </summary>
    [Fact]
    public void Dawnstar_TheRowClampNarrowsTheRowCountToASignedByte()
    {
        var tables = TravelsObjectTestData.Tables(TravelsObjectTestData.DungeonMonsterTypes,
            TravelsObjectTestData.Drops(130, 5, TallDropCells));
        var objects = TravelsObjectGenerator.Place(TravelsObjectRules.Dawnstar,
            TravelsObjectTestData.Interior(TravelsObjectTestData.MapId),
            TravelsObjectTestData.Script(TravelsObjectTestData.DawnstarDraws), tables, new TravelsObjectCounters(30, 10),
            TravelsObjectState.NewGame);

        Assert.True(objects.IsPlaced);
        Assert.Equal(-126, TravelsObjectMath.ToSignedByte(130));
        Assert.Equal(7, objects.Chests[1].Contents);
        Assert.Equal(58, objects.Provenance.DrawCount);
    }

    /// <summary>
    ///     Two monsters on one cell (room 1 a copy of room 0, both on (5, 4)): Dawnstar's table is keyed "x,y", so the
    ///     later record replaces the earlier: 14 records, the one on (5, 4) room 1 with serial 32, none with serial 31;
    ///     Stormhold keeps both, 15 records (S3-objects-dawnstar 4.5, 8.9; S3-objects-stormhold O2, 8.4). The cell holds
    ///     bit 2 in both games, and bit 16 too in Stormhold, whose chest 4 is redrawn to (5, 4). Controls: no replacement
    ///     in Dawnstar (15), the replacement in Stormhold (14), the later record dropped instead of the earlier (serial
    ///     31).
    /// </summary>
    [Fact]
    public void Monsters_OnOneCell_DawnstarKeepsTheLater_StormholdKeepsBoth()
    {
        var rooms = TravelsObjectTestData.Rooms();
        var twin = rooms.SetItem(1, rooms[0]);

        var dawnstar = Place(TravelsObjectRules.Dawnstar, twin, TravelsObjectTestData.DawnstarDraws);
        var stormhold = Place(TravelsObjectRules.Stormhold, twin, TravelsObjectTestData.StormholdDraws);

        Assert.True(dawnstar.IsPlaced);
        Assert.Equal(14, dawnstar.Monsters.Length);
        var survivor = Assert.Single(dawnstar.Monsters, static monster => monster.X == 5 && monster.Y == 4);
        Assert.Equal(1, survivor.Room);
        Assert.Equal((short)32, survivor.Serial);
        Assert.DoesNotContain(dawnstar.Monsters, static monster => monster.Serial == 31);
        Assert.NotNull(dawnstar.Grid);
        Assert.Equal(TravelsCellBits.Monster, dawnstar.Grid[5, 4]);

        Assert.True(stormhold.IsPlaced);
        Assert.Equal(15, stormhold.Monsters.Length);
        Assert.Equal(2, stormhold.Monsters.Count(static monster => monster.X == 5 && monster.Y == 4));
        Assert.NotNull(stormhold.Grid);
        Assert.Equal((TravelsCellBits)18, stormhold.Grid[5, 4]);
    }

    /// <summary>
    ///     A dropped-item read outside the table is where the game throws: with a 12 x 2 table, chest 1 (column 1) also
    ///     reads column 2, and the map is refused with the exact reason after 37 draws (15 rolls, 15 keys, the gift,
    ///     chest 0's cell and lock, chest 1's three contents draws), no records, the walls' grid. Control: no check, an
    ///     index exception out of <see cref="TravelsObjectGenerator.Place" />.
    /// </summary>
    [Fact]
    public void RefusesADropCellOutsideTheTable()
    {
        var interior = TravelsObjectTestData.Interior(TravelsObjectTestData.MapId);
        var tables = TravelsObjectTestData.Tables(TravelsObjectTestData.DungeonMonsterTypes,
            TravelsObjectTestData.Drops(12, 2, NarrowDropCells));
        var objects = TravelsObjectGenerator.Place(TravelsObjectRules.Dawnstar, interior,
            TravelsObjectTestData.Script(TravelsObjectTestData.DawnstarDraws), tables, new TravelsObjectCounters(30, 10),
            TravelsObjectState.NewGame);

        Assert.False(objects.IsPlaced);
        Assert.Equal(
            "the game would stop here: droppeditemsin.dat is 12 x 2 and chest 1 reads row 10, column 2",
            objects.Provenance.Refusal);
        Assert.Empty(objects.Monsters);
        Assert.Empty(objects.Chests);
        Assert.Same(interior.Grid, objects.Grid);
        Assert.Equal(37, objects.Provenance.DrawCount);
    }

    /// <summary>
    ///     The bound forms at the minimum int: form C gives 9, 49 and 649 for bounds 10, 100 and 1,000; form B 2 and 0
    ///     for bounds 3 and 2 (S3-objects-dawnstar, "Bound forms"). A consistency check of the arithmetic.
    /// </summary>
    [Fact]
    public void FormsAtMin()
    {
        Assert.Equal(9, TravelsObjectMath.FormC(int.MinValue, 10));
        Assert.Equal(49, TravelsObjectMath.FormC(int.MinValue, 100));
        Assert.Equal(649, TravelsObjectMath.FormC(int.MinValue, 1_000));
        Assert.Equal(2, TravelsObjectMath.FormB(int.MinValue, 3));
        Assert.Equal(0, TravelsObjectMath.FormB(int.MinValue, 2));
        Assert.Equal(-56, TravelsObjectMath.ToSignedByte(200));
        Assert.Equal(short.MinValue, TravelsObjectMath.ToShort(32_768));
    }

    /// <summary>The synthetic dungeon (map 4) placed by a game's rules, the 14-type tables, counters at (30, 10).</summary>
    private static TravelsMapObjects Place(TravelsObjectRules rules, IReadOnlyList<int> draws)
    {
        return TravelsObjectGenerator.Place(rules, TravelsObjectTestData.Interior(TravelsObjectTestData.MapId),
            TravelsObjectTestData.Script(draws), TravelsObjectTestData.Tables(TravelsObjectTestData.DungeonMonsterTypes),
            new TravelsObjectCounters(30, 10), TravelsObjectState.NewGame);
    }

    /// <summary>The synthetic dungeon's grid with other rooms (map 4), the 14-type tables, counters at (30, 10).</summary>
    private static TravelsMapObjects Place(TravelsObjectRules rules, ImmutableArray<TravelsRoom> rooms,
        IReadOnlyList<int> draws)
    {
        return TravelsObjectGenerator.Place(rules,
            TravelsObjectTestData.InteriorWithRooms(TravelsObjectTestData.MapId, rooms),
            TravelsObjectTestData.Script(draws), TravelsObjectTestData.Tables(TravelsObjectTestData.DungeonMonsterTypes),
            new TravelsObjectCounters(30, 10), TravelsObjectState.NewGame);
    }

    /// <summary>A record's bytes, which must be known.</summary>
    private static byte[] Bytes(ImmutableArray<byte>? bytes)
    {
        Assert.True(bytes.HasValue);
        return bytes.Value.ToArray();
    }
}
