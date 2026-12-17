using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     What a TEMPLATE.DAT % code stands for, matched as ACD.EXE v1.07 matches it. Its template expander (image
///     paragraph 0x2DA2, offset 0x000A; Ghidra 3DA2:000A) finds each '%', matches the letters after it in a table of 26
///     lists, one per first letter (image paragraph 0x3276, letter table at offset 0x7686), calls the routine the
///     matched entry names, puts the routine's text in place of the code and scans again from where the code began, so
///     codes in that text are expanded too. The matcher (2DA2:00EC to 2DA2:0178):
///     <list type="bullet">
///         <item>
///             An entry is four bytes: a second letter, a third letter (0 for a code of two letters) and the routine's
///             offset. A list's first entry is its letter alone; its last (second and third letter 0xFF) takes any
///             second letter no entry names.
///         </item>
///         <item>A character after the first letter counts as a letter only from 'a' to 'y'.</item>
///         <item>
///             With no second letter, the code is its letter alone: "%g2" is %g, and its routine reads the digit.
///         </item>
///         <item>
///             With no third letter, the first entry whose second letter matches is taken, whatever its third:
///             "%ta" is the entry "tan" (so "%ta gold pieces" names the quest's dungeon). With a third letter, the
///             entry must match it too, or the search goes on; a fourth letter is never read.
///         </item>
///         <item>The last entry takes every following letter from 'a' to 'z'.</item>
///     </list>
///     The routine 2DA2:103C (a letter alone that is no code, and every last entry) writes no text and ends the
///     replaced span one character early: a letter alone loses only its '%' ("%s" shows "s"), an unknown run of
///     letters loses its '%' and all its letters. The labels name what each routine reads (every routine was read:
///     AR-TEMPLATE-CODES/read/CODES-draft.md). The repair talk (#1419 to #1421, #1424 to #1426) never reaches the
///     expander: the game fills its codes as printf fields (2194:C8FB to 2194:C9A2; 2194:CAA7 and 2194:CCFD), see
///     <see cref="MeaningKey" />.
///     A.EXE v1.06 holds the same lists in a segment 0x20 paragraphs lower, every routine at an offset 4 lower. The
///     v1.04 floppy's A.EXE holds them at 3180:767B, and four of its routines differ (AR-FLOPPY-CODES): %amn seeds
///     its picks without the clock, %du and %ti clear only DX before their 32-bit divide, %tl's kind 6 is always
///     "Crypt" (v1.04 has no "the Palace"), and %de gives the same day. Every label holds for both.
/// </summary>
internal static class ArenaTemplateCodes
{
    /// <summary>The image paragraph of the lists' segment in the unpacked ACD.EXE v1.07 (A.EXE v1.06 0x3256).</summary>
    internal const int ListSegment = 0x3276;

    /// <summary>The letter table's offset in that segment: 26 words, each the offset of a letter's list.</summary>
    internal const int LetterTableOffset = 0x7686;

    /// <summary>The routine that writes no text (2DA2:103C).</summary>
    internal const ushort NoTextRoutine = 0x103C;

    private const ushort CityRoutine = 0x02F1;
    private const ushort PronounRoutine = 0x06DA;
    private const char EndLetter = '~';
    private const string KeyPrefix = "Arena_Code_";

    // One string per first letter, 'a' to 'z', the entries in stored order: the second and third letter ('.' for the
    // byte 0, '~' for 0xFF) and the routine's offset in hexadecimal. ArenaTemplateCodesRetailTests compares every entry
    // with ACD.EXE's own bytes.
    private static readonly string[] StoredLists =
    [
        "..0179 dj01F0 dn0184 dv01E7 mn01F9 n.02B3 t.0290 rt025E pr02D7 rc0277 ~~103C",
        "..103C a.02E5 ~~103C",
        "..103C cs03F2 ll03D1 n.02F1 p.03DF t.03C3 ~~103C",
        "..103C a.0400 e.0446 es0466 i.046F it04A9 oc04E4 s.0513 u.058A nl04C5 ~~103C",
        "..103C f.05A7 n.05DC ~~103C",
        "..103C q.06A1 n.066E ~~103C",
        "..06DA ~~103C",
        "..103C c.070D od071E ~~103C",
        "..103C ~~103C",
        "..103C ok075F ~~103C",
        "..103C ~~103C",
        "..103C p.0778 ~~103C",
        "..103C i.0786 n.079F pr07B9 qt07C7 t.07E2 ~~103C",
        "..07F1 ap0840 c.0866 cl088D e.08A4 h.08D1 hd08EE r.08A4 t.094F ~~103C",
        "..0A72 ap0A8E c.0AB2 mq0AC8 pp0AF3 th0B2B ~~103C",
        "..103C cn0B99 cf0B7D re0BA6 ~~103C",
        "..103C c.0C0C t.07C7 f.0BAF mn0C20 ~~103C",
        "..0C50 a.0C72 cn0CC7 f.0C80 pn0CDA ~~103C",
        "..103C n.0D2A t.0CED uf0D21 ~~103C",
        "..0D47 an0D68 c.0D7A em0D8C g.0E9E i.058A l.0EB4 q.0FF7 t.1029 ~~103C",
        "..103C ~~103C",
        "..103C ~~103C",
        "..103C ~~103C",
        "..103C ~~103C",
        "..103C ~~103C",
        "..103C ~~103C"
    ];

    private static readonly ArenaTemplateCodeEntry[][] Lists = [.. StoredLists.Select(Parse)];

    // The labels a code's digit, the repair talk or an unreadable code chooses instead of a routine's.
    private static readonly string[] MoreLabels =
    [
        "NearestCity", "PronounObject", "PronounPossessive", "RepairItem", "RepairDaysLeft", "RepairHoursLeft",
        "RepairCost", "RepairDays", "Unknown"
    ];

    // Each routine's label, by the name its resource key ends with.
    private static readonly Dictionary<ushort, string> Labels = new()
    {
        [0x0179] = "QuestReward",
        [0x0184] = "ArtifactDungeon",
        [0x01E7] = "Adverb",
        [0x01F0] = "Adjective",
        [0x01F9] = "ArtifactMapDungeon",
        [0x025E] = "Artifact",
        [0x0277] = "VanishingArtifact",
        [0x0290] = "QuestDungeonKind",
        [0x02B3] = "Informant",
        [0x02D7] = "ArtifactProvince",
        [0x02E5] = "Bonus",
        [CityRoutine] = "City",
        [0x03C3] = "PlaceKind",
        [0x03D1] = "StageDungeon",
        [0x03DF] = "StageProvince",
        [0x03F2] = "StageCity",
        [0x0400] = "Deadline",
        [0x0446] = "EventDay",
        [0x0466] = "Noun",
        [0x046F] = "Direction",
        [0x04A9] = "InformantDays",
        [0x04C5] = "WantedFirstName",
        [0x04E4] = "Doing",
        [0x0513] = "GiverDescription",
        [0x058A] = "QuestDays",
        [0x05A7] = "OwnerFirstName",
        [0x05DC] = "Store",
        [0x066E] = "SpeakerFirstName",
        [0x06A1] = "GiverFirstName",
        [PronounRoutine] = "Pronoun",
        [0x070D] = "HomeCity",
        [0x071E] = "HolidayDoing",
        [0x075F] = "Joke",
        [0x0778] = "Province",
        [0x0786] = "QuestItem",
        [0x079F] = "Monster",
        [0x07B9] = "ArtifactMapProvince",
        [0x07C7] = "Job",
        [0x07E2] = "MonsterKind",
        [0x07F1] = "Speaker",
        [0x0840] = "InformantPrice",
        [0x0866] = "Wanted",
        [0x088D] = "SpeakerClass",
        [0x08A4] = "Relative",
        [0x08D1] = "Holiday",
        [0x08EE] = "HolidayDate",
        [0x094F] = "Tavern",
        [0x0A72] = "OpposingFaction",
        [0x0A8E] = "InformantPrice",
        [0x0AB2] = "Occupation",
        [0x0AC8] = "TavernJobItem",
        [0x0AF3] = "Opponent",
        [0x0B2B] = "Oath",
        [0x0B7D] = "PlayerFirstName",
        [0x0B99] = "Player",
        [0x0BA6] = "GiverPrefix",
        [0x0BAF] = "Noble",
        [0x0C0C] = "GiverCity",
        [0x0C20] = "NearbyCreature",
        [0x0C50] = "Relation",
        [0x0C72] = "PlayerRace",
        [0x0C80] = "RulerFirstName",
        [0x0CC7] = "RandomCityState",
        [0x0CDA] = "RandomProvince",
        [0x0CED] = "WarOrPeace",
        [0x0D21] = "Epithet",
        [0x0D2A] = "Snake",
        [0x0D47] = "RulerTitle",
        [0x0D68] = "QuestDungeon",
        [0x0D7A] = "TargetCity",
        [0x0D8C] = "Temple",
        [0x0E9E] = "TargetFaction",
        [0x0EB4] = "JobPlace",
        [0x0FF7] = "GiverTitle",
        [0x1029] = "WantedClass",
        [NoTextRoutine] = "NoText"
    };

    /// <summary>The stored entries of the list of <paramref name="letter" /> ('a' to 'z'), in stored order.</summary>
    /// <param name="letter">The code's first letter.</param>
    /// <returns>The entries.</returns>
    internal static IReadOnlyList<ArenaTemplateCodeEntry> StoredList(char letter)
    {
        if (letter is < 'a' or > 'z')
        {
            throw new ArgumentOutOfRangeException(nameof(letter), letter, "A list is named by a letter from a to z.");
        }

        return Lists[letter - 'a'];
    }

    /// <summary>The routine every stored entry names, each once.</summary>
    internal static IReadOnlyCollection<ushort> Routines => Labels.Keys;

    /// <summary>
    ///     The code that starts at the first letter of <paramref name="text" /> (the character after a '%'), matched as
    ///     the expander matches it.
    /// </summary>
    /// <param name="text">The text after the '%'; its first character must be a letter from 'a' to 'z'.</param>
    /// <returns>
    ///     The routine and how many characters after the '%' the expander replaces with the routine's text (for
    ///     <see cref="NoTextRoutine" /> one fewer than it matched).
    /// </returns>
    internal static ArenaTemplateCodeMatch Match(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || text[0] is < 'a' or > 'z')
        {
            throw new ArgumentException("A code starts with a letter from a to z.", nameof(text));
        }

        var entries = Lists[text[0] - 'a'];
        var next = 0;
        while (true)
        {
            if (!IsFollowingLetter(At(text, 1)))
            {
                return Replaced(entries[0].Routine, 1);
            }

            while (true)
            {
                var entry = entries[next];
                if (entry.Second == EndLetter)
                {
                    var end = 1;
                    while (At(text, end) is >= 'a' and <= 'z')
                    {
                        end++;
                    }

                    return Replaced(entry.Routine, end + 1);
                }

                if (entry.Second != At(text, 1))
                {
                    next++;
                    continue;
                }

                var third = At(text, 2);
                if (!IsFollowingLetter(third))
                {
                    return Replaced(entry.Routine, 2);
                }

                if (entry.Third == third)
                {
                    return Replaced(entry.Routine, 3);
                }

                next++;
                break;
            }
        }
    }

    /// <summary>
    ///     The resource key of what <paramref name="code" /> stands for ("Unknown" for a code the expander cannot read:
    ///     its first letter is not 'a' to 'z'). In the repair talk the game fills the codes itself: #1419 to #1421 as
    ///     printf fields (%s the item's name; %u the days left in #1420, the hours in #1421), #1424 to #1426 after
    ///     turning %a into the cost, %t into the days and %i into the item's name. Everywhere else the expander reads
    ///     the code: %cn followed by 2 is the nearest place of the same kind, %g followed by 2 or 3 the object or
    ///     possessive pronoun (the routines read the digit).
    /// </summary>
    /// <param name="code">The code as stored, '%' first ("%cn2").</param>
    /// <param name="entryKey">The TEMPLATE.DAT entry the code is in (1424 for #1424), or null.</param>
    /// <returns>The key.</returns>
    internal static string MeaningKey(string code, int? entryKey)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (code.Length < 2 || code[0] != '%' || code[1] is < 'a' or > 'z')
        {
            return KeyPrefix + "Unknown";
        }

        if (entryKey is { } key && RepairLabel(code, key) is { } repair)
        {
            return KeyPrefix + repair;
        }

        var match = Match(code.AsSpan(1));
        var digit = At(code, 1 + match.Replaced);
        var label = match.Routine switch
        {
            CityRoutine when digit == '2' => "NearestCity",
            PronounRoutine when digit == '2' => "PronounObject",
            PronounRoutine when digit == '3' => "PronounPossessive",
            _ => Labels[match.Routine]
        };
        return KeyPrefix + label;
    }

    /// <summary>The resource key of each label <see cref="MeaningKey" /> can return.</summary>
    internal static IEnumerable<string> MeaningKeys() =>
        Labels.Values.Concat(MoreLabels).Distinct(StringComparer.Ordinal).Select(label => KeyPrefix + label);

    private static string? RepairLabel(string code, int key) => key switch
    {
        1419 or 1420 or 1421 when code == "%s" => "RepairItem",
        1420 when code == "%u" => "RepairDaysLeft",
        1421 when code == "%u" => "RepairHoursLeft",
        >= 1424 and <= 1426 => code[1] switch
        {
            'a' => "RepairCost",
            't' => "RepairDays",
            'i' => "RepairItem",
            _ => null
        },
        _ => null
    };

    private static ArenaTemplateCodeMatch Replaced(ushort routine, int matched) =>
        new(routine, routine == NoTextRoutine ? matched - 1 : matched);

    private static bool IsFollowingLetter(char c) => c is >= 'a' and < 'z';

    private static char At(ReadOnlySpan<char> text, int index) => index < text.Length ? text[index] : '\0';

    private static ArenaTemplateCodeEntry[] Parse(string list) =>
    [
        .. list.Split(' ').Select(entry => new ArenaTemplateCodeEntry(entry[0], entry[1],
            ushort.Parse(entry.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)))
    ];
}

/// <summary>
///     One stored entry of a list of <see cref="ArenaTemplateCodes" />: the second and third letter ('.' for the byte
///     0, '~' for 0xFF) and the routine's offset in the expander's segment.
/// </summary>
/// <param name="Second">The second letter.</param>
/// <param name="Third">The third letter.</param>
/// <param name="Routine">The routine's offset.</param>
internal readonly record struct ArenaTemplateCodeEntry(char Second, char Third, ushort Routine)
{
    /// <summary>The byte the program stores for <paramref name="letter" />.</summary>
    /// <param name="letter">A letter, '.' or '~'.</param>
    /// <returns>The byte.</returns>
    internal static byte Stored(char letter) => letter switch
    {
        '.' => 0,
        '~' => 0xFF,
        _ => (byte)letter
    };
}

/// <summary>A code as the expander matches it.</summary>
/// <param name="Routine">The routine's offset in the expander's segment.</param>
/// <param name="Replaced">How many characters after the '%' the expander replaces with the routine's text.</param>
internal readonly record struct ArenaTemplateCodeMatch(ushort Routine, int Replaced);
