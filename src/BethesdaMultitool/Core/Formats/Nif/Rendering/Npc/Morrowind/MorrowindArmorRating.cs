using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>The armor class of an ARMO by its weight (A rule 1).</summary>
internal enum MorrowindArmorClass
{
    /// <summary>Weight 0: rated at its AR.</summary>
    Weightless,

    /// <summary>Rated with Light Armor.</summary>
    Light,

    /// <summary>Rated with Medium Armor.</summary>
    Medium,

    /// <summary>Rated with Heavy Armor.</summary>
    Heavy
}

/// <summary>
///     The armor rating the auto-equip compares (read, A R3.17 and A rule 1; the class skills from the verifier's
///     listing of 0x4a0fd0) and the Unarmored floor. Rounding (inferred from the verifier's listings, 32-bit stores
///     at 0x4a1107, 0x4d9a9b..0x4d9acf, 0x4d9b9a): the weight bounds are computed in double from the int weight
///     setting and the float factors; the product AR x skill is rounded to float before the division; the floor's
///     inner product is rounded to float and the floor itself to float. Read for the Steam executable only.
/// </summary>
internal static class MorrowindArmorRating
{
    /// <summary>The NPDT skill index of Light Armor (xEdit's order; A R3.17: base +0x86 + id).</summary>
    internal const int LightArmorSkill = 21;

    /// <summary>The NPDT skill index of Medium Armor.</summary>
    internal const int MediumArmorSkill = 2;

    /// <summary>The NPDT skill index of Heavy Armor.</summary>
    internal const int HeavyArmorSkill = 3;

    /// <summary>The NPDT skill index of Unarmored.</summary>
    internal const int UnarmoredSkill = 17;

    /// <summary>The bound's constant, the float 0.0005 (A rule 1).</summary>
    private const float BoundEpsilon = 0.0005f;

    /// <summary>
    ///     A rule 1: weight 0 is weightless; else light when weight &lt;= iW x fLightMaxMod + 0.0005, medium when
    ///     &lt;= iW x fMedMaxMod + 0.0005, else heavy. iW is
    ///     <see cref="MorrowindGameSettings.ArmorWeightSettings" />[type]. The medium bound is read only for an armor
    ///     above the light bound. The names of settings that took their default are added to
    ///     <paramref name="defaulted" />.
    /// </summary>
    internal static MorrowindArmorClass Class(float weight, uint armorType, MorrowindGameSettings settings,
        SortedSet<string> defaulted)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(defaulted);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(armorType,
            (uint)MorrowindGameSettings.ArmorWeightSettings.Length);
        if (weight == 0f)
        {
            return MorrowindArmorClass.Weightless;
        }

        var weightSetting = MorrowindGameSettings.ArmorWeightSettings[armorType];
        var typeWeight = (double)Int(settings, weightSetting, defaulted);
        var lightBound = (typeWeight * Float(settings, MorrowindGameSettings.LightMaxMod, defaulted)) +
                         BoundEpsilon;
        if (weight <= lightBound)
        {
            return MorrowindArmorClass.Light;
        }

        var mediumBound = (typeWeight * Float(settings, MorrowindGameSettings.MediumMaxMod, defaulted)) +
                          BoundEpsilon;
        return weight <= mediumBound ? MorrowindArmorClass.Medium : MorrowindArmorClass.Heavy;
    }

    /// <summary>
    ///     The rating of 0x4a0fd0 (A R3.17): AR when weightless, else (float)(AR x skill) / iBaseArmorSkill, with the
    ///     skill of the armor's class from <paramref name="skills" /> (27 entries, NPDT order). Returned unrounded
    ///     (double): the auto-equip rounds the candidate's rating to float and compares the equipped one's as is.
    /// </summary>
    internal static double Rating(Tes3ArmorData armor, IReadOnlyList<int> skills, MorrowindGameSettings settings,
        SortedSet<string> defaulted)
    {
        ArgumentNullException.ThrowIfNull(armor);
        ArgumentNullException.ThrowIfNull(skills);
        var armorRating = (double)armor.ArmorRating.GetValueOrDefault();
        var armorClass = Class(armor.Weight.GetValueOrDefault(), armor.Type.GetValueOrDefault(), settings,
            defaulted);
        if (armorClass == MorrowindArmorClass.Weightless)
        {
            return armorRating;
        }

        var skill = armorClass switch
        {
            MorrowindArmorClass.Light => skills[LightArmorSkill],
            MorrowindArmorClass.Medium => skills[MediumArmorSkill],
            _ => skills[HeavyArmorSkill]
        };
        var product = (float)(armorRating * skill);
        return (double)product / Int(settings, MorrowindGameSettings.BaseArmorSkill, defaulted);
    }

    /// <summary>
    ///     The Unarmored floor (A R3.17): (u x fUnarmoredBase1) x (float)(u x fUnarmoredBase2), rounded to float, with
    ///     u the Unarmored skill.
    /// </summary>
    internal static float UnarmoredFloor(int unarmored, MorrowindGameSettings settings, SortedSet<string> defaulted)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(defaulted);
        var skill = (float)unarmored;
        var first = Float(settings, MorrowindGameSettings.UnarmoredBase1, defaulted);
        var second = Float(settings, MorrowindGameSettings.UnarmoredBase2, defaulted);
        var inner = skill * second;
        return (float)((double)skill * first * inner);
    }

    private static int Int(MorrowindGameSettings settings, string name, SortedSet<string> defaulted)
    {
        var value = settings.Int(name, out var wasDefaulted);
        if (wasDefaulted)
        {
            defaulted.Add(name);
        }

        return value;
    }

    private static float Float(MorrowindGameSettings settings, string name, SortedSet<string> defaulted)
    {
        var value = settings.Float(name, out var wasDefaulted);
        if (wasDefaulted)
        {
            defaulted.Add(name);
        }

        return value;
    }
}
