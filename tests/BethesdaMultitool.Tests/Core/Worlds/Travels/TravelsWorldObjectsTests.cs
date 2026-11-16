using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     <see cref="TravelsWorldObjects" /> over the synthetic two-arm graph (<see cref="TravelsWorldTestData" />) with
///     the world tables of <see cref="TravelsObjectTestData.WorldTables" />. The walls are the real generator's, so a
///     cell or a type here is a consistency value; the serials, the order, the people and the refusal texts are worked
///     out by hand from the specifications (TRAVELS-3D S3-objects-dawnstar 3.4, S3-objects-stormhold 1.4, 3.8, S4-town
///     1.3, 2.3; the stop rules of the design's 2.6).
/// </summary>
public sealed class TravelsWorldObjectsTests
{
    /// <summary>Stormhold's population groups (S3-objects-stormhold 1.4 table <c>x</c>).</summary>
    private static readonly int[][] StormholdGroups =
    [
        [2, 3, 4, 11, 12, 13, 20, 21, 22, 29, 30, 31],
        [5, 6, 7],
        [23, 24, 25],
        [14, 15, 16],
        [8, 9, 10],
        [32, 33, 34],
        [26, 27, 28],
        [17, 18, 19],
        [35, 36, 37]
    ];

    /// <summary>Stormhold's camp people, rows 0 to 5 (S4-town 2.3).</summary>
    private static readonly (string Name, int X, int Y)[] StormholdPeople =
    [
        ("Arantamo", 12, 3), ("Celegil", 3, 7), ("Favela Dralor", 15, 7), ("Vander", 6, 13), ("Beneca", 7, 2),
        ("Helga", 12, 13)
    ];

    /// <summary>Dawnstar's town people, rows 0 to 4 (S4-town 1.3).</summary>
    private static readonly (string Name, int X, int Y)[] DawnstarPeople =
    [
        ("Weapon Peddler", 12, 12), ("Heavy Armor Peddler", 6, 11), ("Light Armor Peddler", 7, 7), ("Jakar's", 12, 8),
        ("Eustacia", 12, 6)
    ];

    /// <summary>Dawnstar's champions: map, row, name, slot letter (S3-objects-dawnstar 1.8, 6.1).</summary>
    private static readonly (int MapId, int Row, string Name, string Slot)[] Champions =
    [
        (3, 5, "Alhavara", "A"), (12, 6, "Beatrice", "B"), (21, 7, "Chung", "C"), (30, 8, "Delacroix", "D")
    ];

    /// <summary>A side-2 room whose origin x is drawn from the minimum int: the wall generator refuses the map.</summary>
    private static readonly int[] RefusedRoomDraws = [0, 0, int.MinValue, 0, 0, 0];

    /// <summary>
    ///     Dawnstar numbers every dungeon in id order from 0: map N's monsters 15 (N - 2) + 1 to + 15 in room order,
    ///     its chests 5 (N - 2) + 1 to + 5 in position order (S3-objects-dawnstar 3.4); every map placed as a new game,
    ///     15 monsters (a consistency value: no minimum-int coincidence is expected), 5 chests, 58 draws. Control:
    ///     counters reset per map gives 1 to 15 on map 3 (S3-objects-dawnstar 9, mutation 11).
    /// </summary>
    [Fact]
    public void Dawnstar_SerialsFollowTheIdOrder()
    {
        var objects = Build(TravelsWorldGame.Dawnstar, TravelsObjectTestData.WorldTables());

        Assert.Equal(37, objects.Maps.Count);
        for (var id = 2; id <= 37; id++)
        {
            var map = objects.Map(id);
            Assert.Equal(id, map.MapId);
            Assert.True(map.IsPlaced, map.Provenance.Refusal);
            Assert.Equal(TravelsObjectState.NewGame, map.State);
            Assert.Equal(15, map.Monsters.Length);
            Assert.Equal(5, map.Chests.Length);
            Assert.Equal(58, map.Provenance.DrawCount);
            for (var room = 0; room < 15; room++)
            {
                Assert.Equal(room, map.Monsters[room].Room);
                Assert.Equal((short)(15 * (id - 2) + room + 1), map.Monsters[room].Serial);
            }

            for (var position = 0; position < 5; position++)
            {
                Assert.Equal((short)(5 * (id - 2) + position + 1), map.Chests[position].Serial);
            }
        }
    }

    /// <summary>
    ///     Stormhold numbers group 0 in its table order from 0: map 2 monsters 1 to 15, map 11 (fourth) 46 to 60 and
    ///     chests 16 to 20, map 31 (twelfth) 166 to 180 and chests 56 to 60 (S3-objects-stormhold 3.8 table); map 5
    ///     (group 1) is placed as the game places it when it opens the dungeon, with no serial and no record bytes.
    ///     Every placed map makes 48 + 2A draws (a consistency check). Control: id order gives map 5 the serials 46 to
    ///     60 (S3-objects-stormhold 9, mutation 11).
    /// </summary>
    [Fact]
    public void Stormhold_GroupZeroNumbersInTableOrder_LaterGroupsHaveNoSerial()
    {
        var objects = Build(TravelsWorldGame.Stormhold, TravelsObjectTestData.WorldTables());

        AssertSerials(objects.Map(2), 1, 1);
        AssertSerials(objects.Map(11), 46, 16);
        AssertSerials(objects.Map(31), 166, 56);
        var map5 = objects.Map(5);
        Assert.True(map5.IsPlaced, map5.Provenance.Refusal);
        Assert.Equal(TravelsObjectState.OnOpening, map5.State);
        Assert.Equal(15, map5.Monsters.Length);
        Assert.All(map5.Monsters, static monster => Assert.Null(monster.Serial));
        Assert.All(map5.Chests, static chest => Assert.Null(chest.Serial));
        Assert.Null(map5.Monsters[0].Bytes());
        Assert.Null(map5.Chests[0].Bytes());
        Assert.Equal(TravelsObjectStates.OnOpeningLabel, TravelsObjectStates.Label(map5.State));
        for (var id = 2; id <= 37; id++)
        {
            var map = objects.Map(id);
            Assert.True(map.IsPlaced, map.Provenance.Refusal);
            var expectedState = StormholdGroups[0].Contains(id)
                ? TravelsObjectState.NewGame
                : TravelsObjectState.OnOpening;
            Assert.Equal(expectedState, map.State);
            var draws = id == 37 ? 47 : 48;
            Assert.Equal(draws + 2 * map.Provenance.CellAttempts, map.Provenance.DrawCount);
            Assert.Empty(map.People);
        }

        Assert.Equal(TravelsObjectRules.FixedLastType, objects.Map(37).Monsters[14].Type);
    }

    /// <summary>
    ///     The people come from the code: Stormhold's camp six (names and cells, S4-town 2.3), Dawnstar's town five
    ///     (S4-town 1.3), and each Dawnstar champion on its map's special cell (S3-objects-dawnstar 6.1). The special
    ///     cell is the generator's (a consistency value). Control: the hub pattern's cells transposed put Arantamo at
    ///     (3, 12).
    /// </summary>
    [Fact]
    public void People_AreTheHubTablesAndTheChampions()
    {
        var token = TestContext.Current.CancellationToken;
        var stormhold = Build(TravelsWorldGame.Stormhold, TravelsObjectTestData.WorldTables());
        AssertPeople(stormhold.Map(1), StormholdPeople);
        Assert.Empty(stormhold.Map(1).Monsters);
        Assert.Empty(stormhold.Map(1).Chests);

        var graph = TravelsWorldTestData.Graph();
        var interiors = TravelsWorldInteriors.Build(TravelsWorldGame.Dawnstar, graph, token);
        var dawnstar = TravelsWorldObjects.Build(TravelsWorldGame.Dawnstar, graph, interiors,
            TravelsObjectTestData.WorldTables(), token);
        AssertPeople(dawnstar.Map(1), DawnstarPeople);
        foreach (var (mapId, row, name, slot) in Champions)
        {
            var people = dawnstar.Map(mapId).People;
            Assert.Single(people);
            var special = interiors.Map(mapId).Special ?? new TravelsCell(1, 1);
            Assert.Equal(row, people[0].Row);
            Assert.Equal(name, people[0].Name);
            Assert.Equal(slot, people[0].SlotName);
            Assert.Equal((special.X, special.Y), (people[0].X, people[0].Y));
        }

        Assert.Empty(dawnstar.Map(2).People);
        Assert.Equal(36 * 20 + 5 + 4, dawnstar.MarkerCount);
    }

    /// <summary>
    ///     A synthetic install without the three tables: the install read refuses them naming <c>itemsin.dat</c>
    ///     (Stormhold loose, Dawnstar with its lump), every dungeon has no monsters and chests with that reason, and the
    ///     people stay: Stormhold 6 markers, Dawnstar 5 town people and 4 champions, 9. Control: a build that drops the
    ///     people with the monsters counts 0.
    /// </summary>
    [Fact]
    public void WithoutTables_OnlyPeopleArePlaced()
    {
        AssertOnlyPeople(TravelsWorldGame.Stormhold, "the install holds no itemsin.dat", 6);
        AssertOnlyPeople(TravelsWorldGame.Dawnstar,
            "the install holds no itemsin.dat (neither loose nor in datfiles.lmp)", 9);
    }

    /// <summary>
    ///     A map whose walls were refused (map 5, a room drawn from the minimum int outside the grid) gets no objects and
    ///     says so, and nothing throws; map 6, later in the same Stormhold group, is still placed (a walls refusal does
    ///     not stop the group). Control: regenerating the refused map's walls and comparing their digest throws.
    /// </summary>
    [Fact]
    public void ARefusedWallMap_IsNotRegenerated()
    {
        var token = TestContext.Current.CancellationToken;
        var graph = TravelsWorldTestData.Graph();
        var built = TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, graph, token);
        var next = 0;
        var refused = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, 5, 0, 0,
            () => RefusedRoomDraws[next++], TravelsWallGenerator.AttemptCap);
        Assert.Null(refused.Grid);
        var maps = built.Maps.ToList();
        maps[4] = refused;
        var interiors = new TravelsWorldInteriors(TravelsWorldGame.Stormhold, maps);

        var objects = TravelsWorldObjects.Build(TravelsWorldGame.Stormhold, graph, interiors,
            TravelsObjectTestData.WorldTables(), token);

        var map5 = objects.Map(5);
        Assert.Equal(TravelsWorldObjects.WallsRefused, map5.Provenance.Refusal);
        Assert.Equal("the walls were refused, so the game has no such map", map5.Provenance.Refusal);
        Assert.Null(map5.Grid);
        Assert.Empty(map5.Monsters);
        Assert.True(objects.Map(6).IsPlaced, objects.Map(6).Provenance.Refusal);
        Assert.True(objects.Map(7).IsPlaced, objects.Map(7).Provenance.Refusal);
    }

    /// <summary>
    ///     A <c>monstersin.dat</c> of 0 types (a count of 0: it parses) makes every map's first monster a type above
    ///     the table. Dawnstar's load stops at map 2, the first in its order, so every dungeon is refused naming map 2
    ///     and map 2's first type (that type read from a run with the world tables: a consistency value). The people
    ///     stay. Control: Stormhold's group rule in Dawnstar leaves maps 3 to 37 with texts that name map 2 as "earlier
    ///     in this group".
    /// </summary>
    [Fact]
    public void Dawnstar_AStopAtOneMapStopsEveryMap()
    {
        var full = Build(TravelsWorldGame.Dawnstar, TravelsObjectTestData.WorldTables());
        var firstType = full.Map(2).Monsters[0].Type;
        var expected = string.Create(CultureInfo.InvariantCulture,
            $"the game's load stops at map 2: monstersin.dat has 0 types and map 2 draws type {firstType}");

        var objects = Build(TravelsWorldGame.Dawnstar, TravelsObjectTestData.Tables(0));

        for (var id = 2; id <= 37; id++)
        {
            var map = objects.Map(id);
            Assert.Equal(expected, map.Provenance.Refusal);
            Assert.Empty(map.Monsters);
            Assert.Empty(map.Chests);
            Assert.NotNull(map.Grid);
        }

        Assert.Single(objects.Map(3).People);
        Assert.Equal(5 + 4, objects.MarkerCount);
    }

    /// <summary>
    ///     The same 0-type table in Stormhold: in each group the first map in the group's order (2, 5, 23, 14, 8, 32, 26,
    ///     17, 35) is refused "the game would stop here" with its own first type (a consistency value as above), and
    ///     every other map of the group names that first map as earlier in the group. Hand-derived from the stop rule:
    ///     every map would throw on its first monster, so the first map of a group stops the group. Control: the per-map
    ///     rule alone gives map 3 its own "would stop here" text.
    /// </summary>
    [Fact]
    public void Stormhold_AStopRefusesTheRestOfItsGroup()
    {
        var full = Build(TravelsWorldGame.Stormhold, TravelsObjectTestData.WorldTables());
        var objects = Build(TravelsWorldGame.Stormhold, TravelsObjectTestData.Tables(0));

        foreach (var group in StormholdGroups)
        {
            var first = group[0];
            Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                    $"the game would stop here: monstersin.dat has 0 types and map {first} draws type " +
                    $"{full.Map(first).Monsters[0].Type}"),
                objects.Map(first).Provenance.Refusal);
            foreach (var id in group.Skip(1))
            {
                Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                        $"map {first}, earlier in this group, stops the game's population of the group"),
                    objects.Map(id).Provenance.Refusal);
                Assert.Empty(objects.Map(id).Monsters);
            }
        }

        Assert.Equal("map 2, earlier in this group, stops the game's population of the group",
            objects.Map(3).Provenance.Refusal);
        Assert.Equal("map 5, earlier in this group, stops the game's population of the group",
            objects.Map(7).Provenance.Refusal);
    }

    /// <summary>The objects of the two-arm graph's world, with the given tables.</summary>
    private static TravelsWorldObjects Build(TravelsWorldGame game, TravelsObjectTables? tables)
    {
        var token = TestContext.Current.CancellationToken;
        var graph = TravelsWorldTestData.Graph();
        var interiors = TravelsWorldInteriors.Build(game, graph, token);
        return TravelsWorldObjects.Build(game, graph, interiors, tables, token);
    }

    /// <summary>A placed map's serials from a first monster and a first chest serial, in room and position order.</summary>
    private static void AssertSerials(TravelsMapObjects map, int firstMonster, int firstChest)
    {
        Assert.True(map.IsPlaced, map.Provenance.Refusal);
        Assert.Equal(TravelsObjectState.NewGame, map.State);
        Assert.Equal(15, map.Monsters.Length);
        Assert.Equal(5, map.Chests.Length);
        for (var room = 0; room < 15; room++)
        {
            Assert.Equal((short)(firstMonster + room), map.Monsters[room].Serial);
        }

        for (var position = 0; position < 5; position++)
        {
            Assert.Equal((short)(firstChest + position), map.Chests[position].Serial);
        }
    }

    /// <summary>A hub's people, in table order.</summary>
    private static void AssertPeople(TravelsMapObjects hub, (string Name, int X, int Y)[] expected)
    {
        Assert.Equal(1, hub.MapId);
        Assert.Equal(expected.Length, hub.People.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            Assert.Equal(row, hub.People[row].Row);
            Assert.Equal(expected[row].Name, hub.People[row].Name);
            Assert.Equal(expected[row].Name, hub.People[row].SlotName);
            Assert.Equal((expected[row].X, expected[row].Y), (hub.People[row].X, hub.People[row].Y));
        }
    }

    /// <summary>A table-less synthetic install of a game: the refusal, the dungeons and the marker count.</summary>
    private static void AssertOnlyPeople(TravelsWorldGame game, string reason, int markers)
    {
        var token = TestContext.Current.CancellationToken;
        using var install = game == TravelsWorldGame.Dawnstar
            ? TravelsWorldTestData.DawnstarJar()
            : TravelsWorldTestData.StormholdJar();
        var data = TravelsWorldInstall.Read(game, install.Root, token);
        Assert.NotNull(data.Graph);
        Assert.NotNull(data.ObjectTables);
        Assert.Equal(reason, data.ObjectTables.Refusal);

        var interiors = TravelsWorldInteriors.Build(game, data.Graph, token);
        var objects = TravelsWorldObjects.Build(game, data.Graph, interiors, data.ObjectTables, token);

        for (var id = 2; id <= 37; id++)
        {
            Assert.Equal(reason, objects.Map(id).Provenance.Refusal);
            Assert.Empty(objects.Map(id).Monsters);
            Assert.Empty(objects.Map(id).Chests);
        }

        Assert.Equal(markers, objects.MarkerCount);
    }
}
