using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>The two serial counters the object step carries from map to map: one for monsters, one for items.</summary>
/// <remarks>
///     <para>
///         <b>Java shorts.</b> Each step adds 1 and narrows to a short, so 32,767 is followed by -32,768
///         (S3-objects-stormhold 8.8); the new value is the serial. The games' loaders set both to 0 before the first
///         map (S3-objects-dawnstar 1.2; S3-objects-stormhold 1.2).
///     </para>
/// </remarks>
internal sealed class TravelsObjectCounters
{
    /// <summary>Starts the counters at given values (the values before the next map's first monster and chest).</summary>
    /// <param name="monster">The monster counter.</param>
    /// <param name="item">The item counter.</param>
    public TravelsObjectCounters(short monster, short item)
    {
        Monster = monster;
        Item = item;
    }

    /// <summary>The monster counter: the last monster serial given.</summary>
    public short Monster { get; private set; }

    /// <summary>The item counter: the last item serial given.</summary>
    public short Item { get; private set; }

    /// <summary>The next monster serial: the counter plus 1, narrowed to a short.</summary>
    /// <returns>The serial.</returns>
    public short NextMonster()
    {
        Monster = TravelsObjectMath.ToShort(Monster + 1);
        return Monster;
    }

    /// <summary>The next item serial: the counter plus 1, narrowed to a short.</summary>
    /// <returns>The serial.</returns>
    public short NextItem()
    {
        Item = TravelsObjectMath.ToShort(Item + 1);
        return Item;
    }
}

/// <summary>
///     The object step of Stormhold's and Dawnstar's dungeons: the 15 monsters and 5 chests the engine places in a map
///     right after its walls, from the same Random, in the engine's order and arithmetic.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> The rules were read from both games' classes with <c>javap</c> as a behavior oracle and written
///         down as a specification (TRAVELS-3D S3-objects-dawnstar and S3-objects-stormhold, which state the walls'
///         end in S2-walls); clean room: nothing is transliterated. This port is written from that text.
///     </para>
///     <para>
///         <b>The rules, in the engine's order.</b> (1) Monsters, one per room in acceptance order: the serial; the
///         type, a roll 1 to 10 (form C, bound 10) whose tier picks a column of the level's row of the type table
///         (Stormhold's map 37 gives its last room type 41 with no draw); the cell, the room's point narrowed to bytes;
///         byte 14 of the type's <c>monstersin.dat</c> row; bit 2 on the cell. (2) Fifteen sort keys 1 to 1,000 (form
///         C), one per room; a stable insertion sort of the rooms by key, descending; the first five rooms take the
///         chests, in that order. (3) Per chest: the contents (position 0 the gift draw over the span of the items of
///         type 11 whose value is the level's first-chest value; positions 1 to 4 the larger of two percent rolls picks a
///         column of <c>droppeditemsin.dat</c> and a roll 1 to 10 plus the level - 2 its row, clamped by the row count
///         narrowed to a byte); the cell, x then y anywhere in the room (form B), redrawn by the game's retry rule
///         (<see cref="TravelsObjectRules.RetriesChestCell" />); the lock, 0 to 2 (form B, bound 3); the serial; bit 16
///         on the cell. Dawnstar makes 58 draws a map; Stormhold 48 + 2 per cell attempt (47 + 2 for map 37).
///     </para>
///     <para>
///         <b>The grid.</b> The object bits go to a copy of the walls' grid; the interior handed in is not changed.
///     </para>
///     <para>
///         <b>Refusals.</b> Where the game would throw (a type above the monster table's count, a dropped-item cell
///         outside the table, a monster point outside the grid), and where this port stops a retry the game would not
///         stop (after <see cref="RetryCap" /> cells), the map gets no monsters and chests and its provenance says why,
///         starting with <see cref="GameStopPrefix" />; nothing throws out of a world build. The game's load or group
///         population would stop there; the caller applies that (<see cref="TryGameStop" />).
///     </para>
/// </remarks>
internal static class TravelsObjectGenerator
{
    /// <summary>The monsters of a map: one per room.</summary>
    public const int MonstersPerMap = TravelsWallGenerator.RoomCount;

    /// <summary>The chests of a map.</summary>
    public const int ChestCount = 5;

    /// <summary>The cells this port draws for one chest before it refuses the map (the game's retry has no bound).</summary>
    public const int RetryCap = 100_000;

    /// <summary>The start of every refusal where the game itself would stop.</summary>
    public const string GameStopPrefix = "the game would stop here: ";

    /// <summary>The bound of the monster roll.</summary>
    private const int RollBound = 10;

    /// <summary>The bound of a sort key.</summary>
    private const int KeyBound = 1_000;

    /// <summary>The bound of a percent roll of the dropped-item draw.</summary>
    private const int PercentBound = 100;

    /// <summary>The bound of the lock draw.</summary>
    private const int LockBound = 3;

    /// <summary>The monster table byte copied into the record.</summary>
    private const int TableByteColumn = 14;

    /// <summary>
    ///     Places one dungeon's monsters and chests, continuing the map's Random after its walls.
    /// </summary>
    /// <param name="rules">The game's rules.</param>
    /// <param name="interior">The dungeon right after its walls: its grid and its rooms in acceptance order.</param>
    /// <param name="nextInt">The map's Random, continued after the last wall draw.</param>
    /// <param name="tables">The three tables, read.</param>
    /// <param name="counters">The serial counters to continue, or null when the serials depend on play.</param>
    /// <param name="state">The state the objects are shown in.</param>
    /// <returns>The map's objects, or a map with no monsters and chests and the reason the game would stop.</returns>
    /// <exception cref="ArgumentNullException">An argument other than the counters is null.</exception>
    /// <exception cref="ArgumentException">
    ///     The interior has no grid or fewer than <see cref="ChestCount" /> rooms, or the tables did not read.
    /// </exception>
    public static TravelsMapObjects Place(TravelsObjectRules rules, TravelsInterior interior, Func<int> nextInt,
        TravelsObjectTables tables, TravelsObjectCounters? counters, TravelsObjectState state)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(interior);
        ArgumentNullException.ThrowIfNull(nextInt);
        ArgumentNullException.ThrowIfNull(tables);
        var culture = CultureInfo.InvariantCulture;
        if (interior.Grid is not { } walls)
        {
            throw new ArgumentException("A refused interior has no grid to place objects on.", nameof(interior));
        }

        var rooms = interior.Rooms;
        if (rooms.Length < ChestCount)
        {
            // S3-objects-dawnstar 8.10: the game always has 15 rooms and would throw while choosing the chest rooms.
            throw new ArgumentException(string.Create(culture,
                $"A dungeon has {TravelsWallGenerator.RoomCount} rooms; {rooms.Length} were given, and the chest " +
                $"step needs at least {ChestCount}."), nameof(interior));
        }

        if (!tables.IsRead)
        {
            throw new ArgumentException("The object step needs all three tables: " + tables.Refusal, nameof(tables));
        }

        var mapId = interior.MapId;
        var level = TravelsObjectRules.Level(mapId);
        var size = walls.Size;
        var cells = walls.Cells.ToArray();
        var people = PeopleOf(rules, interior);
        var monsterTable = tables.Monsters.Monsters;
        var draws = 0;
        var attempts = 0;

        int Draw()
        {
            draws++;
            return nextInt();
        }

        TravelsMapObjects Stop(string detail)
        {
            return new TravelsMapObjects(mapId, state, [], [], people, walls,
                new TravelsObjectProvenance(rules.RuleId, draws, attempts, GameStopPrefix + detail));
        }

        // Monsters, one per room in acceptance order (S3-objects-dawnstar 4; S3-objects-stormhold 4).
        var monsters = new List<TravelsMonsterRecord>(rooms.Length);
        for (var room = 0; room < rooms.Length; room++)
        {
            var serial = counters?.NextMonster();
            int type;
            if (rules.FixedType(mapId, room) is { } fixedType)
            {
                type = fixedType;
            }
            else
            {
                var roll = TravelsObjectMath.FormC(Draw(), RollBound);
                type = TravelsObjectRules.MonsterType(level, TravelsObjectRules.Tier(roll));
            }

            if (type < 1 || type > monsterTable.Length)
            {
                return Stop(string.Create(culture,
                    $"monstersin.dat has {monsterTable.Length} types and map {mapId} draws type {type}"));
            }

            var point = rooms[room];
            int x = TravelsObjectMath.ToSignedByte(point.PointX);
            int y = TravelsObjectMath.ToSignedByte(point.PointY);
            if (x < 0 || x >= size || y < 0 || y >= size)
            {
                return Stop(string.Create(culture,
                    $"monster {room}'s point ({point.PointX}, {point.PointY}) lies outside the grid"));
            }

            var at = TravelsInteriorGrid.Offset(size, x, y);
            cells[at] = (byte)(cells[at] | (byte)TravelsCellBits.Monster);
            if (rules.KeysMonstersByCell)
            {
                // Dawnstar's table is keyed "x,y": a later monster on the same cell replaces the earlier one.
                var earlier = monsters.FindIndex(monster => monster.X == x && monster.Y == y);
                if (earlier >= 0)
                {
                    monsters.RemoveAt(earlier);
                }
            }

            var row = monsterTable[type - 1];
            monsters.Add(new TravelsMonsterRecord(mapId, room, x, y, type, row.Name, row.Stats[TableByteColumn],
                serial));
        }

        // Chest rooms: 15 keys, the stable descending sort, the first five (S3-objects-dawnstar 5.1).
        var keys = new int[rooms.Length];
        for (var room = 0; room < rooms.Length; room++)
        {
            keys[room] = TravelsObjectMath.FormC(Draw(), KeyBound);
        }

        var order = ChestOrder(keys);
        var items = tables.Items.Items;
        var drops = tables.Drops;
        var chests = new List<TravelsChestRecord>(ChestCount);
        for (var position = 0; position < ChestCount; position++)
        {
            var roomIndex = order[position];
            var room = rooms[roomIndex];

            // Contents first (S3-objects-dawnstar 5.2 step 2).
            int contents;
            if (position == 0)
            {
                contents = Gift(items, level, Draw);
            }
            else
            {
                var first = TravelsObjectMath.FormC(Draw(), PercentBound);
                var second = TravelsObjectMath.FormC(Draw(), PercentBound);
                var column = Column(Math.Max(first, second));
                var dropRow = TravelsObjectMath.FormC(Draw(), RollBound) + level - 2;
                int rowBound = TravelsObjectMath.ToSignedByte(drops.RowCount);
                if (dropRow > rowBound - 1)
                {
                    dropRow = rowBound - 1;
                }

                if (dropRow < 0)
                {
                    dropRow = 0;
                }

                if (DropOutside(drops, position, dropRow, column) is { } outside)
                {
                    return Stop(outside);
                }

                // The table's cells are stored unsigned; the game widens them with their sign (S3-objects-dawnstar
                // 5.4 steps 4 and 5).
                contents = unchecked((sbyte)drops.Rows[dropRow][column]);
                if (column == 1)
                {
                    if (DropOutside(drops, position, dropRow, 2) is { } columnTwo)
                    {
                        return Stop(columnTwo);
                    }

                    contents |= unchecked((sbyte)drops.Rows[dropRow][2]) << 8;
                }
            }

            // The cell, x then y, redrawn by the game's retry rule (S3-objects-dawnstar 5.2 steps 4, 5;
            // S3-objects-stormhold 5.3 steps 2, 3).
            var tries = 0;
            int cellX;
            int cellY;
            do
            {
                if (tries == RetryCap)
                {
                    return Stop(string.Create(culture, $"chest {position} redrew its cell {RetryCap:N0} times"));
                }

                tries++;
                attempts++;
                cellX = room.X0 + TravelsObjectMath.FormB(Draw(), room.Width);
                cellY = room.Y0 + TravelsObjectMath.FormB(Draw(), room.Height);
            } while (rules.RetriesChestCell((TravelsCellBits)cells[TravelsInteriorGrid.Offset(size, cellX, cellY)]));

            // The lock, then the serial (S3-objects-dawnstar 5.2 step 6; S3-objects-stormhold 5.3 steps 4, 5).
            var lockTier = TravelsObjectMath.FormB(Draw(), LockBound);
            var serial = counters?.NextItem();
            var chest = new TravelsChestRecord(mapId, position, roomIndex, cellX, cellY, lockTier, level, contents,
                ItemName(items, contents), serial, tries);

            // Stored under "x,y" in both games: the same key replaces (five different rooms never share one).
            var earlier = chests.FindIndex(stored => stored.X == cellX && stored.Y == cellY);
            if (earlier >= 0)
            {
                chests.RemoveAt(earlier);
            }

            chests.Add(chest);
            var at = TravelsInteriorGrid.Offset(size, cellX, cellY);
            cells[at] = (byte)(cells[at] | (byte)TravelsCellBits.Chest);
        }

        return new TravelsMapObjects(mapId, state, [.. monsters], [.. chests], people,
            new TravelsInteriorGrid(size, cells), new TravelsObjectProvenance(rules.RuleId, draws, attempts, null));
    }

    /// <summary>
    ///     The chest rooms' order: an insertion sort of the room indices by key, descending, that moves an entry left
    ///     past entries whose key is strictly smaller, so equal keys keep the lower index first (S3-objects-dawnstar
    ///     5.1 step 3; S3-objects-stormhold 5.2 step 3).
    /// </summary>
    /// <param name="keys">One key per room, in room order.</param>
    /// <returns>Every room index, the first five being the chest rooms in position order.</returns>
    /// <exception cref="ArgumentNullException">The keys are null.</exception>
    public static int[] ChestOrder(IReadOnlyList<int> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var index = new int[keys.Count];
        var key = new int[keys.Count];
        for (var at = 0; at < keys.Count; at++)
        {
            index[at] = at;
            key[at] = keys[at];
        }

        for (var next = 1; next < key.Length; next++)
        {
            var movingIndex = index[next];
            var movingKey = key[next];
            var at = next;
            while (at > 0 && key[at - 1] < movingKey)
            {
                index[at] = index[at - 1];
                key[at] = key[at - 1];
                at--;
            }

            index[at] = movingIndex;
            key[at] = movingKey;
        }

        return index;
    }

    /// <summary>
    ///     The people the game's code places in a dungeon: Dawnstar's champion of maps 3, 12, 21 and 30 on the map's
    ///     special cell, else at (1, 1) (S3-objects-dawnstar 6.1); none otherwise.
    /// </summary>
    /// <param name="rules">The game's rules.</param>
    /// <param name="interior">The dungeon.</param>
    /// <returns>The people, often none.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static ImmutableArray<TravelsPersonRecord> PeopleOf(TravelsObjectRules rules, TravelsInterior interior)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(interior);
        var people = ImmutableArray.CreateBuilder<TravelsPersonRecord>();
        foreach (var champion in rules.Champions)
        {
            if (champion.MapId != interior.MapId)
            {
                continue;
            }

            var cell = interior.Special ?? new TravelsCell(1, 1);
            people.Add(new TravelsPersonRecord(interior.MapId, champion.Row, champion.Name, champion.SlotName, cell.X,
                cell.Y));
        }

        return people.ToImmutable();
    }

    /// <summary>Whether a map's refusal is one where the game itself stops, and its detail.</summary>
    /// <param name="objects">The map's objects.</param>
    /// <param name="detail">The detail after <see cref="GameStopPrefix" />, or null.</param>
    /// <returns>True for a game stop.</returns>
    /// <exception cref="ArgumentNullException">The objects are null.</exception>
    public static bool TryGameStop(TravelsMapObjects objects, [NotNullWhen(true)] out string? detail)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (objects.Provenance.Refusal is { } refusal && refusal.StartsWith(GameStopPrefix, StringComparison.Ordinal))
        {
            detail = refusal[GameStopPrefix.Length..];
            return true;
        }

        detail = null;
        return false;
    }

    /// <summary>
    ///     The first chest's gift (S3-objects-dawnstar 5.3; S3-objects-stormhold 5.6): over all items in file order
    ///     the first and the last index whose type is 11 and whose value equals the level's first-chest value narrowed
    ///     to a byte; one draw, form B over the span's length; 1 + the first index + that draw. Items inside the span
    ///     that do not match can be chosen. With no match the span is 1 long from index -1 and the result is 0.
    /// </summary>
    private static int Gift(IReadOnlyList<TravelsItem> items, int level, Func<int> draw)
    {
        var value = TravelsObjectMath.ToSignedByte(TravelsObjectRules.FirstChestValue(level));
        var firstMatch = -1;
        var lastMatch = -1;
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index].TypeIndex != TravelsObjectRules.GiftType || items[index].Tier != value)
            {
                continue;
            }

            if (firstMatch < 0)
            {
                firstMatch = index;
            }

            lastMatch = index;
        }

        var count = lastMatch - firstMatch + 1;
        return 1 + firstMatch + TravelsObjectMath.FormB(draw(), count);
    }

    /// <summary>
    ///     The dropped-item column of the larger percent roll: at most 64 column 0, at most 75 column 1, at most 90
    ///     column 3, else column 4; column 2 is never chosen directly (S3-objects-dawnstar 5.4 step 2).
    /// </summary>
    private static int Column(int percent)
    {
        if (percent <= 64)
        {
            return 0;
        }

        if (percent <= 75)
        {
            return 1;
        }

        return percent <= 90 ? 3 : 4;
    }

    /// <summary>The refusal of a dropped-item read outside the real table (the game throws there), or null.</summary>
    private static string? DropOutside(TravelsDropTable drops, int position, int row, int column)
    {
        if (row < drops.RowCount && column < drops.ColumnCount)
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"droppeditemsin.dat is {drops.RowCount} x {drops.ColumnCount} and chest {position} reads row {row}, " +
            $"column {column}");
    }

    /// <summary>The name of the item whose id is a contents value's low byte, or "no item".</summary>
    private static string ItemName(IReadOnlyList<TravelsItem> items, int contents)
    {
        var id = contents & 255;
        return id >= 1 && id <= items.Count ? items[id - 1].Name : "no item";
    }
}
