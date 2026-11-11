using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What the QUST, WEAP, ARMO and NPC_ profiles read for Fallout 4 and Fallout 76 (FO4-PROFILES, 2026-10-29;
///     docs/formats/fallout4-record-profiles-20261029.md). Fallout 4 meanings were read in the 1.10.155 symbol exe
///     (A) and, where stated, transferred to the 1.11.240 Steam exe (B). Fallout 76 has no executable here, so it
///     takes Fallout 4's reading only where its stored layout is measured unchanged (the three 12-byte DNAM quests,
///     ARMO DATA and FNAM, NPC_ ACBS, WEAP CRDT) and otherwise shows what is stored. Row names are the Fallout 4
///     schema's; a flag bit or enum value is named only where the PDB reads it, anything else is shown raw.
///     <para>
///         QUST: TESQuest::Load copies the 12-byte DNAM into QUEST_DATA as u16 flags +0, u8 priority +2, f32 delay +4
///         and u8 type +8 (A 0x1405D5025, B 0x14066928B); a legacy 12-byte DATA takes flags as the zero-extended
///         byte +0, priority +1, delay +4 and type +8 (A 0x1405D5145, B 0x140668E4A; on 0 retail records). The flag
///         names are those of A's accessors (bits 0 to 8 and 10 to 15; bit 9 has none), the types QUEST_TYPE 0 to 10.
///     </para>
///     <para>
///         DAMA: BGSTypedFormValuePair::Load (A 0x1401556AA..0x1401557AA) clears the list, then reads size / 8
///         entries of (u32 DMGT FormID, u32 value) from form version 94, skipping FormID 0 and ignoring a remainder.
///         Fallout 76 stores 12-byte entries (Measured; engine meaning not read), so it shows the stored bytes.
///     </para>
///     <para>
///         NPC_: TESActorBaseData::GetLevel (A 0x1401497E0, B 0x14030A7E0) returns the stored level unless ACBS flag
///         bit 7 is set; then trunc(level x 0.001 x the player's level), raised to a nonzero minimum, else capped at
///         a nonzero maximum. TESActorBaseData::GetTemplateForm (A 0x140148880) gives template-use flag n the TPTA
///         entry n when that is nonzero, else TPLT; TESNPC::Load copies TPTA's 13 FormIDs in order (A
///         0x1405AF79E..0x1405AF7FA). CopyFromTemplateForms (TESNPC slot 115) runs when GetUsesTemplate (A
///         0x140148A80: a nonzero flag word and TPLT or any TPTA entry) holds and the copied bit 15 is clear, and
///         copies, under Traits (bit 0), the female bit, race and voice, and under Stats (bit 1), the level, the PC
///         level multiplier bit, the minimum and the maximum. The effective level of a templated NPC is not
///         resolved here (leveled lists decide it at run time): the profile names the rows the template replaces.
///     </para>
/// </summary>
internal static class Fallout4ProfileFields
{
    /// <summary>TESQuest accessor bits in A (QEnabled .. QHasDialogueData), labeled by the Fallout 4 schema.</summary>
    internal static readonly IReadOnlyDictionary<int, string> QuestFlagNames = new Dictionary<int, string>
    {
        [0] = "Start Game Enabled",
        [1] = "Completed",
        [2] = "Add Idle topic to Hello",
        [3] = "Allow repeated stages",
        [4] = "Starts Enabled",
        [5] = "Displayed In HUD",
        [6] = "Failed",
        [7] = "Stage Wait",
        [8] = "Run Once",
        [10] = "Warn on alias fill failure",
        [11] = "Active",
        [12] = "Repeats Conditions",
        [13] = "Keep Instance",
        [14] = "Want Dormant",
        [15] = "Has Dialogue Data"
    };

    /// <summary>
    ///     QUEST_TYPE 0 (QTYPE_NONE) to 10 (QTYPE_DLC03) in the PDB's order, labeled by the Fallout 4 schema.
    /// </summary>
    internal static readonly string[] QuestTypeNames =
    [
        "None", "Main Quest", "Brotherhood of Steel", "Institute", "Minutemen", "Railroad", "Miscellaneous",
        "Side Quests", "DLC01", "DLC02", "DLC03"
    ];

    /// <summary>
    ///     WEAPON_TYPE 0 (WEAPON_HAND_TO_HAND) to 11 (WEAPON_MINE) in the PDB's order (12 is WEAPON_TYPE_COUNT),
    ///     labeled by the Fallout 4 schema's "Animation Type" names. InstanceData's eType (+0x137) is that enum by
    ///     name, as the quest type and the template-use flags are theirs; CalculateAttackDamage compares it with 9,
    ///     WEAPON_GUN.
    /// </summary>
    internal static readonly string[] WeaponTypeNames =
    [
        "HandToHandMelee", "OneHandSword", "OneHandDagger", "OneHandAxe", "OneHandMace", "TwoHandSword",
        "TwoHandAxe", "Bow", "Staff", "Gun", "Grenade", "Mine"
    ];

    /// <summary>TESActorBaseData::TEMPLATE_USE_FLAG (PDB enum): bits 0 to 12 and 15.</summary>
    internal static readonly IReadOnlyDictionary<int, string> TemplateUseNames = new Dictionary<int, string>
    {
        [0] = "Traits",
        [1] = "Stats",
        [2] = "Factions",
        [3] = "Spells",
        [4] = "AI Data",
        [5] = "AI Packages",
        [6] = "Unused",
        [7] = "Base Data",
        [8] = "Inventory",
        [9] = "Script",
        [10] = "AI Def Pack List",
        [11] = "Attack Data",
        [12] = "Keywords",
        [15] = "Copied"
    };

    private const int TemplateActorCount = 13;

    internal static bool Applies(BethesdaGame game)
    {
        return game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76;
    }

    /// <summary>
    ///     R1. The QUST general data. Walks the top-level DNAM and DATA nodes in stream order and keeps the last one
    ///     that applies (TESQuest::Load's chunk loop overwrites QUEST_DATA; 0 retail records carry both, so the order
    ///     is Inferred). Decoded is null when the winning node is a layout BMT does not decode (every Fallout 76
    ///     DATA); Stored then holds that node.
    /// </summary>
    internal static (QuestGeneral? Decoded, DecodedNode? Stored) ReadQuestGeneral(
        IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        QuestGeneral? decoded = null;
        DecodedNode? stored = null;
        foreach (var node in tree)
        {
            if (node.Signature is not ("DNAM" or "DATA"))
            {
                continue;
            }

            var bytes = Bytes(node);
            if (game == BethesdaGame.Fallout4 && node.Signature == "DNAM" && node.Children.Count > 0)
            {
                decoded = new QuestGeneral(
                    Int(ChildByLabel(node, "Flags")),
                    Int(ChildByLabel(node, "Priority")),
                    Float(ChildByLabel(node, "Delay Time")),
                    Int(ChildByLabel(node, "Type")));
                stored = null;
            }
            else if (game == BethesdaGame.Fallout4 && node.Signature == "DATA" && bytes is { Length: >= 9 })
            {
                decoded = new QuestGeneral(bytes[0], bytes[1], ReadFloat(bytes, 4), bytes[8]);
                stored = null;
            }
            else if (game == BethesdaGame.Fallout76 && node.Signature == "DNAM" && bytes is { Length: 12 })
            {
                decoded = new QuestGeneral(
                    U16(bytes, 0), bytes[2], ReadFloat(bytes, 4), bytes[8]);
                stored = null;
            }
            else
            {
                decoded = null;
                stored = node;
            }
        }

        return (decoded, stored);
    }

    /// <summary>
    ///     R2. "0x{value}" in <paramref name="hexDigits" /> digits, then, when <paramref name="names" /> is given and
    ///     the value is nonzero, the set bits in ascending order, each its name or "bit {n}".
    /// </summary>
    internal static string FormatFlags(ulong value, int hexDigits, IReadOnlyDictionary<int, string>? names)
    {
        var hex = "0x" + value.ToString("X" + hexDigits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
        if (names is null || value == 0)
        {
            return hex;
        }

        var bits = new List<string>();
        for (var bit = 0; bit < 64; bit++)
        {
            if ((value & (1UL << bit)) != 0)
            {
                bits.Add(names.TryGetValue(bit, out var name)
                    ? name
                    : "bit " + bit.ToString(CultureInfo.InvariantCulture));
            }
        }

        return $"{hex} ({string.Join(", ", bits)})";
    }

    /// <summary>
    ///     R3. Fallout 4: "{name} ({n})" for a QUEST_TYPE member, else the number; Fallout 76: the number.
    /// </summary>
    internal static string QuestTypeText(long type, BethesdaGame game)
    {
        var number = type.ToString(CultureInfo.InvariantCulture);
        return game == BethesdaGame.Fallout4 && type >= 0 && type < QuestTypeNames.Length
            ? $"{QuestTypeNames[(int)type]} ({number})"
            : number;
    }

    /// <summary>
    ///     R5. Fallout 4: "{name} ({n})" for a WEAPON_TYPE member (0 to 11), else the number.
    /// </summary>
    internal static string WeaponTypeText(long type)
    {
        var number = type.ToString(CultureInfo.InvariantCulture);
        return type >= 0 && type < WeaponTypeNames.Length ? $"{WeaponTypeNames[(int)type]} ({number})" : number;
    }

    /// <summary>
    ///     R9. What a node stores, for a layout BMT does not decode. A raw node gives "{Signature}, {n} bytes: {hex}".
    ///     A node the schema decoded as a struct (Fallout 76 WEAP DNAM) no longer holds its bytes, so it gives
    ///     "{Signature}, schema fields: " and every field as "label = value" in stream order (integers and floats
    ///     as stored, uint values in hex, nested structs in braces, a raw tail in hex), with no engine meaning
    ///     claimed. The decoder boxes FormIDs and localized string ids as uint, so both print in hex; the only
    ///     caller, the Fallout 76 WEAP DNAM, holds no localized string.
    /// </summary>
    internal static string? FormatStored(DecodedNode? node)
    {
        if (node is null)
        {
            return null;
        }

        var name = node.Signature ?? node.Label;
        if (Bytes(node) is { } bytes)
        {
            return $"{name}, {bytes.Length.ToString(CultureInfo.InvariantCulture)} bytes: {Convert.ToHexString(bytes)}";
        }

        return node.Children.Count > 0
            ? $"{name}, schema fields: {string.Join("; ", node.Children.Select(StoredField))}"
            : null;
    }

    /// <summary>
    ///     R8. Fallout 4: the last top-level DAMA (each chunk's load clears the list first) as 8-byte (DMGT FormID,
    ///     u32 value) entries, FormID 0 skipped, a remainder ignored, as a "Damage Types" list. Fallout 76: an empty
    ///     section, and <paramref name="stored" /> is the "Damage Types (stored)" row the caller adds to its Combat
    ///     or Stats section. The row's value is null (so the section drops it) for Fallout 4 or without a DAMA.
    /// </summary>
    internal static RecordDetailSection DamageTypes(
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, FormIdResolver resolver, out RecordDetailEntry stored)
    {
        var dama = tree.LastOrDefault(n => n.Signature == "DAMA");
        stored = RecordDetailHelpers.Scalar("Damage Types (stored)",
            game == BethesdaGame.Fallout4 ? null : FormatStored(dama));
        if (dama is null || game != BethesdaGame.Fallout4)
        {
            return RecordDetailHelpers.ListSection("Damage Types", []);
        }

        var items = new List<RecordDetailListItem>();
        var data = Bytes(dama);
        var count = data is null ? 0 : data.Length / 8;
        for (var i = 0; i < count; i++)
        {
            if (ReadU32(data, 8 * i) is not { } damageType || damageType == 0 ||
                ReadU32(data, (8 * i) + 4) is not { } value)
            {
                continue;
            }

            items.Add(new RecordDetailListItem
            {
                Label = resolver.GetBestNameWithRefChain(damageType) ?? $"0x{damageType:X8}",
                Value = value.ToString(CultureInfo.InvariantCulture),
                LinkedFormId = damageType
            });
        }

        return RecordDetailHelpers.ListSection("Damage Types", items);
    }

    /// <summary>
    ///     R7. The level rows. Flag bit 7 clear (or no complete ACBS): "Level". Fallout 4 with bit 7: the stored
    ///     multiplier (encoded / 1000, GetLevel's 0.001), the encoded value, the minimum and the maximum. Fallout 76
    ///     with bit 7: the encoded value, the minimum and the maximum (its scale is not read).
    /// </summary>
    internal static IEnumerable<RecordDetailEntry> ActorLevel(
        BethesdaGame game, uint? flags, long? level, long? minimum, long? maximum)
    {
        if (flags is null || (flags.Value & 0x80) == 0)
        {
            return [RecordDetailHelpers.Scalar("Level", level?.ToString(CultureInfo.InvariantCulture) ?? "(unknown)")];
        }

        ushort? encoded = level is >= 0 and <= ushort.MaxValue ? (ushort)level.Value : null;
        var rows = new List<RecordDetailEntry>();
        if (game == BethesdaGame.Fallout4)
        {
            rows.Add(RecordDetailHelpers.Scalar("Level Multiplier (stored)",
                (encoded / 1000m)?.ToString(CultureInfo.InvariantCulture) ?? "(unknown)"));
        }

        rows.Add(RecordDetailHelpers.Scalar("Level (encoded)",
            encoded?.ToString(CultureInfo.InvariantCulture) ?? "(unknown)"));
        rows.Add(RecordDetailHelpers.Scalar("Minimum Level",
            minimum?.ToString(CultureInfo.InvariantCulture) ?? "(unknown)"));
        rows.Add(RecordDetailHelpers.Scalar("Maximum Level",
            maximum?.ToString(CultureInfo.InvariantCulture) ?? "(unknown)"));
        return rows;
    }

    /// <summary>
    ///     R7. Fallout 4 only: the "Template Overrides" row naming the rows a template replaces. Template-use flag n
    ///     takes its template from TPTA entry n when that is nonzero, else from TPLT (GetTemplateForm); a set flag
    ///     with neither names nothing. Traits (bit 0) replaces Female, Race and Voice Type; Stats (bit 1) the level
    ///     rows and the PC level multiplier flag. The row's value is null (dropped) when neither applies.
    /// </summary>
    internal static RecordDetailEntry TemplateOverrides(
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, long? templateFlags)
    {
        var parts = new List<string>();
        if (game == BethesdaGame.Fallout4 && templateFlags is { } flags && flags != 0)
        {
            var baseTemplate = FormId(TopBySignature(tree, "TPLT"));
            var tpta = TopBySignature(tree, "TPTA");
            var actors = Bytes(tpta) ?? Bytes(tpta?.Children.FirstOrDefault(c => c.IsRaw));
            if (HasTemplate(flags, 0, actors, baseTemplate))
            {
                parts.Add("Female, Race, Voice Type (Traits)");
            }

            if (HasTemplate(flags, 1, actors, baseTemplate))
            {
                parts.Add("Level, Minimum Level, Maximum Level, PC level multiplier flag (Stats)");
            }
        }

        return RecordDetailHelpers.Scalar("Template Overrides", parts.Count == 0 ? null : string.Join("; ", parts));
    }

    private static bool HasTemplate(long flags, int bit, byte[]? actors, uint? baseTemplate)
    {
        if ((flags & (1L << bit)) == 0)
        {
            return false;
        }

        var entry = bit < TemplateActorCount ? ReadU32(actors, 4 * bit) ?? 0 : 0;
        return entry != 0 || baseTemplate is not null;
    }

    private static long U16(byte[] data, int offset)
    {
        return data[offset] | (data[offset + 1] << 8);
    }

    private static string StoredField(DecodedNode field)
    {
        return field.RawValue is null && field.Children.Count > 0
            ? $"{field.Label} {{ {string.Join("; ", field.Children.Select(StoredField))} }}"
            : $"{field.Label} = {StoredValue(field.RawValue)}";
    }

    private static string StoredValue(object? raw)
    {
        return raw switch
        {
            null => "(none)",
            byte[] bytes => Convert.ToHexString(bytes),
            float single => single.ToString("R", CultureInfo.InvariantCulture),
            double number => number.ToString("R", CultureInfo.InvariantCulture),
            uint value => $"0x{value:X8}",
            string text => text,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => raw.ToString() ?? ""
        };
    }

    /// <summary>The decoded QUST general data; a field missing from a short subrecord stays null.</summary>
    internal readonly record struct QuestGeneral(long? Flags, long? Priority, float? Delay, long? Type);
}
