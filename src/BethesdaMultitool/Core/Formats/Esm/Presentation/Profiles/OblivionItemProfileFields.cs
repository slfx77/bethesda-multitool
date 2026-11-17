using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Utils;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What the WEAP and ARMO profiles read for Oblivion (OB-WEAP-SHOW, 2026-11-17). Until then an Oblivion weapon
///     and armor went through the New Vegas reading of the schema tree: the weapon type came from a DNAM Oblivion
///     does not have (so every weapon read "Hand-to-Hand"), the damage from a "Base Damage" label Oblivion's DATA
///     does not carry (so every weapon read 0), and clip size, shots a second, critical rows, Strength and skill
///     requirements and the armor's Damage Threshold and Resistance were printed for fields Oblivion does not
///     store. Every row here is a field of Oblivion's own layout, as the generated Oblivion schema
///     (OblivionSchema.g.cs, from xEdit's wbDefinitionsTES4.pas) names and orders it:
///     <list type="bullet">
///         <item>
///             WEAP DATA (30 bytes): Type u8 +0 (0 Blade One Hand, 1 Blade Two Hand, 2 Blunt One Hand, 3 Blunt Two
///             Hand, 4 Staff, 5 Bow), 3 unused, Speed f32 +4, Reach f32 +8, Ignores Normal Weapon Resistance u32 +12
///             (a boolean), Value u32 +16, Health u32 +20, Weight f32 +24, Damage u16 +28.
///         </item>
///         <item>
///             ARMO DATA (14 bytes): Armor u16 +0, Value u32 +2, Health u32 +6, Weight f32 +10. The rating is the
///             stored number divided by 100 as the editor shows it (xEdit's wbDiv(100)); not read from Oblivion.exe.
///             The generated schema keeps the stored number, which the Records panel keeps under Advanced. BMDT:
///             Biped Flags u16 +0 (16 slots, <see cref="BipedSlotNames" />), General Flags u8 +2 (bits 0 Hide Rings,
///             1 Hide Amulets, 6 Non-Playable, 7 Heavy armor).
///         </item>
///         <item>
///             The enchantment (both types): ENAM, the ENCH FormID, and ANAM, its points (xEdit's "Capacity", a u16).
///             The schema leaves them to an opaque member (wbEnchantment), so the decoder keeps each as a top-level
///             raw node of its own signature; they are read here little-endian, as DecodedTreeReader reads every raw
///             tail. Both Oblivion masters BMT reads are little-endian, the Xbox 360 one included (its file starts
///             "TES4", not "4SET", so EsmParser.IsBigEndian is false and the record decodes as on PC).
///         </item>
///     </list>
///     Model and icon paths are found by their subrecord signature anywhere in the tree, decoded or raw: ARMO's
///     nested Male / Female model groups leave MODL..MOD4 as top-level raw nodes, while WEAP's Model group decodes.
///     <para>
///         Coded rows (the weapon type, the armor's slots, its general flags and its rating) carry
///         <see cref="RecordDetailEntry.CodeMeaning" /> and <see cref="RecordDetailEntry.CodeText" />: the Records
///         panel shows the meaning and keeps the stored code under Advanced (PanelRowRules); `show` prints the
///         entry's Value ("Blade One Hand", "0x0003 (Head, Hair)", "0x80 (Heavy armor)", "5.75").
///     </para>
/// </summary>
internal static class OblivionItemProfileFields
{
    /// <summary>WEAP DATA Type 0 to 5, named as the Oblivion schema names them.</summary>
    internal static readonly string[] WeaponTypeNames =
    [
        "Blade One Hand", "Blade Two Hand", "Blunt One Hand", "Blunt Two Hand", "Staff", "Bow"
    ];

    /// <summary>ARMO BMDT General Flags, the bits the Oblivion schema names.</summary>
    internal static readonly IReadOnlyDictionary<int, string> ArmorGeneralFlagNames = new Dictionary<int, string>
    {
        [0] = "Hide Rings",
        [1] = "Hide Amulets",
        [6] = "Non-Playable",
        [7] = "Heavy armor"
    };

    /// <summary>
    ///     ARMO / CLOT BMDT Biped Flags bits 0 to 15, as xEdit's wbBipedFlags names them for Oblivion: the schema
    ///     generator's own input, Sample/Reference_Code/TES5Edit/Core/wbDefinitionsTES4.pas lines 1328 to 1346
    ///     (OblivionSchema.g.cs keeps only the reference "wbBipedFlags", not its members). Not read from Oblivion.exe.
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, string> BipedSlotNames = new Dictionary<int, string>
    {
        [0] = "Head",
        [1] = "Hair",
        [2] = "Upper Body",
        [3] = "Lower Body",
        [4] = "Hand",
        [5] = "Foot",
        [6] = "Right Ring",
        [7] = "Left Ring",
        [8] = "Amulet",
        [9] = "Weapon",
        [10] = "Back Weapon",
        [11] = "Side Weapon",
        [12] = "Quiver",
        [13] = "Shield",
        [14] = "Torch",
        [15] = "Tail"
    };

    // A weight shows as stored to two decimals at most: 18.0, 9.8, 15.75 (never rounded to one decimal).
    private const string WeightFormat = "0.0#";

    // Bounds the signature search: a decoded record tree is far smaller (an Oblivion NPC_ has a few hundred nodes).
    private const int MaxVisitedNodes = 4096;

    /// <summary>The WEAP view of one Oblivion weapon: no row of a field Oblivion does not store.</summary>
    internal static RecordDetailModel Weapon(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver)
    {
        var data = TopBySignature(tree, "DATA");
        var type = Int(ChildByLabel(data, "Type"));

        return RecordDetailHelpers.Model("WEAP", formId, editorId, displayName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                WeaponTypeEntry(type)
            ]),
            RecordDetailHelpers.Section("Combat",
            [
                RecordDetailHelpers.Scalar("Damage", Number(ChildByLabel(data, "Damage"))),
                RecordDetailHelpers.Scalar("Speed", Fixed(ChildByLabel(data, "Speed"), "F2")),
                RecordDetailHelpers.Scalar("Reach", Fixed(ChildByLabel(data, "Reach"), "F2")),
                RecordDetailHelpers.Scalar("Ignores Normal Weapon Resistance",
                    YesNo(Int(ChildByLabel(data, "Ignores Normal Weapon Resistance"))))
            ]),
            RecordDetailHelpers.Section("Stats",
            [
                RecordDetailHelpers.Scalar("Weight", Fixed(ChildByLabel(data, "Weight"), WeightFormat)),
                RecordDetailHelpers.Scalar("Value", Number(ChildByLabel(data, "Value"))),
                RecordDetailHelpers.Scalar("Health", Number(ChildByLabel(data, "Health")))
            ]),
            References(tree, resolver),
            RecordDetailHelpers.Section("Presentation",
            [
                RecordDetailHelpers.Scalar("Model", PathBySignature(tree, "MODL")),
                RecordDetailHelpers.Scalar("Inventory Icon", PathBySignature(tree, "ICON"))
            ])
        ]);
    }

    /// <summary>The ARMO view of one Oblivion armor: its rating, BMDT flags, enchantment and models.</summary>
    internal static RecordDetailModel Armor(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver)
    {
        var data = TopBySignature(tree, "DATA");
        var bmdt = TopBySignature(tree, "BMDT");
        var armor = Int(ChildByLabel(data, "Armor"));
        var biped = Int(ChildByLabel(bmdt, "Biped Flags"));
        var general = Int(ChildByLabel(bmdt, "General Flags"));

        return RecordDetailHelpers.Model("ARMO", formId, editorId, displayName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)")
            ]),
            RecordDetailHelpers.Section("Stats",
            [
                ArmorRatingEntry(armor),
                RecordDetailHelpers.Scalar("Weight", Fixed(ChildByLabel(data, "Weight"), WeightFormat)),
                RecordDetailHelpers.Scalar("Value", Number(ChildByLabel(data, "Value"))),
                RecordDetailHelpers.Scalar("Health", Number(ChildByLabel(data, "Health"))),
                FlagsEntry("Biped Flags", biped, 4, BipedSlotNames),
                FlagsEntry("General Flags", general, 2, ArmorGeneralFlagNames)
            ]),
            References(tree, resolver),
            RecordDetailHelpers.Section("Presentation",
            [
                RecordDetailHelpers.Scalar("Male Biped Model", PathBySignature(tree, "MODL")),
                RecordDetailHelpers.Scalar("Male World Model", PathBySignature(tree, "MOD2")),
                RecordDetailHelpers.Scalar("Male Icon", PathBySignature(tree, "ICON")),
                RecordDetailHelpers.Scalar("Female Biped Model", PathBySignature(tree, "MOD3")),
                RecordDetailHelpers.Scalar("Female World Model", PathBySignature(tree, "MOD4")),
                RecordDetailHelpers.Scalar("Female Icon", PathBySignature(tree, "ICO2"))
            ])
        ]);
    }

    /// <summary>"Blade One Hand" .. "Bow" for Type 0 to 5, else "Unknown ({n})".</summary>
    internal static string WeaponTypeText(long type)
    {
        return type >= 0 && type < WeaponTypeNames.Length
            ? WeaponTypeNames[(int)type]
            : "Unknown (" + type.ToString(CultureInfo.InvariantCulture) + ")";
    }

    // The type by name; the panel shows the name and keeps the stored number under Advanced. An unknown type is not
    // marked as coded: its text "Unknown (n)" already is the number.
    private static RecordDetailEntry WeaponTypeEntry(long? type)
    {
        var entry = RecordDetailHelpers.Scalar("Type", type is { } value ? WeaponTypeText(value) : null);
        return type is >= 0 and < 6
            ? entry with
            {
                CodeMeaning = entry.Value,
                CodeText = type.Value.ToString(CultureInfo.InvariantCulture)
            }
            : entry;
    }

    // The rating as the editor shows it (stored / 100, two decimals; not read from Oblivion.exe); the stored number
    // goes under Advanced.
    private static RecordDetailEntry ArmorRatingEntry(long? stored)
    {
        if (stored is not { } value)
        {
            return RecordDetailHelpers.Scalar("Armor Rating", null);
        }

        var rating = (value / 100m).ToString("F2", CultureInfo.InvariantCulture);
        return RecordDetailHelpers.Scalar("Armor Rating", rating) with
        {
            CodeMeaning = rating,
            CodeText = value.ToString(CultureInfo.InvariantCulture)
        };
    }

    // "0x{code} ({names})" for `show`; the panel shows the names and keeps "0x{code}" under Advanced. A zero value is
    // hex only (the panel moves a hex-only Flags row to Advanced on its own).
    private static RecordDetailEntry FlagsEntry(
        string label, long? value, int hexDigits, IReadOnlyDictionary<int, string> names)
    {
        if (value is not { } bits)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var hex = "0x" + bits.ToString("X" + hexDigits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
        var set = SetBitNames(bits, names);
        return set is null
            ? RecordDetailHelpers.Scalar(label, hex)
            : RecordDetailHelpers.Scalar(label, $"{hex} ({set})") with { CodeMeaning = set, CodeText = hex };
    }

    // Script (SCRI), Enchantment (ENAM) and Enchantment Points (ANAM): absent subrecords give no row.
    private static RecordDetailSection References(IReadOnlyList<DecodedNode> tree, FormIdResolver resolver)
    {
        var enchantment = Bytes(TopBySignature(tree, "ENAM")) is { Length: 4 } enam
            ? BinaryPrimitives.ReadUInt32LittleEndian(enam)
            : 0u;
        var points = Bytes(TopBySignature(tree, "ANAM")) is { Length: 2 } anam
            ? BinaryPrimitives.ReadUInt16LittleEndian(anam).ToString(CultureInfo.InvariantCulture)
            : null;

        return RecordDetailHelpers.Section("References",
        [
            RecordDetailHelpers.Link("Script", FormId(TopBySignature(tree, "SCRI")), resolver),
            RecordDetailHelpers.Link("Enchantment", enchantment != 0 ? enchantment : null, resolver),
            RecordDetailHelpers.Scalar("Enchantment Points", points)
        ]);
    }

    private static string? Number(DecodedNode? node)
    {
        return Int(node)?.ToString(CultureInfo.InvariantCulture);
    }

    private static string? Fixed(DecodedNode? node, string format)
    {
        return Float(node)?.ToString(format, CultureInfo.InvariantCulture);
    }

    // The u32 boolean of WEAP DATA +12: 0 No, 1 Yes, anything else the stored number.
    private static string? YesNo(long? value)
    {
        return value switch
        {
            null => null,
            0 => "No",
            1 => "Yes",
            _ => value.Value.ToString(CultureInfo.InvariantCulture)
        };
    }

    // The set bits in ascending order, each its name or "bit {n}", joined by ", "; null when no bit is set.
    private static string? SetBitNames(long value, IReadOnlyDictionary<int, string> names)
    {
        var bits = new List<string>();
        for (var bit = 0; bit < 32; bit++)
        {
            if ((value & (1L << bit)) != 0)
            {
                bits.Add(names.TryGetValue(bit, out var name)
                    ? name
                    : "bit " + bit.ToString(CultureInfo.InvariantCulture));
            }
        }

        return bits.Count == 0 ? null : string.Join(", ", bits);
    }

    // The first node anywhere in the tree whose subrecord signature is the given one, read as a path: a decoded
    // string, or the null-terminated bytes of a raw node. Breadth-first, bounded by MaxVisitedNodes.
    private static string? PathBySignature(IReadOnlyList<DecodedNode> tree, string signature)
    {
        var queue = new Queue<DecodedNode>(tree);
        var visited = 0;
        while (queue.Count > 0 && visited++ < MaxVisitedNodes)
        {
            var node = queue.Dequeue();
            if (node.Signature == signature)
            {
                var path = Str(node) ??
                           (Bytes(node) is { Length: > 0 } raw ? EsmStringUtils.ReadNullTermString(raw) : null);
                return string.IsNullOrEmpty(path) ? null : path;
            }

            foreach (var child in node.Children)
            {
                queue.Enqueue(child);
            }
        }

        return null;
    }
}
