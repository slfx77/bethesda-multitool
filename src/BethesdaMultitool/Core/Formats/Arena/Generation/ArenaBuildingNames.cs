using System.Text;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The building names Arena composes beyond the tavern and temple names of a city's records
///     (<see cref="ArenaCityBuildings.TavernName" />, <see cref="ArenaCityBuildings.TempleName" />): the expanded
///     equipment store names and the wilderness tavern and temple names. Read off ACD.EXE v1.07 by
///     TestOutput/arena-building-names-re-20261012 (SPEC sections 3.4 and 4) and confirmed by
///     TestOutput/arena-building-names-re-verify-20261012 (all 2,929 retail stores, 4,096 of 4,096 wilderness cells of
///     each kind); the same routines in A.EXE v1.06 and the v1.04 floppy A.EXE.
///     <para>
///         Every name starts its own <see cref="ArenaRandom" /> from its own seed; the game saves and restores its
///         generator state around each (the expander 2DA2:000E / 2DA2:00D6, the name generator 1194:080B / 1194:08D8), so
///         naming never disturbs generation.
///     </para>
///     <para>
///         Not modeled, by decision (SPEC 3.6): the interior-text <c>%nt</c> token tests the coastal list over 59 bytes
///         (2DA2:0A38) where the door label and the "where is" list test 58 (1194:E580), so 12 of the 15 taverns of
///         Riverbridge (province 3 local 20, id byte 0x74, the byte after the list) read coastal suffixes in text and
///         inland ones on the label (the other 3 draw suffixes the two lists share); and <c>%en</c> (2DA2:05DC) writes the store's column and row through the record
///         segment, so its <c>%ef</c> and <c>%n</c> use whatever coordinates DGROUP:8A52 last held. BMT gives the label's
///         name, which is also the entry text whenever the label ran first.
///     </para>
/// </summary>
internal static class ArenaBuildingNames
{
    /// <summary>Tavern prefix and suffix draws in the wilderness (2DA2:09A2 and 2DA2:09AE <c>mov bx, 0x17</c>).</summary>
    public const int WildernessTavernDraw = 23;

    /// <summary>Temple prefix draw in the wilderness (2DA2:0DD7 <c>mov bx, 3</c>).</summary>
    public const int WildernessTemplePrefixDraw = 3;

    /// <summary>
    ///     Temple suffix draw in the wilderness (2DA2:0DE3 <c>mov bx, 5</c>), always 5, unlike the city's 5, 9 or 10 by
    ///     prefix (<see cref="ArenaGenerationTables.TempleSuffixCounts" />).
    /// </summary>
    public const int WildernessTempleSuffixDraw = 5;

    /// <summary>
    ///     Voxels per wilderness chunk side: the seed adds one to the window's corner cell on an axis where the player's
    ///     position is at or past 0x2000 units (2DA2:0981..2DA2:099C, 2DA2:0DB6..2DA2:0DD1), the second chunk of the
    ///     window.
    /// </summary>
    public const int ChunkVoxels = ArenaRmdFile.Width;

    /// <summary>The token a first name replaces (2DA2:05A7).</summary>
    public const string FirstNameToken = "%ef";

    /// <summary>The token a whole name replaces (2DA2:07F1).</summary>
    public const string FullNameToken = "%n";

    /// <summary>The token the city-type word replaces (2DA2:03C3).</summary>
    public const string CityTypeToken = "%ct";

    /// <summary>
    ///     The seed of a store's <c>%ef</c> (2DA2:05A8..05B0): <c>(row &lt;&lt; 16) | column</c>, DGROUP:8A54 high and
    ///     DGROUP:8A52 low, which 1194:E626 writes with the record's row and column.
    /// </summary>
    public static uint FirstNameSeed(int column, int row)
    {
        return ((uint)row << 16) | (uint)column;
    }

    /// <summary>
    ///     The seed of a store's <c>%n</c> (2DA2:0807..080F): <c>(column &lt;&lt; 16) | row</c>, the two words SWAPPED
    ///     relative to <see cref="FirstNameSeed" />.
    /// </summary>
    public static uint FullNameSeed(int column, int row)
    {
        return ((uint)column << 16) | (uint)row;
    }

    /// <summary>
    ///     An equipment store's name (1194:E626, then the token expander 2DA2:000A): the template
    ///     <see cref="ArenaCityBuildings.EquipmentTemplate" /> with its token filled.
    /// </summary>
    /// <param name="record">The store's record.</param>
    /// <param name="pools">The executable's pools.</param>
    /// <param name="names">The name generator.</param>
    /// <param name="race">The race the generator is passed: the location's province (DGROUP:0A46), 8 for the Imperial City.</param>
    /// <param name="cityTypeWord">The location's <c>%ct</c> word (<see cref="ArenaGenerationTables.CityTypeWords" />).</param>
    public static string EquipmentName(ArenaBuildingRecord record, ArenaBuildingNamePools pools, ArenaNameGenerator names,
        int race, string cityTypeWord)
    {
        return ExpandEquipmentTemplate(ArenaCityBuildings.EquipmentTemplate(record, pools), record.Column, record.Row, names,
            race, cityTypeWord);
    }

    /// <summary>
    ///     Fills the tokens a store template carries, as 2DA2:000A does for the three the pools use (seven of the twenty
    ///     prefixes carry one): <c>%ef</c>, the generated male name of seed <see cref="FirstNameSeed" /> cut at its first
    ///     space (2DA2:05C7..05D6; a one-word name is kept whole); <c>%n</c>, the whole generated male name of seed
    ///     <see cref="FullNameSeed" /> (when no NPC is selected, DGROUP:CB5E = 0xFFFF, which 1194:E626 forces); and
    ///     <c>%ct</c>, the city-type word exactly as stored. The expander reads a token's letters by its table (v1.07
    ///     3276:7686: a second letter only when the next character is a to y), so <c>%n</c> is a token only when no such
    ///     letter follows; any other <c>%</c> text is copied as stored. A replacement never holds <c>%</c>
    ///     (<see cref="ArenaNameChunks" /> refuses a syllable with one), so the expander's rescan finds nothing more.
    /// </summary>
    public static string ExpandEquipmentTemplate(string template, int column, int row, ArenaNameGenerator names, int race,
        string cityTypeWord)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(cityTypeWord);
        var text = new StringBuilder(template.Length + 16);
        var at = 0;
        while (at < template.Length)
        {
            if (template[at] != '%')
            {
                text.Append(template[at]);
                at++;
                continue;
            }

            if (string.CompareOrdinal(template, at, FirstNameToken, 0, FirstNameToken.Length) == 0)
            {
                var name = names.Generate(race, false, FirstNameSeed(column, row));
                var space = name.IndexOf(' ', StringComparison.Ordinal);
                text.Append(space < 0 ? name : name[..space]);
                at += FirstNameToken.Length;
            }
            else if (string.CompareOrdinal(template, at, CityTypeToken, 0, CityTypeToken.Length) == 0)
            {
                text.Append(cityTypeWord);
                at += CityTypeToken.Length;
            }
            else if (string.CompareOrdinal(template, at, FullNameToken, 0, FullNameToken.Length) == 0
                     && !IsTokenLetter(template, at + FullNameToken.Length))
            {
                text.Append(names.Generate(race, false, FullNameSeed(column, row)));
                at += FullNameToken.Length;
            }
            else
            {
                text.Append('%');
                at++;
            }
        }

        return text.ToString();
    }

    /// <summary>
    ///     The wilderness grid cell that names a door at plane (column, row) of the window whose top-left cell is
    ///     (<paramref name="windowX" />, <paramref name="windowY" />): the cell of the chunk the door lies in. The game seeds
    ///     with the chunk the PLAYER stands in, which is always the door's: no shipped chunk holds a tavern or temple door
    ///     within 5 voxels of its edge and a door is usable from at most 220 units (0000:43E1).
    /// </summary>
    public static (int X, int Y) WildernessCell(int windowX, int windowY, int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, 2 * ChunkVoxels);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, 2 * ChunkVoxels);
        return (windowX + (column >= ChunkVoxels ? 1 : 0), windowY + (row >= ChunkVoxels ? 1 : 0));
    }

    /// <summary>
    ///     A wilderness name's seed: <c>(cellY &lt;&lt; 16) | cellX</c> (2DA2:0981..099C, 2DA2:0DB6..0DD1), each cell the
    ///     16-bit window word DGROUP:0608 / 060A plus the quarter's 0 or 1. The words are 16-bit, so an edge window's corner
    ///     of -1 (<see cref="ArenaWildernessWindow.IsEdge" />) is 0xFFFF in its half of the seed, not a sign-extended 32-bit
    ///     -1 (Assumed from the word width: no retail catalog window is an edge window, so no game run pins it).
    /// </summary>
    public static uint WildernessSeed(int cellX, int cellY)
    {
        return ((uint)(cellY & 0xFFFF) << 16) | (uint)(cellX & 0xFFFF);
    }

    /// <summary>A wilderness tavern's draws (2DA2:094F): prefix <c>r % 23</c>, then suffix <c>r % 23</c>.</summary>
    public static (int First, int Second) WildernessTavernDraws(int cellX, int cellY)
    {
        var random = new ArenaRandom(WildernessSeed(cellX, cellY));
        int first = random.NextInRange(0, WildernessTavernDraw);
        int second = random.NextInRange(0, WildernessTavernDraw);
        return (first, second);
    }

    /// <summary>A wilderness temple's draws (2DA2:0D8C): prefix <c>r % 3</c>, then suffix <c>r % 5</c>.</summary>
    public static (int First, int Second) WildernessTempleDraws(int cellX, int cellY)
    {
        var random = new ArenaRandom(WildernessSeed(cellX, cellY));
        int first = random.NextInRange(0, WildernessTemplePrefixDraw);
        int second = random.NextInRange(0, WildernessTempleSuffixDraw);
        return (first, second);
    }

    /// <summary>
    ///     A wilderness tavern's name: prefix, a space and an INLAND suffix, always (the coastal test runs with AL = 0xFF,
    ///     an id byte no coastal entry holds).
    /// </summary>
    public static string WildernessTavernName(int cellX, int cellY, ArenaBuildingNamePools pools)
    {
        var (first, second) = WildernessTavernDraws(cellX, cellY);
        return ArenaCityBuildings.TavernName(new ArenaBuildingRecord(cellX, cellY, first, second), pools, false);
    }

    /// <summary>A wilderness temple's name: prefix and suffix, no separator (the prefixes end in a space).</summary>
    public static string WildernessTempleName(int cellX, int cellY, ArenaBuildingNamePools pools)
    {
        var (first, second) = WildernessTempleDraws(cellX, cellY);
        return ArenaCityBuildings.TempleName(new ArenaBuildingRecord(cellX, cellY, first, second), pools);
    }

    /// <summary>Whether the character at <paramref name="at" /> extends a token (3276:7686: a to y).</summary>
    private static bool IsTokenLetter(string text, int at)
    {
        return at < text.Length && text[at] is >= 'a' and <= 'y';
    }
}
