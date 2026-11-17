using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The game settings the armor rating reads (A R3.17, A rule 1), looked up as GMST records of a
///     <see cref="RecordCollection" /> through <see cref="Tes3IdIndex" /> (the winning definition, ignoring case). The
///     twelve settings are resolved once, when the instance is built, into immutable maps, and the instance is
///     cached per collection (as <see cref="MorrowindRaceSkinIndex.For" /> is), so it is safe to share between
///     threads. A missing setting, a deleted one, one stored as another kind (an "i" setting stored as FLTV) or an
///     iBaseArmorSkill of 0 takes its default and says so through the <c>defaulted</c> flag on every read: the
///     GameSettingDefaulted notes stay per plan, written by the caller for the settings its plan reads (ours, design
///     D4). Defaults: fUnarmoredBase1 0.05 and fUnarmoredBase2 0.1 are the program's own table (read, A R3.17; that
///     the program falls back to them is inferred); the ten others are Morrowind.esm's values (ours, measured R-M2).
/// </summary>
internal sealed class MorrowindGameSettings
{
    /// <summary>The light armor bound factor.</summary>
    internal const string LightMaxMod = "fLightMaxMod";

    /// <summary>The medium armor bound factor.</summary>
    internal const string MediumMaxMod = "fMedMaxMod";

    /// <summary>The armor skill that rates an armor at its AR.</summary>
    internal const string BaseArmorSkill = "iBaseArmorSkill";

    /// <summary>The first Unarmored floor factor.</summary>
    internal const string UnarmoredBase1 = "fUnarmoredBase1";

    /// <summary>The second Unarmored floor factor.</summary>
    internal const string UnarmoredBase2 = "fUnarmoredBase2";

    /// <summary>Per AODT type 0..10 its weight setting (read, A rule 1, table 0x7944cc).</summary>
    internal static readonly string[] ArmorWeightSettings =
    [
        "iHelmWeight",
        "iCuirassWeight",
        "iPauldronWeight",
        "iPauldronWeight",
        "iGreavesWeight",
        "iBootsWeight",
        "iGauntletWeight",
        "iGauntletWeight",
        "iShieldWeight",
        "iGauntletWeight",
        "iGauntletWeight"
    ];

    private static readonly string[] GameSettingTypes = ["GMST"];

    private static readonly ConditionalWeakTable<RecordCollection, MorrowindGameSettings> Cache = new();

    /// <summary>The int settings and their defaults (design D4: ours, Morrowind.esm's values).</summary>
    private static readonly (string Name, int Default)[] IntDefaults =
    [
        ("iHelmWeight", 5),
        ("iCuirassWeight", 30),
        ("iPauldronWeight", 10),
        ("iGreavesWeight", 15),
        ("iBootsWeight", 20),
        ("iGauntletWeight", 5),
        ("iShieldWeight", 15),
        (BaseArmorSkill, 30)
    ];

    /// <summary>The float settings and their defaults (D4: the two Unarmored factors read, the others ours).</summary>
    private static readonly (string Name, float Default)[] FloatDefaults =
    [
        (LightMaxMod, 0.6f),
        (MediumMaxMod, 0.9f),
        (UnarmoredBase1, 0.05f),
        (UnarmoredBase2, 0.1f)
    ];

    private readonly FrozenDictionary<string, (int Value, bool Defaulted)> _ints;
    private readonly FrozenDictionary<string, (float Value, bool Defaulted)> _floats;

    /// <summary>Resolves the twelve settings of <paramref name="records" /> once.</summary>
    private MorrowindGameSettings(RecordCollection records)
    {
        var ids = Tes3IdIndex.For(records);
        var index = MorrowindRaceSkinIndex.For(records);
        _ints = IntDefaults.ToFrozenDictionary(entry => entry.Name,
            entry => Setting(ids, index, entry.Name) is { Kind: Tes3GameSettingKind.Int, IntValue: { } value } &&
                     !(value == 0 && entry.Name == BaseArmorSkill)
                ? (value, false)
                : (entry.Default, true),
            StringComparer.Ordinal);
        _floats = FloatDefaults.ToFrozenDictionary(entry => entry.Name,
            entry => Setting(ids, index, entry.Name) is { Kind: Tes3GameSettingKind.Float, FloatValue: { } value }
                ? (value, false)
                : (entry.Default, true),
            StringComparer.Ordinal);
    }

    /// <summary>The settings of <paramref name="records" />, built on first use and kept with the instance.</summary>
    internal static MorrowindGameSettings For(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return Cache.GetValue(records, static r => new MorrowindGameSettings(r));
    }

    /// <summary>
    ///     The INTV of the int setting <paramref name="name" />; its default when it is missing, not an INTV, or (for
    ///     iBaseArmorSkill) 0, with <paramref name="defaulted" /> true. A name outside the eight int settings throws.
    /// </summary>
    internal int Int(string name, out bool defaulted)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_ints.TryGetValue(name, out var setting))
        {
            throw new ArgumentOutOfRangeException(nameof(name), name, "Not an int setting the armor rating reads.");
        }

        defaulted = setting.Defaulted;
        return setting.Value;
    }

    /// <summary>
    ///     The FLTV of the float setting <paramref name="name" />; its default when it is missing or not an FLTV, with
    ///     <paramref name="defaulted" /> true. A name outside the four float settings throws.
    /// </summary>
    internal float Float(string name, out bool defaulted)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_floats.TryGetValue(name, out var setting))
        {
            throw new ArgumentOutOfRangeException(nameof(name), name, "Not a float setting the armor rating reads.");
        }

        defaulted = setting.Defaulted;
        return setting.Value;
    }

    /// <summary>The winning GMST definition's values, or null (no record, a deleted winner, no GMST data).</summary>
    private static Tes3GameSettingData? Setting(Tes3IdIndex ids, MorrowindRaceSkinIndex index, string name)
    {
        return ids.Resolve(name, GameSettingTypes).FormId is { } formId &&
               index.Record(formId)?.Tes3 is { Deleted: false } data
            ? data.GameSetting
            : null;
    }
}
