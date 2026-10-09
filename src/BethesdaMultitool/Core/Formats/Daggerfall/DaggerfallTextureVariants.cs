using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's model texture variants (B5, read from FALL.EXE 1.07 and the 1.0 CD and independently verified,
///     2026-10-09: <see cref="Evidence" />): when a model is loaded, sub_85407 runs sub_14518, which gives every plane the
///     TEXTURE set sub_145CD picks for its stored set and record in the scene's context: the environment, the climate's
///     digit, the weather byte and, in a dungeon, a five-word table of the location. This is the one place BMT decides it,
///     for every path that textures a Daggerfall model in a context: the RMB, RDB and dungeon scene readers through the
///     XnGine model reader, and the legacy block, dungeon and level-preview paths through
///     <see cref="DaggerfallMeshTextureSource" />. A mesh read alone has no context and keeps its stored sets.
/// </summary>
/// <remarks>
///     <para>
///         sub_145CD (<see cref="Archive" />; the B5 verifier's transcription, which this restates, equals the shipped code on
///         all 81,920 inputs it tried): s = archive % 100. Exterior: s in {2, 7, 9, 12, 14, 17, 26, 35, 38, 42, 58, 61, 64,
///         69, 74} (0x179970) becomes digit x 100 + s, plus 1 when the weather byte is 5 and s is not 74; s = 74 with a
///         record above 2 is kept; any other s is kept. Interior: s in {11, 16, 19, 20, 22, 23, 24, 28, 37, 40, 44, 60, 63,
///         66, 74} (0x17998E) becomes digit x 100 + s, 74 as above, with no weather term. Dungeon: s = 74 becomes digit x 100
///         + 74 for a record up to 2 and is kept above; the sets 119, 120, 122, 123 and 124 (0x17995C) take the five words of
///         the dungeon's table (0x179966) in that order; 168 becomes digit x 100 + 68; anything else is kept. No rule holds
///         s = 0 or 1, so the solid sets 000 and 001 are never remapped.
///     </para>
///     <para>
///         The digit is byte 0x17CA0A[climate index], the climate index being the climate value - 224 with the ocean value
///         223 stored as 228 (0x20181): 0, 0, 1, 4, 4, 0, 3, 3, 3 for 224 to 232, the digit RE-31's ground set is built from.
///         The class is byte 0x179D74[climate]: 0, 0, 1, 2, 3, 4, 5, 5, 5 for 224 to 232 (the ocean, stored as 228, class 3;
///         the B5 verifier, where the investigator's transcription indexed the raw 223 and read class 0).
///     </para>
///     <para>
///         The dungeon table (sub_1478f, called by enter_dungeon at 0x86909; <see cref="DungeonTable" />): d = byte
///         0x17CA0A[class], the CLASS and not the climate index; when d is 1 (climate 227) nothing is written and the table
///         keeps the previous dungeon's words, which at game start are 119, 120, 122, 123 and 124
///         (<see cref="GameStartTable" />, keeping those sets); otherwise srand(location id) and, five times, r = rand() % 5
///         with 2 read as 4, the word r + 0x179954[d] (19, 119, 319, 419, and for d = 4 the word one past the table,
///         0x17995C[0] = 119). rand is Watcom's: s = s x 0x41C64E6D + 0x3039, the result (s &gt;&gt; 16) &amp; 0x7FFF; the
///         routine reseeds with srand(rand()) afterwards (the verifier), which leaves the table as computed.
///     </para>
/// </remarks>
internal sealed class DaggerfallTextureVariants
{
    /// <summary>The rule.</summary>
    public const string RuleId = "bmt.daggerfall.texture-variants/1";

    /// <summary>The climate a context takes when none is known: 231, the presentation default of the RMB scenes.</summary>
    public const int DefaultClimate = 231;

    /// <summary>The weather byte that adds 1 to a remapped exterior set (snow).</summary>
    public const int SnowWeather = 5;

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read from FALL.EXE 1.07 and the 1.0 CD and independently verified (B5, 2026-10-09, TestOutput/fall-exe-dungeon-" +
        "199-person-flats-re-20261009 and -verify): sub_85163 caches models by (variant << 17) + id and on a miss sub_85407 " +
        "loads the record and runs sub_14518, which sets [0x190CE5] = class 0x179D74[climate] and [0x190CE4] = digit " +
        "0x17CA0A[climate - 224] (the ocean 223 stored as 228) and rewrites each plane's word +2 as sub_145CD(set, record) " +
        "<< 7 | record; sub_145CD's rule as transcribed equals the shipped code on 81,920 of 81,920 inputs (environments 0 " +
        "to 3, digits 0, 1, 3, 4, weather 4 and 5, sets 0 to 511, records 0, 1, 2, 3, 40); measured: the rule predicts the " +
        "captured planes 1,916 of 1,916 in Privateer's Hold (dungeon, climate 231: 120 -> 22, 122 -> 19, 124 -> 20, 74 -> 374, " +
        "168 -> 368; no remap 1,029, the climate index for the class 1,888) and 2,840 of 2,840 in Daggerfall city (exterior, " +
        "digit 3, weather 3: 112 -> 312, 169 -> 369, 164 -> 364 and more; no remap 1,899, weather 5 assumed 1,830)";

    /// <summary>The evidence of the dungeon table.</summary>
    public const string DungeonTableEvidence =
        "read and emulated (B5, verified): sub_1478f (called by enter_dungeon) takes d = 0x17CA0A[0x179D74[climate]], " +
        "leaves the table at 0x179966 as it was when d = 1, and otherwise seeds srand(location id) and writes five words " +
        "r + 0x179954[d], r = rand() % 5 with 2 read as 4; its Python transcription equals the shipped routine on 400 of " +
        "400 (location, climate) pairs, and Privateer's Hold (location 50050, climate 231) gives 23, 22, 19, 22, 20, the " +
        "captured words (the climate index instead of the class would give 423, 422, 419, 422, 420)";

    private static readonly int[] ExteriorSets = [2, 7, 9, 12, 14, 17, 26, 35, 38, 42, 58, 61, 64, 69, 74];
    private static readonly int[] InteriorSets = [11, 16, 19, 20, 22, 23, 24, 28, 37, 40, 44, 60, 63, 66, 74];
    private static readonly int[] DungeonSets = [119, 120, 122, 123, 124];
    private static readonly int[] DungeonBases = [19, 119, 319, 419, 119];
    private static readonly int[] Digits = [0, 0, 1, 4, 4, 0, 3, 3, 3];
    private static readonly int[] Classes = [0, 0, 1, 2, 3, 4, 5, 5, 5];

    private DaggerfallTextureVariants(DaggerfallTextureEnvironment environment, int climate, int weather,
        IReadOnlyList<int> table, string source)
    {
        Environment = environment;
        Climate = climate;
        Digit = DigitOf(climate);
        Weather = weather;
        Table = table;
        Source = source;
    }

    /// <summary>The table a dungeon keeps at game start (0x17995C): the five sets themselves, so none is remapped.</summary>
    public static IReadOnlyList<int> GameStartTable { get; } = Array.AsReadOnly(DungeonSets);

    /// <summary>
    ///     The context of an RDB block read alone, which belongs to no dungeon: a dungeon (FALL.EXE draws RDB blocks only
    ///     there) of the presentation default climate 231 (digit 3) with the game-start table, which keeps the sets 119 to
    ///     124; so 74 (records 0 to 2) draws 374 and 168 draws 368.
    /// </summary>
    public static DaggerfallTextureVariants DungeonBlockAlone { get; } = Dungeon(DefaultClimate, GameStartTable,
        "a block read alone belongs to no dungeon: the presentation default climate 231 and the game-start table " +
        "(119, 120, 122, 123, 124, which keeps those sets)");

    /// <summary>
    ///     The context of an RMB block read with no climate and no weather: an exterior of the presentation default climate
    ///     231 (digit 3) under a weather byte that is not 5.
    /// </summary>
    public static DaggerfallTextureVariants ExteriorDefault { get; } = Exterior(DefaultClimate, 0,
        "the presentation default climate 231 (a block alone states none); weather not 5 (no snow)");

    /// <summary>The environment.</summary>
    public DaggerfallTextureEnvironment Environment { get; }

    /// <summary>The climate value (223 to 232).</summary>
    public int Climate { get; }

    /// <summary>The climate's digit (<see cref="DigitOf" />).</summary>
    public int Digit { get; }

    /// <summary>The weather byte of an exterior (only 5 changes anything), 0 elsewhere.</summary>
    public int Weather { get; }

    /// <summary>A dungeon's five words for the sets 119, 120, 122, 123 and 124; empty elsewhere.</summary>
    public IReadOnlyList<int> Table { get; }

    /// <summary>Where the context came from (the caller's statement, kept for the rows).</summary>
    public string Source { get; }

    /// <summary>The climate index FALL.EXE looks the digit up by: the value - 224, the ocean value 223 read as 228.</summary>
    /// <param name="climate">A climate value, 223 to 232.</param>
    /// <returns>The index, 0 to 8.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is no climate.</exception>
    public static int ClimateIndex(int climate)
    {
        if (climate is < 223 or > 232)
        {
            throw new ArgumentOutOfRangeException(nameof(climate), climate, "A Daggerfall climate value is 223 to 232.");
        }

        return (climate == 223 ? 228 : climate) - 224;
    }

    /// <summary>The climate's digit, byte 0x17CA0A[climate index].</summary>
    /// <param name="climate">A climate value, 223 to 232.</param>
    /// <returns>The digit.</returns>
    public static int DigitOf(int climate)
    {
        return Digits[ClimateIndex(climate)];
    }

    /// <summary>The climate's class, byte 0x179D74[climate] (the ocean read as 228).</summary>
    /// <param name="climate">A climate value, 223 to 232.</param>
    /// <returns>The class, 0 to 5.</returns>
    public static int ClassOf(int climate)
    {
        return Classes[ClimateIndex(climate)];
    }

    /// <summary>
    ///     A dungeon's five words as sub_1478f writes them for a location (see the type remarks), or null when the climate's
    ///     class reads digit 1 (climate 227) and the routine keeps the previous dungeon's table.
    /// </summary>
    /// <param name="climate">The climate value at the dungeon.</param>
    /// <param name="locationId">The dungeon's location id (the record header's u16 at +33).</param>
    /// <returns>The words, or null.</returns>
    public static IReadOnlyList<int>? DungeonTable(int climate, ushort locationId)
    {
        var d = Digits[ClassOf(climate)];
        if (d == 1)
        {
            return null;
        }

        var state = (uint)locationId;
        var table = new int[DungeonSets.Length];
        for (var k = 0; k < table.Length; k++)
        {
            state = unchecked(state * 0x41C64E6Du + 0x3039u);
            var r = (int)((state >> 16) & 0x7FFF) % 5;
            table[k] = (r == 2 ? 4 : r) + DungeonBases[d];
        }

        return Array.AsReadOnly(table);
    }

    /// <summary>An exterior's context.</summary>
    /// <param name="climate">The climate value.</param>
    /// <param name="weather">The weather byte (5 is snow).</param>
    /// <param name="source">Where the context came from.</param>
    /// <returns>The context.</returns>
    public static DaggerfallTextureVariants Exterior(int climate, int weather, string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(weather);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(weather, 255);
        return new DaggerfallTextureVariants(DaggerfallTextureEnvironment.Exterior, climate, weather, [], source);
    }

    /// <summary>A building interior's context.</summary>
    /// <param name="climate">The climate value.</param>
    /// <param name="source">Where the context came from.</param>
    /// <returns>The context.</returns>
    public static DaggerfallTextureVariants Interior(int climate, string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new DaggerfallTextureVariants(DaggerfallTextureEnvironment.Interior, climate, 0, [], source);
    }

    /// <summary>A dungeon's context.</summary>
    /// <param name="climate">The climate value at the dungeon.</param>
    /// <param name="table">The dungeon's five words (<see cref="DungeonTable" />, or <see cref="GameStartTable" />).</param>
    /// <param name="source">Where the context came from.</param>
    /// <returns>The context.</returns>
    /// <exception cref="ArgumentException">The table does not hold five words.</exception>
    public static DaggerfallTextureVariants Dungeon(int climate, IReadOnlyList<int> table, string source)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(source);
        if (table.Count != DungeonSets.Length)
        {
            throw new ArgumentException("A dungeon's texture table holds five words.", nameof(table));
        }

        return new DaggerfallTextureVariants(DaggerfallTextureEnvironment.Dungeon, climate, 0, table.ToArray(), source);
    }

    /// <summary>The TEXTURE set FALL.EXE draws a plane of a stored set and record from in this context (sub_145CD).</summary>
    /// <param name="archive">The plane's stored TEXTURE set.</param>
    /// <param name="record">The plane's record.</param>
    /// <returns>The set drawn.</returns>
    public int Archive(int archive, int record)
    {
        var s = archive % 100;
        switch (Environment)
        {
            case DaggerfallTextureEnvironment.Exterior:
                if (!ExteriorSets.Contains(s) || (s == 74 && record > 2))
                {
                    return archive;
                }

                return Digit * 100 + s + (Weather == SnowWeather && s != 74 ? 1 : 0);
            case DaggerfallTextureEnvironment.Interior:
                if (!InteriorSets.Contains(s) || (s == 74 && record > 2))
                {
                    return archive;
                }

                return Digit * 100 + s;
            default:
                if (s == 74)
                {
                    return record > 2 ? archive : Digit * 100 + 74;
                }

                var index = Array.IndexOf(DungeonSets, archive);
                if (index >= 0)
                {
                    return Table[index];
                }

                return archive == 168 ? Digit * 100 + 68 : archive;
        }
    }

    /// <summary>A one-line description: the environment, the climate and digit, the weather or the table, and the source.</summary>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var detail = Environment switch
        {
            DaggerfallTextureEnvironment.Exterior => string.Create(culture, $"weather {Weather}"),
            DaggerfallTextureEnvironment.Dungeon => "table " + string.Join(", ", Table),
            _ => "no weather term"
        };
        return string.Create(culture,
            $"{Environment.ToString().ToLowerInvariant()}, climate {Climate} (digit {Digit}), {detail}: {Source}");
    }
}
