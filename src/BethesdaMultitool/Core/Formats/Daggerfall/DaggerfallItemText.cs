using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     What Daggerfall's inventory says about an item, read in FALL.EXE (Steam release): its text chooser at 0x954E0
///     takes TEXT.RSC 1000 to 1015 by item group, and the macros in them print the material (0x4839F), the condition
///     (0x48D9B) and the weight (0x47F95).
/// </summary>
internal static class DaggerfallItemText
{
    private const int ArmorGroup = 2;
    private const int WeaponGroup = 3;
    private const int BookGroup = 7;
    private const int MiscellaneousGroup = 27;
    private const int SpellbookIndex = 0;

    /// <summary>The one miscellaneous item whose text (TEXT.RSC 1007) names no condition.</summary>
    private const int NoConditionIndex = 2;

    private const int HelmIndex = 5;
    private const int FirstShieldIndex = 7;
    private const int ArrowIndex = 18;

    /// <summary>The material word's high byte that sends armor to the metal in its low byte.</summary>
    private const int PlateArmor = 2;

    /// <summary>An armor piece or weapon with this flag takes the same text without its material.</summary>
    private const ushort NoMaterialFlag = 0x800;

    private static readonly string[] Metals =
    [
        "Iron", "Steel", "Silver", "Elven", "Dwarven", "Mithril", "Adamantium", "Ebony", "Orcish", "Daedric"
    ];

    private static readonly string[] ArmorMaterials = ["Leather", "Chain", "Plate", "Cloth", "Crystal", "Glass"];

    private static readonly string[] Conditions =
    [
        "Broken", "Useless", "Battered", "Worn", "Used", "Slightly Used", "Almost New", "New"
    ];

    /// <summary>The highest percentage each of <see cref="Conditions" /> covers.</summary>
    private static readonly int[] ConditionLimits = [1, 5, 15, 40, 60, 75, 91, 101];

    public static bool IsSpellbook(DaggerfallSaveItem item) =>
        item.Group == MiscellaneousGroup && item.Index == SpellbookIndex;

    /// <summary>The name with its material before it, where the game states one: "Iron Broadsword".</summary>
    public static string Title(DaggerfallSaveItem item) =>
        Material(item) is { } material ? $"{material} {item.Name}" : item.Name;

    /// <summary>The rest of the game's text: those of condition, worth in gold and weight it states.</summary>
    public static string Details(DaggerfallSaveItem item)
    {
        var isArrow = IsArrow(item);
        var isArms = item.Group is ArmorGroup or WeaponGroup;
        var parts = new List<string>();
        if (isArrow)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"quantity {item.TypeDependent}"));
        }
        else if (item.Group != BookGroup && (item.Group != MiscellaneousGroup || item.Index != NoConditionIndex))
        {
            parts.Add(Condition(item));
        }

        if (!isArms)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{item.Value} gold"));
        }

        parts.Add(WeightText(item));
        return string.Join(", ", parts);
    }

    /// <summary>The material the game names, or null where its text leaves it blank (helms, shields) or out.</summary>
    internal static string? Material(DaggerfallSaveItem item)
    {
        if ((item.Flags & NoMaterialFlag) != 0 || IsArrow(item))
        {
            return null;
        }

        var kind = item.Material >> 8;
        return item.Group switch
        {
            WeaponGroup => Metal(item),
            ArmorGroup when item.Index is HelmIndex or >= FirstShieldIndex => null,
            ArmorGroup when kind == PlateArmor => Metal(item),
            ArmorGroup => kind < ArmorMaterials.Length ? ArmorMaterials[kind] : null,
            _ => null
        };
    }

    internal static string Condition(DaggerfallSaveItem item)
    {
        var percent = item.MaxCondition == 0 ? 0 : item.CurrentCondition * 100 / item.MaxCondition;
        var index = Array.FindIndex(ConditionLimits, limit => percent <= limit);
        return Conditions[index < 0 ? ^1 : index];
    }

    /// <summary>The stored weight counts quarter kilograms; a stack of arrows weighs its count.</summary>
    internal static string WeightText(DaggerfallSaveItem item)
    {
        var quarters = (long)item.Weight * (IsArrow(item) ? item.TypeDependent : 1);
        var fraction = (quarters % 4) switch { 1 => ".25", 2 => ".50", 3 => ".75", _ => string.Empty };
        return string.Create(CultureInfo.InvariantCulture, $"{quarters / 4}{fraction} kg");
    }

    private static bool IsArrow(DaggerfallSaveItem item) => item.Group == WeaponGroup && item.Index == ArrowIndex;

    private static string? Metal(DaggerfallSaveItem item)
    {
        var metal = item.Material & 0xFF;
        return metal < Metals.Length ? Metals[metal] : null;
    }
}
