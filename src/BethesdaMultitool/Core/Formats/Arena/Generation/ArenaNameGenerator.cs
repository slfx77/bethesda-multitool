using System.Text;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The name generator's tables in the executable (v1.07 DGROUP:3978, read by 1194:080B).
/// </summary>
/// <param name="FileName">The syllable file the generator opens, <c>namechnk.dat</c> (<see cref="ArenaNameChunks" />).</param>
/// <param name="RaceListCounts">
///     Lists per race for races 0-7 (v1.07 DGROUP:3985): race r's lists start after the counts of races 0..r-1.
/// </param>
/// <param name="NordSuffix">The suffix race 2 appends to the whole name, <c>sen</c> (v1.07 DGROUP:398D).</param>
internal sealed record ArenaNameGeneratorTables(string FileName, IReadOnlyList<byte> RaceListCounts, string NordSuffix);

/// <summary>
///     Arena's person-name generator (ACD.EXE v1.07 1194:080B; the same instructions in A.EXE v1.06 and the v1.04 floppy
///     A.EXE), read off the executable by TestOutput/arena-building-names-re-20261012 (SPEC 2.4) and confirmed by
///     TestOutput/arena-building-names-re-verify-20261012 (the game's routine and the verifier's reference agreed on
///     12,384 of 12,384 calls).
///     <para>
///         Each call starts its own <see cref="ArenaRandom" /> at the seed and appends strings with no separator except the
///         explicit space; "pick" appends <c>list[r % COUNT]</c> (one draw), "skip" moves past a list with no draw. The
///         routine saves the game's generator state at 1194:080B and restores it at 1194:08D8, so naming never disturbs
///         generation: this class never touches a generation <see cref="ArenaRandom" />.
///     </para>
///     <list type="bullet">
///         <item>
///             Races 0-7 start at the sum of the earlier races' list counts (<see cref="ArenaNameGeneratorTables.RaceListCounts" />).
///             Race 1 (1194:096D) picks three lists, draws <c>r % 100</c>, and above 75 skips the fourth and picks none
///             of the rest, else picks one; a female name picks one more. One word.
///         </item>
///         <item>
///             Every other race 0-7 (1194:0940): a male name picks lists 0 and 1 and skips 2 and 3, a female one skips 0
///             and 1 and picks 2 and 3; then a space and lists 4 and 5; race 2 appends
///             <see cref="ArenaNameGeneratorTables.NordSuffix" />.
///         </item>
///         <item>
///             Races 8-16 (1194:086E, 1194:09A3) skip <see cref="FirstImperialList" /> lists, pick one, draw
///             <c>r % 100</c>, and above 75 skip one and pick one, else pick two. The female flag is ignored. One word.
///         </item>
///     </list>
///     A building name passes the PROVINCE index as the race (DGROUP:0A46; 8 for the Imperial City) and is always male.
///     Races 17 and up (1194:0882 and on) are refused: no building name reaches them and their lists are not measured.
/// </summary>
internal sealed class ArenaNameGenerator
{
    /// <summary>
    ///     Where races 8-16 start: the lists 1194:0873 skips (<c>mov cx, 0x2f</c>), also the sum of the race list counts.
    /// </summary>
    public const int FirstImperialList = 0x2F;

    /// <summary>The first race of the Imperial family (1194:082E <c>cmp bx, 7</c>; <c>jg</c>).</summary>
    public const int FirstImperialRace = 8;

    /// <summary>The last race of the Imperial family (1194:086E <c>cmp bx, 0x10</c>; <c>jg</c>).</summary>
    public const int LastImperialRace = 16;

    /// <summary>The race whose names are one word of up to five lists (1194:084D <c>cmp ax, 1</c>; 1194:096D).</summary>
    public const int OneWordRace = 1;

    /// <summary>The race whose names take the suffix (1194:0857 <c>cmp ax, 2</c>; 1194:085F <c>mov si, 0x398d</c>).</summary>
    public const int SuffixRace = 2;

    /// <summary>The range of the draw that chooses the name's length (1194:097B and 1194:09A8 <c>mov bx, 0x64</c>).</summary>
    public const int LengthDraw = 100;

    /// <summary>A length draw above this skips a list (1194:0983 and 1194:09B3 <c>cmp ax, 0x4b</c>; <c>jg</c>).</summary>
    public const int SkipAbove = 75;

    private readonly IReadOnlyList<IReadOnlyList<string>> _lists;
    private readonly int[] _cursors;

    /// <summary>Creates a generator over a parsed syllable file and the executable's tables.</summary>
    /// <exception cref="ArgumentException">The tables do not hold one list count per race 0-7.</exception>
    /// <exception cref="InvalidDataException">The file holds fewer lists than the races 0-16 read.</exception>
    public ArenaNameGenerator(ArenaNameChunks chunks, ArenaNameGeneratorTables tables)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.RaceListCounts.Count != FirstImperialRace)
        {
            throw new ArgumentException($"The tables hold {tables.RaceListCounts.Count} race list counts, not {FirstImperialRace}.",
                nameof(tables));
        }

        _lists = chunks.Lists;
        Tables = tables;
        _cursors = new int[FirstImperialRace];
        var cursor = 0;
        var reach = FirstImperialList + 3;
        for (var race = 0; race < _cursors.Length; race++)
        {
            _cursors[race] = cursor;
            reach = Math.Max(reach, cursor + ListsRead(race));
            cursor += tables.RaceListCounts[race];
        }

        if (reach > _lists.Count)
        {
            throw new InvalidDataException(
                $"{chunks.Name} holds {_lists.Count} lists; the name generator reads up to list {reach - 1}.");
        }
    }

    /// <summary>The executable's tables.</summary>
    public ArenaNameGeneratorTables Tables { get; }

    /// <summary>
    ///     The lists race <paramref name="race" />'s branch reads from its first list (races 0-7): five for race 1
    ///     (three, the skipped or picked fourth, and the female fifth), six for every other.
    /// </summary>
    public static int ListsRead(int race)
    {
        return race == OneWordRace ? 5 : 6;
    }

    /// <summary>1194:080B: a name for a race, sex and seed.</summary>
    /// <param name="race">The race, 0-16 (a building passes its province, 8 for the Imperial City).</param>
    /// <param name="female">The female flag (AH); building names pass false. Races 8-16 ignore it.</param>
    /// <param name="seed">The seed (EBX), the generator's starting state.</param>
    /// <exception cref="ArgumentOutOfRangeException">The race is negative or above 16.</exception>
    public string Generate(int race, bool female, uint seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(race);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(race, LastImperialRace);
        var random = new ArenaRandom(seed);
        var name = new StringBuilder();
        if (race >= FirstImperialRace)
        {
            Pick(name, random, FirstImperialList);
            if (random.NextInRange(0, LengthDraw) > SkipAbove)
            {
                Pick(name, random, FirstImperialList + 2);
            }
            else
            {
                Pick(name, random, FirstImperialList + 1);
                Pick(name, random, FirstImperialList + 2);
            }

            return name.ToString();
        }

        var cursor = _cursors[race];
        if (race == OneWordRace)
        {
            Pick(name, random, cursor);
            Pick(name, random, cursor + 1);
            Pick(name, random, cursor + 2);
            var next = cursor + 3;
            var extra = 1;
            if (random.NextInRange(0, LengthDraw) > SkipAbove)
            {
                next++;
                extra = 0;
            }

            if (female)
            {
                extra++;
            }

            for (var i = 0; i < extra; i++)
            {
                Pick(name, random, next + i);
            }

            return name.ToString();
        }

        var first = female ? cursor + 2 : cursor;
        Pick(name, random, first);
        Pick(name, random, first + 1);
        name.Append(' ');
        Pick(name, random, cursor + 4);
        Pick(name, random, cursor + 5);
        if (race == SuffixRace)
        {
            name.Append(Tables.NordSuffix);
        }

        return name.ToString();
    }

    /// <summary>1194:0901: appends string <c>r % COUNT</c> of a list.</summary>
    private void Pick(StringBuilder name, ArenaRandom random, int list)
    {
        var strings = _lists[list];
        name.Append(strings[random.NextInRange(0, strings.Count)]);
    }
}
