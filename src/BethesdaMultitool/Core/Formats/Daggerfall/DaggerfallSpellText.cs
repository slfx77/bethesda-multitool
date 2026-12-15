using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Daggerfall's names for spell effects, elements and ranges, read in FALL.EXE (Steam release): effect names at
///     0x182686 by effect type, sub-type names at 0x182752 (12 a type), elements at 0x1845D0 and ranges at 0x1845E4.
///     <para>
///         The character's 32 effect bits (+0x89) are set by the handlers of the table at 0xCAF40, one a type. Types
///         29, 32, 42, 45 and 46 have a bit and no name in the game's table; only 29 is named here, as SPELLS.STD's
///         one spell with that effect names it ("!Lycanthropy"). The rest show their number.
///     </para>
/// </summary>
internal static class DaggerfallSpellText
{
    private const int ElementalResistance = 8;

    private static readonly string[] Attributes =
        ["Strength", "Intelligence", "Willpower", "Agility", "Endurance", "Personality", "Speed", "Luck"];

    private static readonly string[] AttributesAndPools = [.. Attributes, "Health", "Fatigue"];
    private static readonly string[] Pools = ["Health", "Fatigue", "Spell Points"];
    private static readonly string[] Visibility = ["Normal", "True"];

    private static readonly string?[] Effects =
    [
        "Paralyze", "Continuous Damage", "Create Item", "Cure", "Damage", "Disintegrate", "Dispel", "Drain",
        "Elemental Resistance", "Fortify Attribute", "Heal", "Transfer", "Soul Trap", "Invisibility", "Levitate",
        "Light", "Lock", "Open", "Regenerate", "Silence", "Spell Absorption", "Spell Reflection", "Spell Resistance",
        "Chameleon", "Shadow", "Slowfall", "Free Action", "Jumping", "Climbing", "Lycanthropy", "Water Breathing",
        "Water Walking", null, "Pacify", "Charm", "Shield", null, null, null, "Detect", "Identify", null, null,
        "Teleport", "Comprehend Languages"
    ];

    private static readonly Dictionary<int, string[]> SubTypes = new()
    {
        [1] = Pools,
        [3] = ["Disease", "Poison", "Paralyzation"],
        [4] = Pools,
        [6] = ["Magic", "Undead", "Daedra"],
        [7] = Attributes,
        [ElementalResistance] = ["Fire", "Frost", "Poison", "Shock", "Magicka"],
        [9] = Attributes,
        [10] = AttributesAndPools,
        [11] = AttributesAndPools,
        [13] = Visibility,
        [23] = Visibility,
        [24] = Visibility,
        [29] = ["Bat", "Raven", "Fish", "Wolf"],
        [33] = ["Animal", "Undead", "Humanoid", "Daedra"],
        [39] = ["Magic", "Enemy", "Treasure"]
    };

    private static readonly string[] Elements =
        ["Fire based", "Cold based", "Poison based", "Shock based", "Magic based"];

    private static readonly string[] Ranges =
        ["Caster only", "By touch", "Single target at range", "Area around caster", "Area at range"];

    /// <summary>The effect type and sub-type behind each of the 32 bits, lowest bit of the first byte first.</summary>
    private static readonly (int Type, int SubType)[] StatusBits =
    [
        (0, -1), (ElementalResistance, 0), (13, -1), (14, -1), (15, -1), (16, -1), (17, -1), (18, -1),
        (19, -1), (20, -1), (21, -1), (22, -1), (23, -1), (24, -1), (25, -1), (26, -1),
        (27, -1), (28, -1), (29, -1), (30, -1), (31, -1), (32, -1), (35, -1), (39, -1),
        (42, -1), (44, -1), (45, -1), (46, -1), (ElementalResistance, 1), (ElementalResistance, 2),
        (ElementalResistance, 3), (ElementalResistance, 4)
    ];

    /// <summary>A spell's effects, element and range: "Damage (Health); Shock based; By touch".</summary>
    public static string Describe(DaggerfallSaveSpell spell)
    {
        var effects = string.Join(", ", spell.Effects.Where(effect => effect.IsSet)
            .Select(effect => EffectName(effect.EffectType, effect.SubType)));
        return string.Join("; ", new[]
        {
            effects, Named(Elements, spell.Element, "element"), Named(Ranges, spell.RangeType, "range")
        }.Where(part => part.Length > 0));
    }

    /// <summary>The effects whose bit is set in the character's four status bytes.</summary>
    public static IReadOnlyList<string> ActiveEffects(IReadOnlyList<byte> flags) =>
        [.. StatusBits.Where((_, bit) => bit / 8 < flags.Count && (flags[bit / 8] & (1 << (bit % 8))) != 0)
            .Select(effect => EffectName(effect.Type, effect.SubType))];

    internal static string EffectName(int type, int subType)
    {
        var name = type >= 0 && type < Effects.Length && Effects[type] is { } known
            ? known
            : string.Create(CultureInfo.InvariantCulture, $"effect {type}");
        return subType >= 0 && SubTypes.TryGetValue(type, out var subTypes) && subType < subTypes.Length
            ? $"{name} ({subTypes[subType]})"
            : name;
    }

    private static string Named(string[] names, int index, string kind) => index < names.Length
        ? names[index]
        : string.Create(CultureInfo.InvariantCulture, $"{kind} {index}");
}
