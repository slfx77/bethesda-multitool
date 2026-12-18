using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Enums;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     xEdit's names for the TES3 values the Morrowind views show. The inline enums and flags are the generated
///     schema's (Tes3Schema.g.cs, pinned against it by Tes3RecordLabelsTests so a regenerated schema that drifts
///     fails); the ones the generator does not carry come from xEdit's source: the service flags
///     (wbDefinitionsCommon.pas:6916-6941, TES3 arms), the dialog type (wbDefinitionsTES3.pas:477-484), sex
///     (wbDefinitionsCommon.pas:6793-6799) and the SCVR types and functions (wbDefinitionsTES3.pas:1386-1517).
///     Three of xEdit's function entries and its operator labels are corrected here; see
///     <see cref="FunctionName" /> and <see cref="FormatCondition" />.
/// </summary>
internal static class Tes3RecordLabels
{
    /// <summary>The eight attributes (Tes3Schema.g.cs:961-968).</summary>
    internal static readonly string[] Attributes =
    [
        "Strength", "Intelligence", "Willpower", "Agility", "Speed", "Endurance", "Personality", "Luck"
    ];

    /// <summary>
    ///     The 27 skills in index order, the order NPC_ NPDT and a save's CHRD store them: Morrowind.exe's game-setting
    ///     table runs sSkillBlock to sSkillHandtohand in this order and SKIL INDX 24 describes Mercantile. xEdit's NPC_
    ///     field names (Tes3Schema.g.cs:972-998) swap 24 and 25 (TES3-CODED-VALUES, records-actors-dialogue.md).
    /// </summary>
    internal static readonly string[] Skills =
    [
        "Block", "Armorer", "Medium Armor", "Heavy Armor", "Blunt Weapon", "Long Blade", "Axe", "Spear",
        "Athletics", "Enchant", "Destruction", "Alteration", "Illusion", "Conjuration", "Mysticism", "Restoration",
        "Alchemy", "Unarmored", "Security", "Sneak", "Acrobatics", "Light Armor", "Short Blade", "Marksman",
        "Mercantile", "Speechcraft", "Hand-to-Hand"
    ];

    /// <summary>
    ///     The names of a skill's use values (SKIL SKDT's four floats), by skill index: the Construction Set's own
    ///     table (TES Construction Set.exe of September 2002, 27 rows of four string pointers at file offset 0x2A7E1C),
    ///     verbatim, the slots it leaves empty left out. xEdit's wbSkillDecider groups the skills the same way.
    /// </summary>
    internal static readonly IReadOnlyList<string>[] SkillUses =
    [
        ["Successful block"], ["Successful repair"], ["Hit by opponent"], ["Hit by opponent"],
        ["Successful attack"], ["Successful attack"], ["Successful attack"], ["Successful attack"],
        ["Second of running", "Second of swimming"],
        ["Recharge item", "Use magic item", "Create magic item", "Cast When Strikes"],
        ["Successful cast"], ["Successful cast"], ["Successful cast"], ["Successful cast"], ["Successful cast"],
        ["Successful cast"], ["Potion creation", "Ingredient use"], ["Hit by opponent"], ["Defeat trap", "Pick lock"],
        ["Avoid notice", "Successful pick-pock"], ["Jump", "Fall"], ["Hit by opponent"], ["Successful attack"],
        ["Successful attack"], ["Successful bargain", "Successful bribe"],
        ["Successful persuasion", "Failed persuasion"], ["Successful attack"]
    ];

    /// <summary>The three CREA skills (Tes3Schema.g.cs:405-409).</summary>
    internal static readonly string[] CreatureSkills = ["Combat", "Magic", "Stealth"];

    /// <summary>NPC_ FLAG (Tes3Schema.g.cs:1029).</summary>
    internal static readonly (int Bit, string Label)[] NpcFlags =
    [
        (0, "Female"),
        (1, "Essential"),
        (2, "Respawn"),
        (3, "Can Hold Items"),
        (4, "Auto Calculate Stats"),
        (10, "Skeleton Blood"),
        (11, "Metal Blood")
    ];

    /// <summary>CREA FLAG (Tes3Schema.g.cs:419).</summary>
    internal static readonly (int Bit, string Label)[] CreatureFlags =
    [
        (0, "Biped"),
        (1, "Respawn"),
        (2, "Weapon & Shield"),
        (3, "Can Hold Items"),
        (4, "Swims"),
        (5, "Flies"),
        (6, "Walks"),
        (7, "Essential"),
        (10, "Skeleton Blood"),
        (11, "Metal Blood")
    ];

    /// <summary>WEAP WPDT flags (Tes3Schema.g.cs:1645).</summary>
    internal static readonly (int Bit, string Label)[] WeaponFlags =
    [
        (0, "Silver Weapon"),
        (1, "Ignore Normal Weapon Resistance")
    ];

    /// <summary>
    ///     AIDT service flags, the TES3 arms of xEdit's wbServiceFlags, with the two repair captions from
    ///     Construction Set dialog 154 controls 1536 (merchandise) and 1545 (service).
    /// </summary>
    internal static readonly (int Bit, string Label)[] ServiceFlags =
    [
        (0, "Weapons"),
        (1, "Armor"),
        (2, "Clothing"),
        (3, "Books"),
        (4, "Ingredients"),
        (5, "Picks"),
        (6, "Probes"),
        (7, "Lights"),
        (8, "Apparatus"),
        (9, "Repair Items"),
        (10, "Miscellaneous"),
        (11, "Spells"),
        (12, "Magic Items"),
        (13, "Potions"),
        (14, "Training"),
        (15, "Spellmaking"),
        (16, "Enchanting"),
        (17, "Repair")
    ];

    private static readonly string[] WeaponTypes =
    [
        "Short Blade One Hand", "Long Blade One Hand", "Long Blade Two Close", "Blunt One Hand", "Blunt Two Close",
        "Blunt Two Wide", "Spear Two Wide", "Axe One Hand", "Axe Two Hand", "Marksman Bow", "Marksman Crossbow",
        "Marksman Thrown", "Arrow", "Bolt"
    ];

    private static readonly string[] ArmorTypes =
    [
        "Helmet", "Cuirass", "Left Pauldron", "Right Pauldron", "Greaves", "Boots", "Left Gauntlet",
        "Right Gauntlet", "Shield", "Left Bracer", "Right Bracer"
    ];

    private static readonly string[] BodyParts =
    [
        "Head", "Hair", "Neck", "Chest", "Groin", "Skirt", "Right Hand", "Left Hand", "Right Wrist", "Left Wrist",
        "Shield", "Right Forearm", "Left Forearm", "Right Upper Arm", "Left Upper Arm", "Right Foot", "Left Foot",
        "Right Ankle", "Left Ankle", "Right Knee", "Left Knee", "Right Upper Leg", "Left Upper Leg",
        "Right Pauldron", "Left Pauldron", "Weapon", "Tail"
    ];

    private static readonly string[] CreatureTypes = ["Creature", "Daedra", "Undead", "Humanoid"];

    /// <summary>
    ///     xEdit's SCVR function table (wbDefinitionsTES3.pas:1410-1478) as it stores it: each value is the two code
    ///     characters as a little-endian u16. Its three faulty entries are left out here and corrected in
    ///     <see cref="FunctionNames" />: 13619 is listed twice (PC Mysticism, PC Mercantile) and 16462 'PC Security'
    ///     is no two-digit code.
    /// </summary>
    private static readonly (int Value, string Name)[] XEditFunctions =
    [
        (12336, "Reaction Low"), (12337, "PC Strength"), (12338, "PC Enchant"), (12339, "PC Sneak"),
        (12340, "PC Common Disease"), (12341, "Choice"), (12342, "PC Vampire"), (12343, "Flee"),
        (12592, "Reaction High"), (12593, "PC Block"), (12594, "PC Destruction"), (12595, "PC Acrobatics"),
        (12596, "PC Blight Disease"), (12597, "PC Intelligence"), (12598, "Level"), (12599, "Should Attack"),
        (12848, "Rank Requirement"), (12849, "PC Armorer"), (12850, "PC Alteration"), (12851, "PC Light Armor"),
        (12852, "PC Clothing Modifier"), (12853, "PC Willpower"), (12854, "Attacked"), (12855, "Werewolf"),
        (13104, "Reputation"), (13105, "PC Medium Armor"), (13106, "PC Illusion"), (13107, "PC Short Blade"),
        (13108, "PC Crime Level"), (13109, "PC Agility"), (13110, "Talked To PC"), (13111, "PC Werewolf Kills"),
        (13360, "Health Percent"), (13361, "PC Heavy Armor"), (13362, "PC Conjuration"), (13363, "PC Marksman"),
        (13364, "Same Sex"), (13365, "PC Speed"), (13366, "PC Health"),
        (13616, "PC Reputation"), (13617, "PC Blunt Weapon"), (13620, "Same Race"), (13621, "PC Endurance"),
        (13622, "Creature Target"),
        (13872, "PC Level"), (13873, "PC Long Blade"), (13874, "PC Restoration"), (13875, "PC Speechcraft"),
        (13876, "Same Faction"), (13877, "PC Personality"), (13878, "Friend Hit"),
        (14128, "PC Health Percent"), (14129, "PC Axe"), (14130, "PC Alchemy"), (14131, "PC Hand To Hand"),
        (14132, "Faction Rank Difference"), (14133, "PC Luck"), (14134, "Fight"),
        (14384, "PC Magicka"), (14385, "PC Spear"), (14386, "PC Unarmored"), (14387, "PC Sex"), (14388, "Detected"),
        (14389, "PC Corpus"), (14390, "Hello"),
        (14640, "PC Fatigue"), (14641, "PC Athletics"), (14643, "PC Expelled"), (14644, "Alarmed"),
        (14645, "Weather"), (14646, "Alarm")
    ];

    /// <summary>
    ///     The function names by their two stored code characters: xEdit's values as <c>(char)(v &amp; 0xFF)</c> then
    ///     <c>(char)(v &gt;&gt; 8)</c> (12341 = 0x3035 is "50", Choice), with three corrections, all Inferred: "25" PC
    ///     Mysticism and "35" PC Mercantile by the table's column pattern (each second character is a row whose
    ///     columns 2 and 3 run magic and stealth skills), and "29" PC Security as the one code left (by elimination:
    ///     it sits in column 2, the magic column, while Security is a stealth skill).
    /// </summary>
    private static readonly Dictionary<string, string> FunctionNames = BuildFunctionNames();

    internal static string WeaponType(int value)
    {
        return Name(WeaponTypes, value);
    }

    internal static string ArmorType(long value)
    {
        return Name(ArmorTypes, value);
    }

    internal static string BodyPart(int value)
    {
        return Name(BodyParts, value);
    }

    internal static string CreatureType(long value)
    {
        return Name(CreatureTypes, value);
    }

    /// <summary>The DIAL dialog type, xEdit's wbDialogTypeEnum (wbDefinitionsTES3.pas:477-484).</summary>
    internal static string DialogType(Tes3DialogType? value)
    {
        return value switch
        {
            null => "Unknown",
            Tes3DialogType.RegularTopic => "Regular Topic",
            Tes3DialogType.Voice => "Voice",
            Tes3DialogType.Greeting => "Greeting",
            Tes3DialogType.Persuasion => "Persuasion",
            Tes3DialogType.Journal => "Journal",
            _ => string.Create(CultureInfo.InvariantCulture, $"Unknown ({(int)value.Value})")
        };
    }

    /// <summary>xEdit's wbSexEnum: 0 Male, 1 Female, -1 (none) null.</summary>
    internal static string? Sex(int value)
    {
        return value switch
        {
            0 => "Male",
            1 => "Female",
            -1 => null,
            _ => string.Create(CultureInfo.InvariantCulture, $"Unknown ({value})")
        };
    }

    /// <summary>
    ///     <c>0x0000000A (Essential, Can Hold Items)</c>: the value in hex, then the names of its set bits in bit
    ///     order, an unnamed bit as <c>bit N</c>; a zero value is the hex alone.
    /// </summary>
    internal static string Flags(uint value, (int Bit, string Label)[] names)
    {
        var hex = string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}");
        if (value == 0)
        {
            return hex;
        }

        var set = new List<string>();
        for (var bit = 0; bit < 32; bit++)
        {
            if ((value & (1u << bit)) == 0)
            {
                continue;
            }

            set.Add(BitLabel(names, bit) ?? string.Create(CultureInfo.InvariantCulture, $"bit {bit}"));
        }

        return $"{hex} ({string.Join(", ", set)})";
    }

    /// <summary>
    ///     The two parts of <see cref="Flags" /> for the record panel: the names of the set bits joined by ", " and the
    ///     value in hex, as Flags words them. A zero value is <see cref="FlagRegistry.NoneName" /> beside its hex
    ///     (RECORDS-POLISH-1): the word the Fallout 3 and New Vegas flag rows read when no bit is set
    ///     (FlagRegistry.DecodeFlagNamesWithHex), so the panel shows it and keeps "0x00000000" under Advanced, as for a
    ///     set value. (null, null) when a set bit has no name (Flags then says "bit N": a code with no read name stays
    ///     a number).
    /// </summary>
    internal static (string? Meaning, string? Code) FlagsParts(uint value, (int Bit, string Label)[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (value == 0)
        {
            return (FlagRegistry.NoneName, string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}"));
        }

        var set = new List<string>();
        for (var bit = 0; bit < 32; bit++)
        {
            if ((value & (1u << bit)) == 0)
            {
                continue;
            }

            if (BitLabel(names, bit) is not { } label)
            {
                return (null, null);
            }

            set.Add(label);
        }

        return (string.Join(", ", set), string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}"));
    }

    private static string? BitLabel((int Bit, string Label)[] names, int bit)
    {
        foreach (var (namedBit, label) in names)
        {
            if (namedBit == bit)
            {
                return label;
            }
        }

        return null;
    }

    /// <summary>The function a two-character SCVR code names (xEdit's table with three corrections), or null.</summary>
    internal static string? FunctionName(string code)
    {
        return FunctionNames.GetValueOrDefault(code);
    }

    /// <summary>
    ///     One SCVR condition as text (ours): <c>Function Choice = 1</c>, <c>Global float CharGenState != -1</c>,
    ///     <c>Item Gold_001 &gt;= 200</c>. The operator characters read '0' =, '1' !=, '2' &gt;, '3' &gt;=,
    ///     '4' &lt;, '5' &lt;=: measured from the stored data (an item or death count compared with 0 by '2'
    ///     611 times, which only "greater than" makes meaningful), where xEdit labels '2' Less Than
    ///     (wbDefinitionsTES3.pas:1522-1529); Morrowind.exe was not read.
    /// </summary>
    internal static string FormatCondition(Tes3InfoCondition condition)
    {
        var op = ConditionOperator(condition.OperatorCode);
        var value = ConditionValue(condition);
        var type = ConditionType(condition.TypeCode);
        switch (condition.TypeCode)
        {
            case "1":
                var function = FunctionName(condition.FunctionCode) ?? $"code {condition.FunctionCode}";
                return $"Function {function} {op} {value}";
            case "2" or "3" or "C":
                var kind = condition.FunctionCode.Length > 0
                    ? VariableKind(condition.FunctionCode[0], condition.FunctionCode)
                    : $"code {condition.FunctionCode}";
                return $"{type} {kind} {condition.Variable} {op} {value}";
            default:
                return $"{type} {condition.Variable} {op} {value}";
        }
    }

    private static string ConditionValue(Tes3InfoCondition condition)
    {
        if (condition.IntValue is { } intValue)
        {
            return intValue.ToString(CultureInfo.InvariantCulture);
        }

        return condition.FloatValue is { } floatValue
            ? floatValue.ToString("0.######", CultureInfo.InvariantCulture)
            : "?";
    }

    /// <summary>The SCVR operator character as its symbol, as <see cref="FormatCondition" /> reads it.</summary>
    internal static string ConditionOperator(string operatorCode)
    {
        return operatorCode switch
        {
            "0" => "=",
            "1" => "!=",
            "2" => ">",
            "3" => ">=",
            "4" => "<",
            "5" => "<=",
            _ => $"op {operatorCode}"
        };
    }

    /// <summary>The SCVR type character (xEdit wbDefinitionsTES3.pas:1393-1407).</summary>
    internal static string ConditionType(string typeCode)
    {
        return typeCode switch
        {
            "1" => "Function",
            "2" => "Global",
            "3" => "Local",
            "4" => "Journal",
            "5" => "Item",
            "6" => "Dead",
            "7" => "Not ID",
            "8" => "Not Faction",
            "9" => "Not Class",
            "A" => "Not Race",
            "B" => "Not Cell",
            "C" => "Not Local",
            _ => $"type {typeCode}"
        };
    }

    /// <summary>
    ///     A variable's kind from the first code character (xEdit :1480-1484: 'f' float, 'l' long, 's' short).
    /// </summary>
    private static string VariableKind(char first, string code)
    {
        return first switch
        {
            'f' => "float",
            'l' => "long",
            's' => "short",
            _ => $"code {code}"
        };
    }

    private static string Name(string[] names, long value)
    {
        return value >= 0 && value < names.Length
            ? names[value]
            : string.Create(CultureInfo.InvariantCulture, $"Unknown ({value})");
    }

    private static Dictionary<string, string> BuildFunctionNames()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (value, name) in XEditFunctions)
        {
            names.Add($"{(char)(value & 0xFF)}{(char)(value >> 8)}", name);
        }

        names.Add("25", "PC Mysticism");
        names.Add("35", "PC Mercantile");
        names.Add("29", "PC Security");
        return names;
    }
}
