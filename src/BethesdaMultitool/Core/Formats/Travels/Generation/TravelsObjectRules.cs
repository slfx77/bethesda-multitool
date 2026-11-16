using System.Collections.Immutable;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>One person a game's code places: a hub person or one of Dawnstar's four champions.</summary>
/// <param name="Row">The row of the game's people table (Dawnstar 0 to 8, Stormhold 0 to 5).</param>
/// <param name="Name">The person's name as the people table holds it.</param>
/// <param name="MapId">The map the person stands in: 1 for the hub, the champion's dungeon otherwise.</param>
/// <param name="X">The column, or -1 when the map's special cell decides it (a champion).</param>
/// <param name="Y">The row, or -1 when the map's special cell decides it (a champion).</param>
/// <param name="SlotName">
///     The string the game offers to its view slots for this person: the name, or Dawnstar's champion letter A to D.
/// </param>
internal readonly record struct TravelsPersonSpec(int Row, string Name, int MapId, int X, int Y, string SlotName);

/// <summary>
///     The rules of Stormhold's and Dawnstar's object step that are not data files: the static tables of the code
///     (level, first-chest value, monster type), the population groups, the people, and the few rules by which the two
///     games differ.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> Read from both games' classes with <c>javap</c> as a behavior oracle and written down as a
///         specification (TRAVELS-3D S3-objects-dawnstar, S3-objects-stormhold and S4-town); clean room: nothing is
///         transliterated. The level table, the first-chest value table and the monster type table are equal in the two
///         games, value by value (S3-objects-stormhold, row O18).
///     </para>
///     <para>
///         <b>Differences.</b> (1) Dawnstar keys a monster by its cell, so a later monster on the same cell replaces the
///         earlier one; Stormhold keys it by its serial and keeps both. (2) A chest's cell is redrawn in Dawnstar only
///         while the cell has bit 8 AND bit 32 (never, after the walls), in Stormhold while it has bit 8. (3) Stormhold's
///         map 37 gives its last room the fixed type 41 without a draw. (4) Dawnstar makes every dungeon's objects at
///         load in id order; Stormhold makes them per population group, group 0 at a new game. (5) Dawnstar places four
///         champions on the special cells of maps 3, 12, 21 and 30; Stormhold has none.
///     </para>
///     <para>
///         <b>Rule id.</b> <see cref="RuleId" /> names the rule set; its number rises when a rule of this port changes.
///     </para>
/// </remarks>
internal sealed class TravelsObjectRules
{
    /// <summary>The rows of the monster type table (the level - 1, clamped to 0 to 36).</summary>
    public const int MonsterTypeRows = 37;

    /// <summary>The type Stormhold's map 37 gives its last room, with no draw (S3-objects-stormhold 4.2 step 2).</summary>
    public const int FixedLastType = 41;

    /// <summary>The item type the first chest's gift draw looks for (S3-objects-dawnstar 5.3).</summary>
    public const int GiftType = 11;

    /// <summary>The map whose last room takes <see cref="FixedLastType" /> in Stormhold.</summary>
    private const int FixedTypeMapId = 37;

    /// <summary>The room of that map that takes it (index 14, the last of 15).</summary>
    private const int FixedTypeRoom = 14;

    /// <summary>The level of map id N at index N - 2 (S3-objects-dawnstar 2.1; S3-objects-stormhold 2.2, equal).</summary>
    private static readonly int[] LevelByMapId =
    [
        1, 5, 9, 13, 14, 15, 22, 23, 24, 2, 6, 10, 19, 20, 21, 31, 32, 33,
        3, 7, 11, 16, 17, 18, 28, 29, 30, 4, 8, 12, 25, 26, 27, 34, 35, 36
    ];

    /// <summary>
    ///     The first chest's gift value at index level - 1 (S3-objects-dawnstar 1.6; S3-objects-stormhold 1.4 table
    ///     <c>n</c>, equal).
    /// </summary>
    private static readonly int[] FirstChestValueByLevel =
    [
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 3, 3, 1, 1, 3, 1, 3, 3,
        1, 3, 3, 3, 3, 5, 3, 5, 5, 3, 5, 5, 5, 5, 5, 5, 5, 5
    ];

    /// <summary>
    ///     The monster type table, 37 rows of 4 (S3-objects-dawnstar 1.7, every row; S3-objects-stormhold 1.4 table
    ///     <c>l</c>, equal). Row = level - 1 clamped to 0 to 36; column = the tier of the roll.
    /// </summary>
    private static readonly int[][] TypeTable =
    [
        [1, 2, 1, 3], [6, 7, 8, 6], [1, 2, 3, 1], [6, 7, 8, 7], [3, 4, 11, 12], [8, 9, 11, 12], [3, 4, 12, 13],
        [8, 9, 12, 13], [4, 5, 12, 13], [9, 10, 12, 13], [4, 5, 13, 14], [9, 10, 13, 14], [12, 13, 4, 5],
        [12, 13, 9, 10], [13, 14, 15, 16], [14, 15, 16, 17], [15, 16, 17, 18], [16, 17, 18, 21], [17, 18, 19, 26],
        [18, 19, 20, 21], [19, 20, 26, 27], [21, 22, 26, 27], [21, 22, 27, 28], [22, 23, 27, 28], [22, 23, 28, 29],
        [23, 24, 28, 29], [23, 24, 29, 30], [24, 25, 29, 30], [26, 27, 28, 31], [27, 28, 31, 32], [28, 29, 32, 33],
        [29, 30, 33, 34], [31, 32, 34, 35], [32, 33, 36, 37], [34, 35, 37, 38], [38, 39, 40, 35], [38, 39, 40, 35]
    ];

    private readonly int? _fixedTypeMapId;
    private readonly bool _retryNeedsPerson;

    private TravelsObjectRules(BethesdaGame game, string ruleId, bool keysMonstersByCell, bool retryNeedsPerson,
        int? fixedTypeMapId, ImmutableArray<ImmutableArray<int>> groups, ImmutableArray<TravelsPersonSpec> hubPeople,
        ImmutableArray<TravelsPersonSpec> champions)
    {
        Game = game;
        RuleId = ruleId;
        KeysMonstersByCell = keysMonstersByCell;
        _retryNeedsPerson = retryNeedsPerson;
        _fixedTypeMapId = fixedTypeMapId;
        Groups = groups;
        HubPeople = hubPeople;
        Champions = champions;
    }

    /// <summary>
    ///     Dawnstar (2004): monsters keyed by cell; the chest retry needs bits 8 and 32; one group, maps 2 to 37 in id
    ///     order; the town's five people and the four champions.
    /// </summary>
    public static TravelsObjectRules Dawnstar { get; } = CreateDawnstar();

    /// <summary>
    ///     Stormhold (2003): monsters keyed by serial; the chest retry needs bit 8; map 37's last room is type 41; nine
    ///     population groups; the camp's six people.
    /// </summary>
    public static TravelsObjectRules Stormhold { get; } = CreateStormhold();

    /// <summary>The game.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The rule set's id.</summary>
    public string RuleId { get; }

    /// <summary>
    ///     Whether a monster is stored under its cell, so that a later monster on the same cell replaces the earlier
    ///     one: Dawnstar true (S3-objects-dawnstar 4.5), Stormhold false (S3-objects-stormhold 4.5).
    /// </summary>
    public bool KeysMonstersByCell { get; }

    /// <summary>
    ///     The population groups, each its map ids in the order the game populates them: Dawnstar one group, 2 to 37
    ///     in id order (all at load); Stormhold the nine groups of its table <c>x</c>, group 0 at a new game.
    /// </summary>
    public ImmutableArray<ImmutableArray<int>> Groups { get; }

    /// <summary>The hub's people, in the order of the game's people table (map 1).</summary>
    public ImmutableArray<TravelsPersonSpec> HubPeople { get; }

    /// <summary>
    ///     Dawnstar's champions (rows 5 to 8, maps 3, 12, 21 and 30), whose cell is their map's special cell, else
    ///     (1, 1); empty for Stormhold.
    /// </summary>
    public ImmutableArray<TravelsPersonSpec> Champions { get; }

    /// <summary>The rules of a game.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The rules.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static TravelsObjectRules For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => Stormhold,
            BethesdaGame.Dawnstar => Dawnstar,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this engine.")
        };
    }

    /// <summary>
    ///     Whether a chest drawn on a cell of this value is drawn again: Dawnstar while the cell has bit 8 AND bit 32
    ///     (S3-objects-dawnstar 5.2 step 5), Stormhold while it has bit 8 (S3-objects-stormhold 5.3 step 3). A bit test,
    ///     not an equality.
    /// </summary>
    /// <param name="value">The cell's value on the grid as the object step has written it so far.</param>
    /// <returns>True when the cell is redrawn.</returns>
    public bool RetriesChestCell(TravelsCellBits value)
    {
        var warp = (value & TravelsCellBits.Warp) != 0;
        return _retryNeedsPerson ? warp && (value & TravelsCellBits.Person) != 0 : warp;
    }

    /// <summary>The type a room's monster takes without a draw, or null when it is drawn.</summary>
    /// <param name="mapId">The map id.</param>
    /// <param name="room">The room index in acceptance order.</param>
    /// <returns>41 for Stormhold's map 37 room 14, else null.</returns>
    public int? FixedType(int mapId, int room)
    {
        return mapId == _fixedTypeMapId && room == FixedTypeRoom ? FixedLastType : null;
    }

    /// <summary>The level of a map: the static table for ids 2 to 37, else 1 (S3-objects-dawnstar 2.1).</summary>
    /// <param name="mapId">The map id.</param>
    /// <returns>1 to 36.</returns>
    public static int Level(int mapId)
    {
        return mapId is >= TravelsWallGenerator.FirstMapId and <= TravelsWallGenerator.LastMapId
            ? LevelByMapId[mapId - TravelsWallGenerator.FirstMapId]
            : 1;
    }

    /// <summary>The value the first chest's gift draw looks for at a level (1, 3 or 5).</summary>
    /// <param name="level">The level, 1 to 36.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside 1 to 36.</exception>
    public static int FirstChestValue(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, FirstChestValueByLevel.Length);
        return FirstChestValueByLevel[level - 1];
    }

    /// <summary>
    ///     The column of the type table a roll picks: 1 to 4 column 0, 5 to 7 column 1, 8 or 9 column 2, 10 column 3
    ///     (S3-objects-dawnstar 4.2 step 5). A roll below 1 takes column 0 (a choice of this port: only form A, which no
    ///     object draw uses, could give one).
    /// </summary>
    /// <param name="roll">The roll, 1 to 10.</param>
    /// <returns>0 to 3.</returns>
    public static int Tier(int roll)
    {
        if (roll <= 4)
        {
            return 0;
        }

        if (roll <= 7)
        {
            return 1;
        }

        return roll <= 9 ? 2 : 3;
    }

    /// <summary>The monster type of a level and a tier: the type table's row level - 1, clamped to 0 to 36.</summary>
    /// <param name="level">The map's level.</param>
    /// <param name="tier">The tier, 0 to 3.</param>
    /// <returns>The type, 1 to 40.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The tier is outside 0 to 3.</exception>
    public static int MonsterType(int level, int tier)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tier);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tier, 3);
        return TypeTable[Math.Clamp(level - 1, 0, MonsterTypeRows - 1)][tier];
    }

    /// <summary>Dawnstar's rules (S3-objects-dawnstar 1.8, 4.5, 5.2, 6; S4-town 1.3).</summary>
    private static TravelsObjectRules CreateDawnstar()
    {
        var town = TravelsHubPattern.DawnstarRule;
        return new TravelsObjectRules(BethesdaGame.Dawnstar, "dawnstar.objects.1", true, true, null,
            [[.. Enumerable.Range(TravelsWallGenerator.FirstMapId, TravelsWallGenerator.LastMapId - 1)]],
            [
                HubPerson(town, 0, "Weapon Peddler"),
                HubPerson(town, 1, "Heavy Armor Peddler"),
                HubPerson(town, 2, "Light Armor Peddler"),
                HubPerson(town, 3, "Jakar's"),
                HubPerson(town, 4, "Eustacia")
            ],
            [
                new TravelsPersonSpec(5, "Alhavara", 3, -1, -1, "A"),
                new TravelsPersonSpec(6, "Beatrice", 12, -1, -1, "B"),
                new TravelsPersonSpec(7, "Chung", 21, -1, -1, "C"),
                new TravelsPersonSpec(8, "Delacroix", 30, -1, -1, "D")
            ]);
    }

    /// <summary>
    ///     Stormhold's rules (S3-objects-stormhold 1.4 table <c>x</c>, 4.2, 4.5, 5.3; S4-town 2.3). Row 6, Varus the
    ///     Warden, stands in the camp only while the Warden visits, which a new game does not start with: not placed.
    /// </summary>
    private static TravelsObjectRules CreateStormhold()
    {
        var camp = TravelsHubPattern.StormholdRule;
        return new TravelsObjectRules(BethesdaGame.Stormhold, "stormhold.objects.1", false, false, FixedTypeMapId,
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
            ],
            [
                HubPerson(camp, 0, "Arantamo"),
                HubPerson(camp, 1, "Celegil"),
                HubPerson(camp, 2, "Favela Dralor"),
                HubPerson(camp, 3, "Vander"),
                HubPerson(camp, 4, "Beneca"),
                HubPerson(camp, 5, "Helga")
            ],
            []);
    }

    /// <summary>A hub person at the cell its hub rule marks for that row (the hub rule holds the cells).</summary>
    private static TravelsPersonSpec HubPerson(TravelsHubRule rule, int row, string name)
    {
        var cell = rule.People[row];
        return new TravelsPersonSpec(row, name, TravelsDungeonLayout.HubId, cell.X, cell.Y, name);
    }
}
