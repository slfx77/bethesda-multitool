using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     Stormhold's and Dawnstar's own in-game map, drawn for one whole map: a value a cell by each game's own rule
///     (<see cref="Values" />), and a color a value by the draw both games share (<see cref="Color" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>What the games draw.</b> No asset holds the map. Both games build it while they run, on every pass of
///         their run loop, as a window of 7 x 7 cells at 3 pixels a cell (the small map) or 17 x 17 cells at 5
///         pixels a cell (the large map, which the star key toggles), centered on the player and turned with the
///         player's facing (heading up). Nothing is remembered of the cells already seen, so there is no fog; past a
///         map edge the window reads the neighbor map's cells. The window's center cell is painted green (0, 255, 0)
///         for the player, over the cell's color in Stormhold and instead of it in Dawnstar (TRAVELS-3D p6
///         READ-stormhold.md section 1; VERIFY-dawnstar.md section 2).
///     </para>
///     <para>
///         <b>What this type draws.</b> The same cells, every cell of one map, whole and north up: the picture's row y
///         is the map's row y (0 the north row) and its column x the map's column x (0 the west column), one pixel a
///         cell, as the floor plans are drawn (<see cref="TravelsWorldMapBuilder" />). It draws no window, frame,
///         facing letter or player cell, and nothing of a neighbor map.
///     </para>
///     <para>
///         <b>The colors</b> (<see cref="Color" />) are the same literals in the same order in both games: a value of
///         exactly 1 is black, exactly 0 white, else a value with bit 2 red, else bit 4 blue, else bit 8 the
///         purple 0xCC00FF; for any other value the games paint nothing (Stormhold: TRAVELS-3D
///         javap/stormhold/e.txt 2713-2813; Dawnstar: javap/dawnstar/e.txt 2911-2931 and 2996-3074, where rock is
///         left unpainted over the window's black fill).
///     </para>
///     <para>
///         <b>The values differ by game.</b> Dawnstar's comes from the stored cell alone, the grid with its object
///         bits (<see cref="DawnstarValue" />). Stormhold's keeps only the grid's rock or special cell
///         (<see cref="StormholdBase" />), then marks the objects from the map's own record tables: every chest in a
///         dungeon, the present people in the camp. So the two games color different cells for the same stored
///         grid: a Stormhold chest standing on rock is blue, a Dawnstar rock cell with a chest bit is black, and
///         Stormhold never colors a grid's chest or person bit by itself.
///     </para>
///     <para>
///         <b>Which objects.</b> The objects are those the objects layer shows: a new game, and Stormhold's groups 1
///         to 8 as the game places them when they open (<see cref="TravelsObjectState" />). The games color a monster
///         red only after their view pass has seen it unoccluded in one of the forward object slots (the flag is kept
///         through moves and saves and never cleared; a new monster starts without it). No view pass has run for
///         these objects, so no monster is red: <see cref="Values" /> never sets bit 2, while <see cref="Color" />
///         still draws a value with bit 2 red, as the games do.
///     </para>
///     <para>
///         Read from the games' classes with <c>javap</c> as a behavior oracle (clean room: nothing is
///         transliterated).
///     </para>
/// </remarks>
internal static class TravelsGameMap
{
    /// <summary>Exactly this value is rock.</summary>
    private const byte RockValue = (byte)TravelsCellBits.Rock;

    /// <summary>The map's monster bit (2).</summary>
    private const byte MonsterBit = (byte)TravelsCellBits.Monster;

    /// <summary>The map's object bit (4): a chest, a bag or a person on the map.</summary>
    private const byte ObjectBit = (byte)TravelsCellBits.Bag;

    /// <summary>The special cell's bit (8).</summary>
    private const byte SpecialBit = (byte)TravelsCellBits.Warp;

    /// <summary>The stored bits Dawnstar's map reads as an object: 4, 16 (a chest) and 32 (a person).</summary>
    private const byte DawnstarObjectBits =
        (byte)(TravelsCellBits.Bag | TravelsCellBits.Chest | TravelsCellBits.Person);

    /// <summary>Rock (a map value of exactly 1): black.</summary>
    public static (byte R, byte G, byte B) RockColor { get; } = (0, 0, 0);

    /// <summary>Open floor (a map value of exactly 0): white.</summary>
    public static (byte R, byte G, byte B) OpenColor { get; } = (255, 255, 255);

    /// <summary>A monster the game has seen (bit 2): red.</summary>
    public static (byte R, byte G, byte B) MonsterColor { get; } = (255, 0, 0);

    /// <summary>A chest, a bag or a person (bit 4): blue.</summary>
    public static (byte R, byte G, byte B) ObjectColor { get; } = (0, 0, 255);

    /// <summary>The special cell (bit 8): the purple 0xCC00FF.</summary>
    public static (byte R, byte G, byte B) SpecialColor { get; } = (204, 0, 255);

    /// <summary>
    ///     The color both games paint a map value in. The tests run in the games' order and the first that holds
    ///     paints the cell: exactly 1 rock (black), exactly 0 open (white), then bit 2 a monster (red), then bit 4 an
    ///     object (blue), then bit 8 the special cell (0xCC00FF). Rock is an equality, not a bit test, so 3 is red and
    ///     9 purple; bit 2 is tested before bit 4 and bit 4 before bit 8, so 6 is red and 12 blue (Stormhold:
    ///     TRAVELS-3D javap/stormhold/e.txt 2713-2798; Dawnstar: javap/dawnstar/e.txt 3018-3074).
    /// </summary>
    /// <param name="value">The map value of a cell.</param>
    /// <returns>The color.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     A value none of the tests matches (16, 32 or 64 alone, for example): the games paint nothing there, so the
    ///     cell shows a backdrop that differs by game and map size, and neither game's value rule makes such a value.
    /// </exception>
    public static (byte R, byte G, byte B) Color(byte value)
    {
        if (value == RockValue)
        {
            return RockColor;
        }

        if (value == 0)
        {
            return OpenColor;
        }

        if ((value & MonsterBit) != 0)
        {
            return MonsterColor;
        }

        if ((value & ObjectBit) != 0)
        {
            return ObjectColor;
        }

        if ((value & SpecialBit) != 0)
        {
            return SpecialColor;
        }

        throw new ArgumentOutOfRangeException(nameof(value), value,
            "The games paint nothing for a map value that is not 0 or 1 and has none of the bits 2, 4 and 8; " +
            "neither game's value rule makes one.");
    }

    /// <summary>
    ///     Dawnstar's map value of a stored cell (the grid with its object bits), without the monster flag: a cell with
    ///     bit 1 is rock (1) and nothing else is added; else a cell with any of the bits 4, 16 or 32 is an object (4),
    ///     and its bit 8 is not kept; else the value is the stored bit 8 (8 or 0). The game then adds bit 2 to a
    ///     non-rock cell with a monster whose seen flag is set, which no object shown here has (Dawnstar i.class,
    ///     TRAVELS-3D javap/dawnstar/i.txt 1188-1299; the copy for the east and west facings 1331-1442).
    /// </summary>
    /// <param name="stored">The stored cell.</param>
    /// <returns>1, 4, 8 or 0.</returns>
    public static byte DawnstarValue(byte stored)
    {
        if ((stored & RockValue) != 0)
        {
            return RockValue;
        }

        if ((stored & DawnstarObjectBits) != 0)
        {
            return ObjectBit;
        }

        return (byte)(stored & SpecialBit);
    }

    /// <summary>
    ///     Stormhold's base map value of a stored cell: its bit 1 when set (rock, 1), else its bit 8 (8 or 0). Every
    ///     other bit (2, 4, 16, 32 and 64) is dropped: the objects come from the map's own records
    ///     (<see cref="Values" />; Stormhold i.class, TRAVELS-3D javap/stormhold/i.txt 2698-2753).
    /// </summary>
    /// <param name="stored">The stored cell.</param>
    /// <returns>1, 8 or 0.</returns>
    public static byte StormholdBase(byte stored)
    {
        return (stored & RockValue) != 0 ? RockValue : (byte)(stored & SpecialBit);
    }

    /// <summary>
    ///     One map's in-game map values, one a cell in the engine's order (cell (x, y) is byte <c>size * x + y</c>, as
    ///     <see cref="TravelsInteriorGrid" /> stores them).
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <b>Dawnstar</b>: <see cref="DawnstarValue" /> of every stored cell of
    ///         <see cref="TravelsMapObjects.Grid" /> (the grid with bits 2 and 16 where the objects were placed, and 32
    ///         on the people's cells as the walls and the hub pattern write it); no record is read.
    ///     </para>
    ///     <para>
    ///         <b>Stormhold</b>: <see cref="StormholdBase" /> of every stored cell, then bit 4 added from the map's own
    ///         records, chosen by the map id as the game chooses (TRAVELS-3D javap/stormhold/i.txt 2762-2765), never by
    ///         the grid's size. In the camp (map 1), at every person <see cref="TravelsMapObjects.People" /> lists: the
    ///         game reads its people table, each present person of rows 0 to 5, and row 6, Varus the Warden, only while
    ///         he visits (2955-3016), which a new game does not start with; this method draws exactly the people it is
    ///         given and keeps no table of its own. In a dungeon, at every chest, unconditionally (2826-2885); the game
    ///         also adds bit 4 for each bag whose flag is set (2886-2953), and no bag record is generated. Monsters are
    ///         not marked (see the type's remarks), and neither a camp chest nor a dungeon person is read.
    ///     </para>
    ///     <para>
    ///         <b>Refusals</b>, in this order: null objects; a game other than Stormhold or Dawnstar; a map whose walls
    ///         were refused (no grid); a record this method reads whose cell lies outside the map (a record belongs to
    ///         its own map), checked before any value is written. Dawnstar reads no record, so it checks none.
    ///     </para>
    /// </remarks>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="objects">The map's objects, with its grid.</param>
    /// <returns>The <c>size * size</c> values, each 0, 1, 4, 5, 8 or 12.</returns>
    /// <exception cref="ArgumentNullException">The objects are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    /// <exception cref="ArgumentException">
    ///     The objects have no grid (the walls were refused), or a record Stormhold's rule reads stands outside the map.
    /// </exception>
    public static byte[] Values(BethesdaGame game, TravelsMapObjects objects)
    {
        return ValuesOf(game, objects).Values;
    }

    /// <summary>
    ///     One map's in-game map as a picture: one opaque pixel a cell in the color of its value, pixel
    ///     <c>(y * size + x) * 4</c> holding cell (x, y), so that the picture's row y is the map's row y (north first)
    ///     and its column x the map's column x (west first).
    /// </summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="objects">The map's objects, with its grid.</param>
    /// <returns>A <c>size</c> x <c>size</c> RGBA picture, alpha 255.</returns>
    /// <exception cref="ArgumentNullException">The objects are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    /// <exception cref="ArgumentException">
    ///     The objects have no grid (the walls were refused), or a record Stormhold's rule reads stands outside the map.
    /// </exception>
    public static DecodedImage Picture(BethesdaGame game, TravelsMapObjects objects)
    {
        var (values, size) = ValuesOf(game, objects);
        var pixels = new byte[values.Length * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var (red, green, blue) = Color(values[TravelsInteriorGrid.Offset(size, x, y)]);
                var at = (y * size + x) * 4;
                pixels[at] = red;
                pixels[at + 1] = green;
                pixels[at + 2] = blue;
                pixels[at + 3] = 255;
            }
        }

        return new DecodedImage(size, size, pixels);
    }

    /// <summary>The values and the grid's size, after the refusals <see cref="Values" /> names.</summary>
    private static (byte[] Values, int Size) ValuesOf(BethesdaGame game, TravelsMapObjects objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game, "Only Stormhold and Dawnstar share this engine.");
        }

        if (objects.Grid is not { } grid)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"Map {objects.MapId} has no grid (its walls were refused), so it has no in-game map."),
                nameof(objects));
        }

        return (game == BethesdaGame.Dawnstar ? DawnstarValues(grid) : StormholdValues(objects, grid), grid.Size);
    }

    /// <summary>Dawnstar: the value of every stored cell; no record is read.</summary>
    private static byte[] DawnstarValues(TravelsInteriorGrid grid)
    {
        var cells = grid.Cells;
        var values = new byte[cells.Length];
        for (var at = 0; at < values.Length; at++)
        {
            values[at] = DawnstarValue(cells[at]);
        }

        return values;
    }

    /// <summary>
    ///     Stormhold: the base of every stored cell, then bit 4 at the camp's listed people or at a dungeon's chests,
    ///     every such record checked against the map before any value is written.
    /// </summary>
    private static byte[] StormholdValues(TravelsMapObjects objects, TravelsInteriorGrid grid)
    {
        var size = grid.Size;
        var camp = objects.MapId == TravelsDungeonLayout.HubId;
        var marked = new List<(int X, int Y)>(camp ? objects.People.Length : objects.Chests.Length);
        if (camp)
        {
            foreach (var person in objects.People)
            {
                marked.Add(Inside(objects.MapId, size, "person", person.Row, person.X, person.Y, nameof(objects)));
            }
        }
        else
        {
            foreach (var chest in objects.Chests)
            {
                marked.Add(Inside(objects.MapId, size, "chest", chest.Position, chest.X, chest.Y, nameof(objects)));
            }
        }

        var cells = grid.Cells;
        var values = new byte[cells.Length];
        for (var at = 0; at < values.Length; at++)
        {
            values[at] = StormholdBase(cells[at]);
        }

        foreach (var (x, y) in marked)
        {
            values[TravelsInteriorGrid.Offset(size, x, y)] |= ObjectBit;
        }

        return values;
    }

    /// <summary>
    ///     A record's cell, refused with an <see cref="ArgumentException" /> naming <paramref name="paramName" /> when
    ///     it lies outside the map's <c>size</c> x <c>size</c> cells (never left to the grid's indexer).
    /// </summary>
    private static (int X, int Y) Inside(int mapId, int size, string kind, int index, int x, int y, string paramName)
    {
        if (x < 0 || x >= size || y < 0 || y >= size)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Map {mapId}'s {kind} {index} stands at ({x}, {y}), outside the map's {size} x {size} cells; " +
                    $"a record belongs to its own map."),
                paramName);
        }

        return (x, y);
    }
}
