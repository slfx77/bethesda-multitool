using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Utils;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What the WEAP and ARMO profiles read for Skyrim: the original, Special Edition and Xbox 360 masters, one game
///     value (SK-VIEWS-2, 2026-11-30). Until then a Skyrim weapon and armor went through the New Vegas reading of the
///     schema tree, which looks for labels Skyrim's schema does not use: every weapon showed Damage 0 (DATA "Base
///     Damage"; Skyrim's is "Damage"), Attack Speed 1.00 (DNAM "Animation Multiplier"; Skyrim's is "Speed"), Min and
///     Max Range 0.0 ("Min Range" and "Max Range"; Skyrim's are "Range Min" and "Range Max"), Critical Damage 0 and a
///     Critical Chance Multiplier of x1 (CRDT "Critical Damage" and "Crit % Mult"; Skyrim's are "Damage" and "% Mult"),
///     a type by New Vegas's names and rows of fields Skyrim does not store (Health, Clip Size, Shots / Sec, DPS,
///     Strength and Skill Requirement, Ammo, Projectile); every armor showed Damage Threshold 0.0 and Damage Resistance
///     0 (DNAM "DT" and "DR"; Skyrim's DNAM is the armor rating), Health 0, Biped Flags 0x00000000 (from a BMDT Skyrim
///     does not store), no armor type, rating or armature. Every row here is a field of Skyrim's own
///     layout as the generated schema (SkyrimSchema.g.cs, from xEdit's wbDefinitionsTES5.pas) names it, read in the
///     record's byte order:
///     <list type="bullet">
///         <item>
///             WEAP DATA (10 bytes in all 2,484 weapons of each master): Value u32 +0, Weight f32 +4, Damage u16 +8.
///             DNAM (100 bytes): Animation Type u8 +0 by xEdit's wbWeaponAnimTypeEnum (types 1 to 7 agree with the
///             sheathe mounts TESV's WeaponUtils::GetWeaponBoneName gives them, skyrim-original.md), Speed f32 +4,
///             Reach f32 +8, Flags u16 +12 (little-endian on the Xbox 360 master: SkyrimFixedLeFields), Range Min f32
///             +28, Range Max f32 +32, Skill s32 +76 by xEdit's wbSkillEnum (6 One Handed to 23 Enchanting, -1 None),
///             Stagger f32 +96. CRDT: Damage u16 +0, % Mult f32 +4, and the Effect FormID at +12 in the original's and
///             the Xbox 360 master's 16 bytes, at +16 in Special Edition's 24 (xEdit's IsSSE layout; no retail weapon
///             stores one). EITM the enchantment, EAMT its amount (u16), CNAM the template, ETYP the equipment slot.
///         </item>
///         <item>
///             ARMO DATA (8 bytes): Value s32 +0, Weight f32 +4. DNAM: the armor rating as stored, which the editor
///             shows divided by 100 (xEdit's wbDiv(100); not read from TESV.exe): 2,762 of 2,762 are multiples of 100.
///             The Xbox 360 master stores it as a big-endian u16 at +0 with bytes 2 and 3 zero (2,762 of 2,762 equal
///             the PC rating read so; read as the schema's s32, the 1,900 nonzero ones are 65,536 times too large),
///             so a big-endian record reads the u16. BODT (the original and Xbox 360 masters; 12 bytes, 9 PC armors 8)
///             or BOD2 (Special Edition, 8 bytes): the biped slots u32 +0 by xEdit's wbBipedObjectFlags, BODT's
///             general flags u8 +4, and the armor type u32 (BODT +8, BOD2 +4; 0 Light Armor, 1 Heavy Armor, 2
///             Clothing). The decoder keeps the BODT/BOD2 union raw, so it is read here in the record's byte order
///             (<see cref="SkyrimRecordByteOrder" />). RNAM the race, TNAM the template armor, EITM the enchantment,
///             each MODL an armature (ARMA), MOD2 and MOD4 the male and female world models.
///         </item>
///     </list>
///     Measured on the three masters by SK-VIEWS-2's read-only scripts (measure/analyze.txt). Not shown: a weapon's
///     Flags2, On Hit, sight, VATS, rumble and resist fields, keywords and description; an armor's keywords,
///     description, icons and sounds.
///     <para>
///         Coded rows (a weapon's type, skill and flags, an armor's type, slots, general flags and rating) carry
///         <see cref="RecordDetailEntry.CodeMeaning" /> and <see cref="RecordDetailEntry.CodeText" />: the Records
///         panel shows the meaning and keeps the stored code under Advanced; `show` prints the entry's Value.
///     </para>
/// </summary>
internal static class SkyrimItemProfileFields
{
    /// <summary>WEAP DNAM Animation Type 0 to 9, as xEdit's wbWeaponAnimTypeEnum names them for Skyrim.</summary>
    internal static readonly string[] WeaponTypeNames =
    [
        "HandToHandMelee", "OneHandSword", "OneHandDagger", "OneHandAxe", "OneHandMace", "TwoHandSword",
        "TwoHandAxe", "Bow", "Staff", "Crossbow"
    ];

    /// <summary>WEAP DNAM Skill: xEdit's wbSkillEnum names for 6 to 23 (the skills' actor values) and -1.</summary>
    internal static readonly IReadOnlyDictionary<long, string> SkillNames = new Dictionary<long, string>
    {
        [-1] = "None",
        [6] = "One Handed",
        [7] = "Two Handed",
        [8] = "Archery",
        [9] = "Block",
        [10] = "Smithing",
        [11] = "Heavy Armor",
        [12] = "Light Armor",
        [13] = "Pickpocket",
        [14] = "Lockpicking",
        [15] = "Sneak",
        [16] = "Alchemy",
        [17] = "Speech",
        [18] = "Alteration",
        [19] = "Conjuration",
        [20] = "Destruction",
        [21] = "Illusion",
        [22] = "Restoration",
        [23] = "Enchanting"
    };

    /// <summary>WEAP DNAM Flags, the eight bits the Skyrim schema names (xEdit marks five of them unused).</summary>
    internal static readonly IReadOnlyDictionary<int, string> WeaponFlagNames = new Dictionary<int, string>
    {
        [0] = "Ignores Normal Weapon Resistance",
        [1] = "Automatic (unused)",
        [2] = "Has Scope (unused)",
        [3] = "Can't Drop",
        [4] = "Hide Backpack (unused)",
        [5] = "Embedded Weapon (unused)",
        [6] = "Don't Use 1st Person IS Anim (unused)",
        [7] = "Non-playable"
    };

    /// <summary>ARMO BODT/BOD2 Armor Type 0 to 2 (xEdit's wbArmorTypeEnum).</summary>
    internal static readonly string[] ArmorTypeNames = ["Light Armor", "Heavy Armor", "Clothing"];

    /// <summary>
    ///     BODT/BOD2 biped slots, bits 0 to 31 as xEdit's wbBipedObjectFlags names them for Skyrim
    ///     (wbDefinitionsTES5.pas, the generator's input; SkyrimSchema.g.cs keeps only the reference). Not read from
    ///     TESV.exe.
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, string> BipedSlotNames = BuildBipedSlotNames();

    /// <summary>BODT General Flags: the two bits xEdit names (its other six are "Unknown").</summary>
    internal static readonly IReadOnlyDictionary<int, string> ArmorGeneralFlagNames = new Dictionary<int, string>
    {
        [0] = "(ARMA)Modulates Voice",
        [4] = "(ARMO)Non-Playable"
    };

    // A weight shows as stored to two decimals at most: 9.0, 0.5, 2.75 (never rounded to one decimal).
    private const string WeightFormat = "0.0#";

    /// <summary>The WEAP view of one Skyrim weapon: no row of a field Skyrim does not store.</summary>
    internal static RecordDetailModel Weapon(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver, bool bigEndian)
    {
        var data = TopBySignature(tree, "DATA");
        var dnam = TopBySignature(tree, "DNAM");
        var crdt = TopBySignature(tree, "CRDT");
        var criticalMultiplier = Float(ChildByLabel(crdt, "% Mult")) is { } multiplier
            ? FormattableString.Invariant($"x{multiplier:R}")
            : null;

        return RecordDetailHelpers.Model("WEAP", formId, editorId, displayName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                NamedEntry("Type", Int(ChildByLabel(dnam, "Animation Type")), WeaponTypeName),
                NamedEntry("Skill", Int(ChildByLabel(dnam, "Skill")), SkillName),
                Fallout4PackageTopicFields.Reference("Equipment Type",
                    Fallout4PackageTopicFields.StoredFormId(TopBySignature(tree, "ETYP")), resolver),
                Fallout4PackageTopicFields.Reference("Template",
                    Fallout4PackageTopicFields.StoredFormId(TopBySignature(tree, "CNAM")), resolver)
            ]),
            RecordDetailHelpers.Section("Combat",
            [
                RecordDetailHelpers.Scalar("Damage", Fallout4PackageTopicFields.Number(ChildByLabel(data, "Damage"))),
                RecordDetailHelpers.Scalar("Speed", Fixed(ChildByLabel(dnam, "Speed"), "F2")),
                RecordDetailHelpers.Scalar("Reach", Fixed(ChildByLabel(dnam, "Reach"), "F2")),
                RecordDetailHelpers.Scalar("Range Min", Fixed(ChildByLabel(dnam, "Range Min"), "F1")),
                RecordDetailHelpers.Scalar("Range Max", Fixed(ChildByLabel(dnam, "Range Max"), "F1")),
                RecordDetailHelpers.Scalar("Stagger", Fixed(ChildByLabel(dnam, "Stagger"), "F2")),
                RecordDetailHelpers.Scalar("Critical Damage",
                    Fallout4PackageTopicFields.Number(ChildByLabel(crdt, "Damage"))),
                RecordDetailHelpers.Scalar("Critical % Mult", criticalMultiplier),
                RecordDetailHelpers.Link("Critical Effect", CriticalEffect(crdt, bigEndian), resolver),
                Fallout4PackageTopicFields.FlagsEntry("Flags", Int(ChildByLabel(dnam, "Flags")), 4, WeaponFlagNames)
            ]),
            RecordDetailHelpers.Section("Stats",
            [
                RecordDetailHelpers.Scalar("Weight", Fixed(ChildByLabel(data, "Weight"), WeightFormat)),
                RecordDetailHelpers.Scalar("Value", Fallout4PackageTopicFields.Number(ChildByLabel(data, "Value")))
            ]),
            RecordDetailHelpers.Section("References",
            [
                .. Enchantment(tree, resolver, bigEndian),
                RecordDetailHelpers.Link("Impact Data Set", FormId(TopBySignature(tree, "INAM")), resolver)
            ]),
            RecordDetailHelpers.Section("Presentation",
            [
                RecordDetailHelpers.Scalar("Model", Str(ChildByLabel(TopByLabel(tree, "Model"), "Model FileName"))),
                SoundLink("Pick Up Sound", tree, "YNAM", resolver),
                SoundLink("Put Down Sound", tree, "ZNAM", resolver),
                SoundLink("Attack Sound", tree, "SNAM", resolver),
                SoundLink("Attack Sound 2D", tree, "XNAM", resolver),
                SoundLink("Attack Loop Sound", tree, "NAM7", resolver),
                SoundLink("Attack Fail Sound", tree, "TNAM", resolver),
                SoundLink("Idle Sound", tree, "UNAM", resolver),
                SoundLink("Equip Sound", tree, "NAM9", resolver),
                SoundLink("Unequip Sound", tree, "NAM8", resolver)
            ])
        ]);
    }

    /// <summary>The ARMO view of one Skyrim armor: its rating, type, slots, armatures and models.</summary>
    internal static RecordDetailModel Armor(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver, bool bigEndian)
    {
        var data = TopBySignature(tree, "DATA");
        var body = BodyTemplate(tree, bigEndian);
        // Every MODL armature, from each "Armature" array the walk made (one per run of consecutive MODLs).
        var armatures = tree.Where(node => node.Label == "Armature")
            .SelectMany(node => node.Children)
            .Select(node => node.RawValue as uint?)
            .Where(id => id is not null)
            .Select(id => RecordDetailHelpers.ListLinkItem(id!.Value, resolver))
            .ToList();

        return RecordDetailHelpers.Model("ARMO", formId, editorId, displayName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                NamedEntry("Armor Type", body.ArmorType, ArmorTypeName),
                Fallout4PackageTopicFields.Reference("Equipment Type",
                    Fallout4PackageTopicFields.StoredFormId(TopBySignature(tree, "ETYP")), resolver),
                Fallout4PackageTopicFields.Reference("Race",
                    Fallout4PackageTopicFields.StoredFormId(TopBySignature(tree, "RNAM")), resolver),
                Fallout4PackageTopicFields.Reference("Template Armor",
                    Fallout4PackageTopicFields.StoredFormId(TopBySignature(tree, "TNAM")), resolver)
            ]),
            RecordDetailHelpers.Section("Stats",
            [
                ArmorRatingEntry(StoredArmorRating(TopBySignature(tree, "DNAM"), bigEndian)),
                RecordDetailHelpers.Scalar("Weight", Fixed(ChildByLabel(data, "Weight"), WeightFormat)),
                RecordDetailHelpers.Scalar("Value", Fallout4PackageTopicFields.Number(ChildByLabel(data, "Value"))),
                Fallout4PackageTopicFields.FlagsEntry("Biped Slots", body.Slots, 8, BipedSlotNames),
                Fallout4PackageTopicFields.FlagsEntry("General Flags", body.GeneralFlags, 2, ArmorGeneralFlagNames)
            ]),
            RecordDetailHelpers.Section("References", Enchantment(tree, resolver, bigEndian)),
            RecordDetailHelpers.ListSection("Armatures", armatures),
            RecordDetailHelpers.Section("Presentation",
            [
                RecordDetailHelpers.Scalar("Male World Model", RawPath(TopBySignature(tree, "MOD2"))),
                RecordDetailHelpers.Scalar("Female World Model", RawPath(TopBySignature(tree, "MOD4")))
            ])
        ]);
    }

    /// <summary>
    ///     The armor rating as stored: the DNAM s32 of a little-endian record; of a big-endian (Xbox 360) one the
    ///     big-endian u16 at +0 (the high half of the s32 the decoder read). Null when DNAM is absent or undecoded.
    /// </summary>
    internal static long? StoredArmorRating(DecodedNode? dnam, bool bigEndian)
    {
        if (Int(dnam) is not { } value)
        {
            return null;
        }

        return bigEndian ? unchecked((uint)(int)value) >> 16 : value;
    }

    /// <summary>"OneHandSword" .. "Crossbow" for type 0 to 9, else null.</summary>
    internal static string? WeaponTypeName(long type)
    {
        return type >= 0 && type < WeaponTypeNames.Length ? WeaponTypeNames[(int)type] : null;
    }

    /// <summary>The skill's name (6 to 23 and -1), else null.</summary>
    internal static string? SkillName(long skill)
    {
        return SkillNames.GetValueOrDefault(skill);
    }

    /// <summary>"Light Armor", "Heavy Armor" or "Clothing" for 0 to 2, else null.</summary>
    internal static string? ArmorTypeName(long type)
    {
        return type >= 0 && type < ArmorTypeNames.Length ? ArmorTypeNames[(int)type] : null;
    }

    // A coded value by its name, the stored number under Advanced; an unnamed value reads "Unknown (n)", uncoded.
    private static RecordDetailEntry NamedEntry(string label, long? value, Func<long, string?> name)
    {
        if (value is not { } code)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var number = code.ToString(CultureInfo.InvariantCulture);
        return name(code) is { } meaning
            ? RecordDetailHelpers.Scalar(label, meaning) with { CodeMeaning = meaning, CodeText = number }
            : RecordDetailHelpers.Scalar(label, "Unknown (" + number + ")");
    }

    // The rating as the editor shows it (stored / 100; not read from TESV.exe), the stored number under Advanced.
    private static RecordDetailEntry ArmorRatingEntry(long? stored)
    {
        if (stored is not { } value)
        {
            return RecordDetailHelpers.Scalar("Armor Rating", null);
        }

        var rating = (value / 100m).ToString("0.##", CultureInfo.InvariantCulture);
        return RecordDetailHelpers.Scalar("Armor Rating", rating) with
        {
            CodeMeaning = rating,
            CodeText = value.ToString(CultureInfo.InvariantCulture)
        };
    }

    // BOD2 (slots u32 +0, armor type u32 +4) or BODT (slots u32 +0, general flags u8 +4, 3 unused, armor type u32 +8,
    // absent from an 8-byte BODT), kept raw by the decoder and read in the record's byte order.
    private static (long? Slots, long? GeneralFlags, long? ArmorType) BodyTemplate(
        IReadOnlyList<DecodedNode> tree, bool bigEndian)
    {
        if (Bytes(TopBySignature(tree, "BOD2")) is { } bod2)
        {
            return (SkyrimRecordByteOrder.U32(bod2, 0, bigEndian), null, SkyrimRecordByteOrder.U32(bod2, 4, bigEndian));
        }

        if (Bytes(TopBySignature(tree, "BODT")) is { } bodt)
        {
            return (SkyrimRecordByteOrder.U32(bodt, 0, bigEndian), bodt.Length > 4 ? bodt[4] : (long?)null,
                SkyrimRecordByteOrder.U32(bodt, 8, bigEndian));
        }

        return (null, null, null);
    }

    // EITM (a top-level raw node: the schema's wbEnchantment is opaque) and EAMT, its amount, in the record's byte
    // order. No subrecord, no row.
    private static IEnumerable<RecordDetailEntry> Enchantment(
        IReadOnlyList<DecodedNode> tree, FormIdResolver resolver, bool bigEndian)
    {
        var enchantment = Bytes(TopBySignature(tree, "EITM")) is { Length: 4 } eitm
            ? SkyrimRecordByteOrder.U32(eitm, 0, bigEndian)
            : null;
        var amount = Bytes(TopBySignature(tree, "EAMT")) is { Length: 2 } eamt
            ? SkyrimRecordByteOrder.U16(eamt, 0, bigEndian)?.ToString(CultureInfo.InvariantCulture)
            : null;
        return
        [
            Fallout4PackageTopicFields.Reference("Enchantment", enchantment, resolver),
            RecordDetailHelpers.Scalar("Enchantment Amount", amount)
        ];
    }

    // CRDT's Effect: the decoder stops at the schema's IsSSE member (+9), so the FormID sits in the raw tail, 3 bytes
    // in (the 16-byte CRDT of the original and Xbox 360 masters, Effect at +12) or 7 (Special Edition's 24 bytes, +16).
    // A zero Effect gives no row (no retail weapon stores another).
    private static uint? CriticalEffect(DecodedNode? crdt, bool bigEndian)
    {
        var tail = Bytes(crdt?.Children.FirstOrDefault(child => child.IsRaw));
        var effect = tail?.Length switch
        {
            7 => SkyrimRecordByteOrder.U32(tail, 3, bigEndian),
            15 => SkyrimRecordByteOrder.U32(tail, 7, bigEndian),
            _ => null
        };
        return effect is 0 ? null : effect;
    }

    private static RecordDetailEntry SoundLink(
        string label, IReadOnlyList<DecodedNode> tree, string signature, FormIdResolver resolver)
    {
        return RecordDetailHelpers.Link(label, FormId(TopBySignature(tree, signature)), resolver);
    }

    // A model path kept as a top-level raw node (the generator does not descend ARMO's Male and Female groups).
    private static string? RawPath(DecodedNode? node)
    {
        return Bytes(node) is { Length: > 0 } raw && EsmStringUtils.ReadNullTermString(raw) is { Length: > 0 } path
            ? path
            : null;
    }

    private static string? Fixed(DecodedNode? node, string format)
    {
        return Float(node)?.ToString(format, CultureInfo.InvariantCulture);
    }

    private static Dictionary<int, string> BuildBipedSlotNames()
    {
        string[] named =
        [
            "Head", "Hair", "Body", "Hands", "Forearms", "Amulet", "Ring", "Feet", "Calves", "Shield", "Tail",
            "LongHair", "Circlet", "Ears"
        ];
        var names = new Dictionary<int, string>();
        for (var bit = 0; bit < 32; bit++)
        {
            var name = bit switch
            {
                < 14 => named[bit],
                20 => "DecapitateHead",
                21 => "Decapitate",
                31 => "FX01",
                _ => "Unnamed"
            };
            names[bit] = (30 + bit).ToString(CultureInfo.InvariantCulture) + " - " + name;
        }

        return names;
    }
}
