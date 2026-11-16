using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     The synthetic dungeon and tables of the object step's tests, with the scripted draws whose every result is
///     worked out by hand from the specifications (TRAVELS-3D S3-objects-dawnstar and S3-objects-stormhold); not from a
///     run. The tables are written from the readers' documented BIG-endian layouts (no production writer produces a byte
///     of them).
/// </summary>
/// <remarks>
///     <para>
///         <b>The dungeon.</b> Map 4 (level 9; type row 8: types 4, 5, 12, 13). A 35 x 35 grid, rock everywhere except
///         the 15 rooms. Room r (0 to 14): x0 = 3 + 6 (r mod 5), y0 = 3 + 6 (r div 5), x1 = x0 + 1, y1 = y0 + 1, point
///         (x1, y1); room 0 alone runs to x1 = 5 (3 x 2), point (5, 4). Cell (4, 3), room 0's middle, holds 8 (the
///         special cell).
///     </para>
///     <para>
///         <b>The tables.</b> <c>itemsin.dat</c>: 11 type names T1 to T11 and items 1 to 6 with (type, value) (1, 1),
///         (11, 1), (2, 0), (11, 3), (11, 1), (3, 1), names I1 to I6, power 0, values 0, slot -1.
///         <c>droppeditemsin.dat</c>: 12 rows x 5 columns, all 0 except H[10][1] = 86, H[10][2] = 2, H[11][4] = 200,
///         H[8][3] = 77, H[8][2] = 33, H[11][0] = 5. <c>monstersin.dat</c>: n types M1 to Mn, row t - 1 byte 14 = 100 +
///         t, every other byte 0 (14 types for one dungeon; 41 types, <see cref="WorldTables" />, for a whole world,
///         whose levels 1 to 36 name types up to 40 and whose Stormhold map 37 names type 41).
///     </para>
///     <para>
///         <b>Dawnstar's 58 draws</b> (<see cref="DawnstarDraws" />), with what each gives: 1-15 rolls 10, 5, 1, 8, 9
///         (from the minimum int), 5, 4, 6, 7, 9, 2, 3, 10, 1, 5, types 13, 5, 4, 12, 12, 5, 4, 5, 5, 12, 4, 4, 13, 4, 5;
///         16-30 keys 500, 900, 100, 900, 50, 700, 10, 20, 800, 30, 40, 60, 70, 80, 90: chest rooms 1, 3, 8, 5, 0; 31
///         the gift, items 2 and 5 match, span 4, 6 mod 4 = 2, contents 4; 32-33 cell (10, 3); 34 lock 2, byte 0x89;
///         35-37 P 75 column 1, row 10, contents 86 OR 2 &lt;&lt; 8 = 598; 38-40 (21, 4), lock 0; 41-43 P 100 column 4,
///         row 16 clamped to 11, contents -56 (byte 0xC8); 44-46 (22, 10), room 8's point, lock 1 (0x49); 47-49 P 81
///         column 3, row 8, contents 77; 50-52 (3, 9), lock 1; 53-55 P 21 column 0, row 17 clamped to 11, contents 5;
///         56-58 (4, 3), the special cell, kept by Dawnstar's rule, lock 2.
///     </para>
///     <para>
///         <b>Stormhold's 60 draws</b> (<see cref="StormholdDraws" />): the same 1 to 55, then 1, 0 ((4, 3) has bit 8:
///         drawn again), 2, 1 ((5, 4), room 0's point), 2 (lock): A = 6 cell attempts, 48 + 2 x 6 = 60.
///         <see cref="Map37Draws" />: the Stormhold script without draw 15 (map 37's last room draws nothing), 59.
///     </para>
/// </remarks>
internal static class TravelsObjectTestData
{
    /// <summary>The synthetic dungeon's map id.</summary>
    public const int MapId = 4;

    /// <summary>The grid's size.</summary>
    public const int Size = 35;

    /// <summary>The item table's file name.</summary>
    public const string ItemFile = "itemsin.dat";

    /// <summary>The loot table's file name.</summary>
    public const string DropFile = "droppeditemsin.dat";

    /// <summary>The monster table's file name.</summary>
    public const string MonsterFile = "monstersin.dat";

    /// <summary>The monster types of one dungeon's table.</summary>
    public const int DungeonMonsterTypes = 14;

    /// <summary>The monster types of a whole world's table.</summary>
    public const int WorldMonsterTypes = 41;

    /// <summary>Dawnstar's 58 draws (see the type remarks).</summary>
    public static readonly int[] DawnstarDraws =
    [
        9, 4, 0, 7, int.MinValue, -4, 3, 5, 6, 8, 1, 2, 9, 0, 4,
        499, 899, 99, 899, 49, 699, 9, 19, 799, 29, 39, 59, 69, 79, 89,
        6, 3, -2, 5,
        63, 74, 2, 0, 1, 0,
        99, 10, int.MinValue, 1, 1, 4,
        70, 80, 0, 0, 0, 1,
        10, 20, 9, 1, 0, 2
    ];

    /// <summary>Stormhold's 60 draws: Dawnstar's first 55, then 1, 0, 2, 1, 2.</summary>
    public static readonly int[] StormholdDraws = [.. DawnstarDraws.Take(55), 1, 0, 2, 1, 2];

    /// <summary>Stormhold's draws for map 37: <see cref="StormholdDraws" /> without draw 15, 59.</summary>
    public static readonly int[] Map37Draws = [.. StormholdDraws.Take(14), .. StormholdDraws.Skip(15)];

    /// <summary>The (type, value) pair of items 1 to 6.</summary>
    private static readonly (int Type, int Value)[] ItemFields = [(1, 1), (11, 1), (2, 0), (11, 3), (11, 1), (3, 1)];

    /// <summary>The non-zero cells of the loot table: row, column, value.</summary>
    private static readonly (int Row, int Column, int Value)[] DropCells =
        [(10, 1, 86), (10, 2, 2), (11, 4, 200), (8, 3, 77), (8, 2, 33), (11, 0, 5)];

    /// <summary>The special cell (room 0's middle).</summary>
    public static TravelsCell Special => new(4, 3);

    /// <summary>The 15 rooms in acceptance order.</summary>
    /// <returns>The rooms.</returns>
    public static ImmutableArray<TravelsRoom> Rooms()
    {
        var rooms = ImmutableArray.CreateBuilder<TravelsRoom>(15);
        for (var r = 0; r < 15; r++)
        {
            var x0 = 3 + 6 * (r % 5);
            var y0 = 3 + 6 * (r / 5);
            var x1 = r == 0 ? 5 : x0 + 1;
            var y1 = y0 + 1;
            rooms.Add(new TravelsRoom(x0, y0, x1, y1, x1, y1));
        }

        return rooms.MoveToImmutable();
    }

    /// <summary>The grid's bytes after the walls: rock, the rooms open, (4, 3) = 8; x outer, y inner.</summary>
    /// <returns>A new array the caller may change.</returns>
    public static byte[] GridBytes()
    {
        var cells = new byte[Size * Size];
        Array.Fill(cells, (byte)TravelsCellBits.Rock);
        foreach (var room in Rooms())
        {
            for (var x = room.X0; x <= room.X1; x++)
            {
                for (var y = room.Y0; y <= room.Y1; y++)
                {
                    cells[TravelsInteriorGrid.Offset(Size, x, y)] = (byte)TravelsCellBits.Open;
                }
            }
        }

        cells[TravelsInteriorGrid.Offset(Size, 4, 3)] = (byte)TravelsCellBits.Warp;
        return cells;
    }

    /// <summary>The synthetic dungeon under a map id.</summary>
    /// <param name="mapId">The map id (4, or 37 for the fixed type).</param>
    /// <returns>The interior.</returns>
    public static TravelsInterior Interior(int mapId)
    {
        return InteriorWithRooms(mapId, Rooms());
    }

    /// <summary>The synthetic dungeon's grid with other rooms.</summary>
    /// <param name="mapId">The map id.</param>
    /// <param name="rooms">The rooms.</param>
    /// <returns>The interior.</returns>
    public static TravelsInterior InteriorWithRooms(int mapId, ImmutableArray<TravelsRoom> rooms)
    {
        return new TravelsInterior(mapId, new TravelsInteriorGrid(Size, GridBytes()), rooms, Special,
            new TravelsInteriorProvenance("test", 32_000, 0, 1, null));
    }

    /// <summary>Writes <c>itemsin.dat</c> (see the type remarks).</summary>
    /// <returns>The bytes.</returns>
    public static byte[] Items()
    {
        var bytes = new List<byte>();
        WriteShort(bytes, 11);
        for (var type = 1; type <= 11; type++)
        {
            WriteUtf(bytes, "T" + type.ToString(CultureInfo.InvariantCulture));
        }

        WriteShort(bytes, ItemFields.Length);
        for (var item = 1; item <= ItemFields.Length; item++)
        {
            WriteUtf(bytes, "I" + item.ToString(CultureInfo.InvariantCulture));
        }

        // Six column-major arrays: type and value (signed bytes), power (byte), two shorts, slot (signed byte).
        bytes.AddRange(ItemFields.Select(static field => (byte)field.Type));
        bytes.AddRange(ItemFields.Select(static field => (byte)field.Value));
        bytes.AddRange(new byte[ItemFields.Length]);
        bytes.AddRange(new byte[2 * ItemFields.Length]);
        bytes.AddRange(new byte[2 * ItemFields.Length]);
        for (var item = 0; item < ItemFields.Length; item++)
        {
            bytes.Add(0xFF);
        }

        return [.. bytes];
    }

    /// <summary>Writes <c>droppeditemsin.dat</c>: 12 x 5 (see the type remarks).</summary>
    /// <returns>The bytes.</returns>
    public static byte[] Drops()
    {
        return Drops(12, 5, DropCells);
    }

    /// <summary>Writes a <c>droppeditemsin.dat</c> of any size: every cell 0 except the given ones.</summary>
    /// <param name="rows">The row count.</param>
    /// <param name="columns">The column count.</param>
    /// <param name="cellValues">The non-zero cells: row, column, value.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Drops(int rows, int columns, IReadOnlyList<(int Row, int Column, int Value)> cellValues)
    {
        var bytes = new List<byte>();
        WriteShort(bytes, rows);
        WriteShort(bytes, columns);
        var table = new byte[rows * columns];
        foreach (var (row, column, value) in cellValues)
        {
            table[row * columns + column] = (byte)value;
        }

        bytes.AddRange(table);
        return [.. bytes];
    }

    /// <summary>Writes <c>monstersin.dat</c> with a number of types (see the type remarks).</summary>
    /// <param name="count">The types, 0 or more.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Monsters(int count)
    {
        var bytes = new List<byte>
        {
            (byte)(count >> 24),
            (byte)(count >> 16),
            (byte)(count >> 8),
            (byte)count
        };
        for (var type = 1; type <= count; type++)
        {
            WriteUtf(bytes, "M" + type.ToString(CultureInfo.InvariantCulture));
        }

        for (var type = 1; type <= count; type++)
        {
            var row = new byte[TravelsMonsterTable.StatColumnCount];
            row[14] = (byte)(100 + type);
            bytes.AddRange(row);
        }

        return [.. bytes];
    }

    /// <summary>The three tables parsed by the production readers, with a number of monster types.</summary>
    /// <param name="monsterTypes">The monster types.</param>
    /// <returns>The tables.</returns>
    public static TravelsObjectTables Tables(int monsterTypes)
    {
        return Tables(monsterTypes, Drops());
    }

    /// <summary>The three tables parsed by the production readers, with another loot table.</summary>
    /// <param name="monsterTypes">The monster types.</param>
    /// <param name="drops">The bytes of <c>droppeditemsin.dat</c>.</param>
    /// <returns>The tables.</returns>
    public static TravelsObjectTables Tables(int monsterTypes, byte[] drops)
    {
        return TravelsObjectTables.From(TravelsItemTable.Parse(Items(), ItemFile),
            TravelsDropTable.Parse(drops, DropFile), TravelsMonsterTable.Parse(Monsters(monsterTypes), MonsterFile));
    }

    /// <summary>The tables of a whole world: the items and loot above and 41 monster types.</summary>
    /// <returns>The tables.</returns>
    public static TravelsObjectTables WorldTables()
    {
        return Tables(WorldMonsterTypes);
    }

    /// <summary>A draw source that hands out a script and fails loudly past its end.</summary>
    /// <param name="draws">The draws in order.</param>
    /// <returns>The source.</returns>
    public static Func<int> Script(IReadOnlyList<int> draws)
    {
        var next = 0;
        return () => next < draws.Count
            ? draws[next++]
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The script holds {draws.Count} draws; draw {next + 1} was asked for."));
    }

    private static void WriteShort(List<byte> bytes, int value)
    {
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)value);
    }

    private static void WriteUtf(List<byte> bytes, string value)
    {
        var payload = Encoding.UTF8.GetBytes(value);
        WriteShort(bytes, payload.Length);
        bytes.AddRange(payload);
    }
}
