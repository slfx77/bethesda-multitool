using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The rule table of the Oblivion PSP item, rule and icon records in code (docs/formats/reference/oblivion-psp.md,
///     "Oblivion PSP: items, rules and icons", the rule table): which program each rule was read in and by how many
///     readers, the id each is printed under, its quote, and the program names the item lines compare stored hashes with.
/// </summary>
/// <remarks>
///     Exactly two marks: <see cref="BothReaders" /> and <see cref="OneReader" />. A rule is used only for a program that
///     has a row here (<see cref="MarkOf" />); every other build says <see cref="NotReadForBuild" />. A row with a part names
///     the part of the rule its mark covers in that program.
/// </remarks>
internal static class OblivionPspItemRules
{
    /// <summary>The mark of a rule or part both program readers read.</summary>
    public const string BothReaders = "read by both readers";

    /// <summary>The mark of a rule or part one program reader read and no second reader has checked.</summary>
    public const string OneReader = "read by one reader";

    /// <summary>The words for a use that was not read in the record's build.</summary>
    public const string NotReadForBuild = "not read for this build";

    /// <summary>The words for a use that was read in the record's build, for another item layout.</summary>
    public const string NotReadForLayout = "not read for this layout";

    /// <summary>The build label of the 2006-11-21 program.</summary>
    public const string November21Label = "2006-11-21";

    /// <summary>The build label of the 2007-1-31 program.</summary>
    public const string January31Label = "2007-1-31";

    /// <summary>The build label of the 2007-4-27 program.</summary>
    public const string April27Label = "2007-4-27";

    /// <summary>The program names whose fold the item lines compare a stored hash with.</summary>
    private static readonly string[] ProgramNames =
    [
        "WEAPONS", "APPAREL", "INGREDIENTS", "POTIONS", "BOOKS", "KEYS", "STONES", "MISC", "ALTERATION",
        "CONJURATION", "DESTRUCTION", "ILLUSION", "MYSTICISM", "RESTORATION", "AMMO", "SHIELD", "ARMOUR",
        "TARGETMAGIC", "TOUCHMAGIC", "SELFMAGIC", "ONE_HANDED_BLADE", "TWO_HANDED_BLADE", "ONE_HANDED_BLUNT",
        "TWO_HANDED_BLUNT", "NO_WEAPON", "BOW_HANDED_WEAPON", "TORCH", "GOLDCOIN"
    ];

    private static readonly Dictionary<string, uint> Hashes = BuildHashes();

    private static readonly HashSet<string> April27RankedActions = new(StringComparer.Ordinal)
    {
        "UNARMED_HIT",
        "STLTH_UNARMED_HIT",
        "BLADE_HIT",
        "STLTH_BLADE_HIT",
        "BLUNT_HIT",
        "STLTH_BLUNT_HIT",
        "BLOCKING_DMGD",
        "MARKSMAN_HIT"
    };

    private static readonly HashSet<string> November21RankedActions = new(StringComparer.Ordinal)
    {
        "UNARMED_HIT",
        "STLTH_UNARMED_HIT",
        "BLADE_HIT",
        "STLTH_BLADE_HIT",
        "BLUNT_HIT",
        "STLTH_BLUNT_HIT"
    };

    private static readonly HashSet<string> NoRankedActions = new(StringComparer.Ordinal);

    private static readonly OblivionPspItemProgram[] AllThree =
        [OblivionPspItemProgram.November21, OblivionPspItemProgram.January31, OblivionPspItemProgram.April27];

    private static readonly OblivionPspItemProgram[] OnlyNovember21 = [OblivionPspItemProgram.November21];
    private static readonly OblivionPspItemProgram[] OnlyJanuary31 = [OblivionPspItemProgram.January31];
    private static readonly OblivionPspItemProgram[] OnlyApril27 = [OblivionPspItemProgram.April27];

    private static readonly OblivionPspItemProgram[] November21AndApril27 =
        [OblivionPspItemProgram.November21, OblivionPspItemProgram.April27];

    private static readonly OblivionPspItemProgram[] JanuaryAndApril =
        [OblivionPspItemProgram.January31, OblivionPspItemProgram.April27];

    /// <summary>
    ///     The marks, one row per rule, programs and part (null for the whole rule), in the order a quote prints them: the
    ///     cells of the rule table.
    /// </summary>
    private static readonly MarkRow[] Marks =
    [
        new(OblivionPspItemRule.ShownName, AllThree, null, BothReaders),
        new(OblivionPspItemRule.Placeholders, AllThree, null, BothReaders),
        new(OblivionPspItemRule.Description, OnlyApril27, null, OneReader),
        new(OblivionPspItemRule.Numbers, OnlyJanuary31, null, BothReaders),
        new(OblivionPspItemRule.Numbers, November21AndApril27,
            "in the 2006-11-21 and 2007-4-27 programs, the level test", BothReaders),
        new(OblivionPspItemRule.Shield, OnlyJanuary31, null, BothReaders),
        new(OblivionPspItemRule.HashOnly, OnlyJanuary31, null, BothReaders),
        new(OblivionPspItemRule.HashOnly, OnlyApril27,
            "in the 2007-4-27 program, the hash compare and the order of the use tests up to ARMOUR", BothReaders),
        new(OblivionPspItemRule.Tabs, OnlyJanuary31, null, BothReaders),
        new(OblivionPspItemRule.Tabs, OnlyJanuary31,
            "in the 2007-1-31 program, that every spell list compares the category only, and the coin rule", OneReader),
        new(OblivionPspItemRule.Tabs, OnlyApril27, null, BothReaders),
        new(OblivionPspItemRule.Tabs, OnlyApril27,
            "in the 2007-4-27 program, that the menu's own data sets the GOLDCOIN flag", OneReader),
        new(OblivionPspItemRule.Strike, OnlyJanuary31,
            "in the 2007-1-31 program, the strike and the bow hit's rule text 3", BothReaders),
        new(OblivionPspItemRule.Strike, OnlyJanuary31, "in the 2007-1-31 program, the bow hit's MARKSMAN_HIT rule",
            OneReader),
        new(OblivionPspItemRule.Strike, OnlyApril27, null, BothReaders),
        new(OblivionPspItemRule.Strike, OnlyNovember21, "in the 2006-11-21 program, the strike without the bow hit",
            BothReaders),
        new(OblivionPspItemRule.Strike, OnlyNovember21, "in the 2006-11-21 program, the stealth test of the striker",
            OneReader),
        new(OblivionPspItemRule.RuleTexts, OnlyJanuary31, null, BothReaders),
        new(OblivionPspItemRule.RuleTexts, OnlyNovember21, "in the 2006-11-21 program, the slots", BothReaders),
        new(OblivionPspItemRule.RuleTexts, OnlyApril27,
            "in the 2007-4-27 program, the slots, rule text 3 on use and the RM_ test", BothReaders),
        new(OblivionPspItemRule.RuleTexts, OnlyApril27, "in the 2007-4-27 program, the test of a missing or short text",
            OneReader),
        new(OblivionPspItemRule.Ranks, OnlyJanuary31, null, BothReaders),
        new(OblivionPspItemRule.Ranks, OnlyApril27, "in the 2007-4-27 program, for the strike and the bow hit",
            BothReaders),
        new(OblivionPspItemRule.Ranks, OnlyApril27, "in the 2007-4-27 program, for the block", OneReader),
        new(OblivionPspItemRule.Ranks20061121, OnlyNovember21, null, BothReaders),
        new(OblivionPspItemRule.Lookup, OnlyJanuary31, null, BothReaders),
        new(OblivionPspItemRule.Icons, OnlyJanuary31, null, BothReaders),
        new(OblivionPspItemRule.Icons, OnlyApril27, null, BothReaders),
        new(OblivionPspItemRule.Icons, JanuaryAndApril,
            "in the 2007-1-31 and 2007-4-27 programs, the read at address 0 and the cut at the last '.'", OneReader),
        new(OblivionPspItemRule.Icons20061121, OnlyNovember21, null, OneReader),
        new(OblivionPspItemRule.Census, AllThree, null, BothReaders)
    ];

    /// <summary>The program a build label names: 2006-11-21, 2007-1-31 or 2007-4-27; every other label and null give None.</summary>
    /// <param name="buildLabel">The build the pack's directory names, or null.</param>
    /// <returns>The program.</returns>
    public static OblivionPspItemProgram ProgramOf(string? buildLabel)
    {
        return buildLabel switch
        {
            November21Label => OblivionPspItemProgram.November21,
            January31Label => OblivionPspItemProgram.January31,
            April27Label => OblivionPspItemProgram.April27,
            _ => OblivionPspItemProgram.None
        };
    }

    /// <summary>The item layout a program's offsets belong to: R176 for 2006-11-21, R212 for 2007-1-31 and 2007-4-27.</summary>
    /// <param name="program">The program.</param>
    /// <returns>The family, or null for None.</returns>
    public static OblivionPspItemFamily? FamilyOf(OblivionPspItemProgram program)
    {
        return program switch
        {
            OblivionPspItemProgram.November21 => OblivionPspItemFamily.R176,
            OblivionPspItemProgram.January31 or OblivionPspItemProgram.April27 => OblivionPspItemFamily.R212,
            _ => null
        };
    }

    /// <summary>The build label of a program.</summary>
    /// <param name="program">A program other than None.</param>
    /// <returns>The label.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The program is None.</exception>
    public static string LabelOf(OblivionPspItemProgram program)
    {
        return program switch
        {
            OblivionPspItemProgram.November21 => November21Label,
            OblivionPspItemProgram.January31 => January31Label,
            OblivionPspItemProgram.April27 => April27Label,
            _ => throw new ArgumentOutOfRangeException(nameof(program), program, "No program was read.")
        };
    }

    /// <summary>
    ///     The mark of a rule for a program: the first row of the rule table that holds both, or null when the rule was not
    ///     read in that program.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="program">The program.</param>
    /// <returns><see cref="BothReaders" />, <see cref="OneReader" /> or null.</returns>
    public static string? MarkOf(OblivionPspItemRule rule, OblivionPspItemProgram program)
    {
        foreach (var row in Marks)
        {
            if (row.Rule == rule && Array.IndexOf(row.Programs, program) >= 0)
            {
                return row.Mark;
            }
        }

        return null;
    }

    /// <summary>The id a sentence cites a rule by.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The id.</returns>
    public static string Id(OblivionPspItemRule rule)
    {
        return rule switch
        {
            OblivionPspItemRule.ShownName => "item rule 1",
            OblivionPspItemRule.Placeholders => "item rule 2",
            OblivionPspItemRule.Description => "item rule 3",
            OblivionPspItemRule.Numbers => "item rule 4",
            OblivionPspItemRule.Shield => "item rule 5",
            OblivionPspItemRule.HashOnly => "item rule 6",
            OblivionPspItemRule.Tabs => "the tab rule",
            OblivionPspItemRule.Strike => "the strike rule",
            OblivionPspItemRule.RuleTexts => "item rule 7",
            OblivionPspItemRule.Ranks => "item rule 8",
            OblivionPspItemRule.Ranks20061121 => "the 2006-11-21 rank rule",
            OblivionPspItemRule.Lookup => "item rule 9",
            OblivionPspItemRule.Icons => "item rule 11",
            OblivionPspItemRule.Icons20061121 => "the 2006-11-21 icon rule",
            OblivionPspItemRule.Census => "item rule 12",
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "Unknown item rule.")
        };
    }

    /// <summary>
    ///     A rule's full quote: its id, the parenthesis built from every row of the rule table for it (the whole-rule rows
    ///     grouped by mark, then each part with its mark), a colon and the rule.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The quote.</returns>
    public static string Quote(OblivionPspItemRule rule)
    {
        var rows = Marks.Where(row => row.Rule == rule).ToArray();
        var pieces = new List<string>();
        foreach (var mark in rows.Where(static row => row.Part is null).Select(static row => row.Mark).Distinct())
        {
            var programs = rows
                .Where(row => row.Part is null && string.Equals(row.Mark, mark, StringComparison.Ordinal))
                .SelectMany(static row => row.Programs)
                .Select(LabelOf)
                .ToArray();
            pieces.Add(mark + " in the " + JoinLabels(programs) + (programs.Length == 1 ? " program" : " programs"));
        }

        foreach (var row in rows.Where(static row => row.Part is not null))
        {
            pieces.Add(row.Part + ": " + row.Mark);
        }

        return Id(rule) + " (" + string.Join("; ", pieces) + "): " + Text(rule);
    }

    /// <summary>
    ///     The fold of a program name (h x 33 + byte from 0, the low 31 bits; the names are ASCII, so the signed and the
    ///     unsigned fold agree), the value a stored class, category or name hash is compared with.
    /// </summary>
    /// <param name="programName">One of the program names the item lines use.</param>
    /// <returns>The fold.</returns>
    /// <exception cref="ArgumentException">The name is not one of them.</exception>
    public static uint HashOf(string programName)
    {
        ArgumentNullException.ThrowIfNull(programName);
        return Hashes.TryGetValue(programName, out var hash)
            ? hash
            : throw new ArgumentException("No item line compares with the name '" + programName + "'.",
                nameof(programName));
    }

    /// <summary>
    ///     The actions whose rank a program was read for: null for 2007-1-31 (every action), the eight of the strike, the bow
    ///     hit and the block for 2007-4-27, the six of the strike for 2006-11-21, none for None.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <returns>The actions, or null for all.</returns>
    public static IReadOnlySet<string>? RankedActionsRead(OblivionPspItemProgram program)
    {
        return program switch
        {
            OblivionPspItemProgram.January31 => null,
            OblivionPspItemProgram.April27 => April27RankedActions,
            OblivionPspItemProgram.November21 => November21RankedActions,
            _ => NoRankedActions
        };
    }

    private static string JoinLabels(string[] labels)
    {
        return labels.Length switch
        {
            1 => labels[0],
            2 => labels[0] + " and " + labels[1],
            _ => string.Join(", ", labels[..^1]) + " and " + labels[^1]
        };
    }

    /// <summary>The text of a rule after its parenthesis (docs/formats/reference/oblivion-psp.md, the rule table).</summary>
    private static string Text(OblivionPspItemRule rule)
    {
        return rule switch
        {
            OblivionPspItemRule.ShownName =>
                "The shown name is the string-table text under the key of the asset string as stored: each byte, as a signed number, is added to the running value times 33; the low 31 bits are kept; case is kept.",
            OblivionPspItemRule.Placeholders =>
                "No text under the key: the game shows its placeholder NO STRING (all three programs); a missing asset string: NULL STRING, an empty one: ZERO STRING (2007-1-31, 2007-4-27). The 2006-11-21 program has no test for a missing or empty asset string.",
            OblivionPspItemRule.Description =>
                "2007-4-27: the program reads journaldata.xml into entries that hold the hashed ITEMNAME, the hashed ITEMDESC and the ICONTEX; the entry, 0x6C bytes, holds the three at +0, +0x24 and +0x48; STYLE and TYPE are not among the three. Its description handler takes an entry whose name hash equals the hash it is given, and shows the text under that entry's description key, or NO STRING when no text has the key. That the hash it is given is an item's name hash is inferred from the 2007-1-31 description handler of the same shape, which is given the item; what opens the handler, which entry it takes when two have one name hash, what it does with an empty description name, how the program hashes these names and what it does with ICONTEX, STYLE and TYPE are not read.",
            OblivionPspItemRule.Numbers =>
                "2007-1-31: the five numbers are unsigned 16-bit: weight, price (a shop scales it by its trade factor), damage, armor rating, level needed; an armor of weight 126 or more runs RM_UR_HEAVY_ARMOUR_TAKE_DMG when its wearer takes damage, a lighter one RM_UR_LIGHT_ARMOUR_TAKE_DMG. All three programs: an item is used from the inventory only at a player level of at least the fifth number, read as unsigned.",
            OblivionPspItemRule.Shield =>
                "With a shield held, the armor rating used for the shield when its wearer takes damage is the worn armor's; the shield's own rating is not read there.",
            OblivionPspItemRule.HashOnly =>
                "Class and category are compared by their stored hash only. Using an item from the inventory takes the first that holds: POTIONS or INGREDIENTS (consume one, run rule text 3); class AMMO (ammo slot); category WEAPONS (weapon slot); class MISC named TORCH (weapon slot); APPAREL with SHIELD (shield slot) or ARMOUR (armor slot); 2007-1-31 only: TARGETMAGIC, TOUCHMAGIC, SELFMAGIC (the spell slot's setter, which tests SELFMAGIC or TARGETMAGIC), else nothing; a shield only beside a one-handed weapon; a two-handed or bow weapon empties the shield slot; a cast runs the CAST rule of the spell's category (CONJOURATION_CAST as the data spells it). 2007-4-27: the order of the tests and rule text 3 on use, not what each other test does.",
            OblivionPspItemRule.Tabs =>
                "The inventory lists an item in a group when its category's stored hash equals one of the group's names: WEAPONS; APPAREL; INGREDIENTS and POTIONS; BOOKS, KEYS, STONES and MISC; the six schools form the spells group; any other category is never listed. 2007-1-31: every spell list compares the category only. 2007-4-27: an item of the spells group is listed only when its class is TARGETMAGIC, TOUCHMAGIC or SELFMAGIC. The item GOLDCOIN is left out unless the menu allows it: in 2007-4-27 a flag the menu's own data sets, in 2007-1-31 two settings of the menu.",
            OblivionPspItemRule.Strike =>
                "When the weapon in the weapon slot strikes, its rule text 3 runs first; then by its class: ONE_HANDED_BLADE or TWO_HANDED_BLADE a BLADE_HIT rule on the blade skill; ONE_HANDED_BLUNT or TWO_HANDED_BLUNT a BLUNT_HIT rule on the blunt skill; NO_WEAPON an UNARMED_HIT rule on the hand2hand skill; each one's STLTH_ action instead when a test of the striker says so (what it tests is not read). When a bow's projectile hits and the shooter's item has class BOW_HANDED_WEAPON, the projectile's rule text 3 runs, then a MARKSMAN_HIT rule on the marksman skill (2007-1-31, 2007-4-27).",
            OblivionPspItemRule.RuleTexts =>
                "Rule text 1 runs when the item is put into one of the five slots (spell, weapon, shield, ammo, armor), rule text 2 when it leaves one, before the new item's rule text 1; rule text 3 runs on use (POTIONS or INGREDIENTS), on a strike, on a bow hit (the projectile's) and on a cast (on the caster). A missing text or one shorter than 3 characters runs nothing; a text beginning RM_ names a rule of the rule table, whose text runs; any other text is parsed as rule language.",
            OblivionPspItemRule.Ranks =>
                "A ranked rule's name is RM_UR_, the rank, an underscore and the action, from a fixed table of 33 actions by 5 ranks; the rank comes from the action's skill, truncated: 1 to 4 NOVICE, 5 to 9 APPRNT, 10 to 14 JRNYMN, 15 to 19 EXPERT, 20 MASTER; any other value takes RM_UR_NULL. 2007-4-27: read for the rank the strike, the bow hit and the block take (actions UNARMED_HIT, STLTH_UNARMED_HIT, BLADE_HIT, STLTH_BLADE_HIT, BLUNT_HIT, STLTH_BLUNT_HIT, BLOCKING_DMGD, MARKSMAN_HIT).",
            OblivionPspItemRule.Ranks20061121 =>
                "The skill is divided by 25 and truncated, and the result picks the rank directly, with no bound and no RM_UR_NULL case: 0 to 24 NOVICE, 25 to 49 APPRNT, 50 to 74 JRNYMN, 75 to 99 EXPERT, 100 to 124 MASTER (the ranges are arithmetic on the division); read for the rank the strike takes (UNARMED_HIT, STLTH_UNARMED_HIT, BLADE_HIT, STLTH_BLADE_HIT, BLUNT_HIT, STLTH_BLUNT_HIT). A skill of 125 or more is past the five ranks of its action (arithmetic).",
            OblivionPspItemRule.Lookup =>
                "The game addresses an item by its array index and finds one by name hash from index 1 on; 0 means none.",
            OblivionPspItemRule.Icons =>
                "An item's icon is the first icon record from index 1 whose stored hash equals the stored hash of the item's icon name; record 0 is never taken; a hash of 0 finds nothing (2007-4-27). With no record found, the game passes no picture name on and reads one from address 0. The picture name, cut at its last '.', is compared with case kept against the names of the loaded textures; the first equal one is drawn.",
            OblivionPspItemRule.Icons20061121 =>
                "The build has no icon table; the program looks an icon name up by its hash in a table of 51 names of its own, whose entry holds the picture name.",
            OblivionPspItemRule.Census =>
                "No reader of the element name or of an item record's last word was found in the item code searched.",
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "Unknown item rule.")
        };
    }

    private static Dictionary<string, uint> BuildHashes()
    {
        var hashes = new Dictionary<string, uint>(ProgramNames.Length, StringComparer.Ordinal);
        foreach (var name in ProgramNames)
        {
            hashes.Add(name, OblivionPspKeyHash.AddFold31(Encoding.ASCII.GetBytes(name)));
        }

        return hashes;
    }

    /// <summary>One row of the rule table: a rule, the programs the row covers, the part (null for the whole rule), the mark.</summary>
    private sealed record MarkRow(
        OblivionPspItemRule Rule,
        OblivionPspItemProgram[] Programs,
        string? Part,
        string Mark);
}
