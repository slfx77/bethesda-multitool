using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What the DIAL, QUST and PACK views read for Oblivion (OB-TOPIC-QUEST-SHOW, 2026-11-17). Until then an
///     Oblivion topic, quest and AI package went through New Vegas's reading of the schema tree: a topic's type came
///     from a "Type" child of a DATA that Oblivion stores as one byte, so the Records panel named every topic "Topic",
///     and `show` printed Flags, Priority and Journal Index rows and "Responses: 0" for fields Oblivion's DIAL does
///     not store; a quest printed "Quest Delay: 0.00" and no targets; a package's PKDT, a union the decoder keeps as
///     raw bytes, gave every package the type Find, with Repeatable and Linked Start rows, New Vegas's month and day
///     names, a PLDT read as raw bytes (so no location) and a PTDT count read from a label Oblivion's PTDT does not
///     have (so count 0). Every row here is a field of Oblivion's own layout, under the name xEdit's
///     Sample/Reference_Code/TES5Edit/Core/wbDefinitionsTES4.pas gives it (the generator's input for
///     OblivionSchema.g.cs); nothing here was read from Oblivion.exe:
///     <list type="bullet">
///         <item>
///             DIAL (lines 2286 to 2296): QSTI "Associated Quests" and QSTR "Removed Quests" (wbQSTI and wbQSTR,
///             wbDefinitionsCommon.pas lines 7230 to 7236), FULL, and DATA, one u8, the topic "Type"
///             (wbDialogueTypeEnum, lines 1158 to 1167: 0 Topic .. 6 Miscellaneous).
///         </item>
///         <item>
///             QUST (lines 3227 to 3263): SCRI, FULL, ICON "Icon Filename", DATA "General" (2 bytes: Flags u8, bits 0
///             Start game enabled, 2 Allow repeated conversation topics, 3 Allow repeated stages; Priority u8), the
///             stages (INDX "Stage index" s16, each log entry from QSDT on) and the targets (QSTA: the Target FormID,
///             then Compass Marker Ignores Locks, a u8 boolean). A stage's log entries keep their own section
///             (<see cref="QuestStageEntrySection" />), which replaces the Stages list built here.
///         </item>
///         <item>
///             PACK (lines 3049 to 3190): PKDT "General", a union of a 4-byte struct (Flags u16, Type u8, 1 unused)
///             and an 8-byte one (Flags u32, Type u8, 3 unused), chosen by size (wbPACKPKDTDecider, lines 896 to
///             908). The decoder has no arm for that decider and keeps PKDT as raw bytes, read here little-endian
///             (both Oblivion masters BMT reads are little-endian). The type by wbPackageTypeEnum and the flags by
///             wbPackageFlags as xEdit reads them for Oblivion (wbDefinitionsCommon.pas lines 6712 to 6731 and 6870
///             to 6914). PSDT "Schedule" (Month and Day of week with their names, 255 "Any"; Date, Time, Duration as
///             stored), PLDT "Location" and PTDT "Target" (a Type, a union read by that type, and Radius or Count).
///         </item>
///     </list>
///     Conditions (CTDA) are not shown in these views (they were not before either).
///     <para>
///         Coded rows (types, months, days, flags) carry <see cref="RecordDetailEntry.CodeMeaning" /> and
///         <see cref="RecordDetailEntry.CodeText" />: the Records panel shows the meaning and keeps the stored code
///         under Advanced; `show` prints the entry's Value ("Combat", "0x01 (Start game enabled)", "Any").
///     </para>
/// </summary>
internal static class OblivionTopicQuestPackageFields
{
    /// <summary>DIAL DATA, xEdit's wbDialogueTypeEnum (wbDefinitionsTES4.pas lines 1158 to 1167).</summary>
    internal static readonly string[] TopicTypeNames =
    [
        "Topic", "Conversation", "Combat", "Persuasion", "Detection", "Service", "Miscellaneous"
    ];

    /// <summary>QUST DATA Flags, the bits xEdit names for Oblivion (wbDefinitionsTES4.pas lines 3233 to 3239).
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, string> QuestFlagNames = new Dictionary<int, string>
    {
        [0] = "Start game enabled",
        [2] = "Allow repeated conversation topics",
        [3] = "Allow repeated stages"
    };

    /// <summary>
    ///     PKDT Type 0 to 11, xEdit's wbPackageTypeEnum as it reads Oblivion (11 is Cast Magic only for Oblivion;
    ///     12 to 16 are Fallout 3's): wbDefinitionsCommon.pas lines 6712 to 6731.
    /// </summary>
    internal static readonly string[] PackageTypeNames =
    [
        "Find", "Follow", "Escort", "Eat", "Sleep", "Wander", "Travel", "Accompany", "Use Item At", "Ambush",
        "Flee Not Combat", "Cast Magic"
    ];

    /// <summary>
    ///     PKDT Flags, the bits xEdit's wbPackageFlags names when it reads Oblivion (IsTES4 and IsTES4FO3 pick the
    ///     first name; bits 11, 14, 15, 16 and 25 to 31 have none for Oblivion): wbDefinitionsCommon.pas lines 6870
    ///     to 6914. Bit 12 is xEdit's "Skip Fallout Behavior" for Oblivion too.
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, string> PackageFlagNames = new Dictionary<int, string>
    {
        [0] = "Offers Services",
        [1] = "Must Reach Location",
        [2] = "Must Complete",
        [3] = "Lock Doors At Package Start",
        [4] = "Lock Doors At Package End",
        [5] = "Lock Doors At Location",
        [6] = "Unlock Doors At Package Start",
        [7] = "Unlock Doors At Package End",
        [8] = "Unlock Doors At Location",
        [9] = "Continue If PC Near",
        [10] = "Once Per Day",
        [12] = "Skip Fallout Behavior",
        [13] = "Always Run",
        [17] = "Always Sneak",
        [18] = "Allow Swimming",
        [19] = "Allow Falls",
        [20] = "Armor Unequipped",
        [21] = "Weapons Unequipped",
        [22] = "Defensive Combat",
        [23] = "Use Horse",
        [24] = "No Idle Anims"
    };

    /// <summary>PSDT Month 0 to 15 (255 is "Any"): wbDefinitionsTES4.pas lines 3093 to 3113.</summary>
    internal static readonly string[] MonthNames =
    [
        "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November",
        "December", "Spring (MAM)", "Summer (JJA)", "Autumn (SON)", "Winter (DJF)"
    ];

    /// <summary>PSDT Day of week 0 to 10 (255 is "Any"): wbDefinitionsTES4.pas lines 3114 to 3129.</summary>
    internal static readonly string[] DayOfWeekNames =
    [
        "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Weekdays", "Weekends",
        "Monday, Wednesday, Friday", "Tuesday, Thursday"
    ];

    /// <summary>PLDT Type 0 to 5: wbDefinitionsTES4.pas lines 3071 to 3079.</summary>
    internal static readonly string[] LocationTypeNames =
    [
        "Near Reference", "In Cell", "Near Current Location", "Near Editor Location", "Object ID", "Object Type"
    ];

    /// <summary>PTDT Type 0 to 2: wbDefinitionsTES4.pas lines 3135 to 3140.</summary>
    internal static readonly string[] TargetTypeNames = ["Specific Reference", "Object ID", "Object Type"];

    /// <summary>PTDT Object type 0 to 35: wbDefinitionsTES4.pas lines 3144 to 3181.</summary>
    internal static readonly string[] ObjectTypeNames =
    [
        "None", "Activators", "Apparatus", "Armor", "Books", "Clothing", "Containers", "Doors", "Ingredients", "Lights",
        "Miscellaneous", "Flora", "Furniture", "Weapons: All", "Ammo", "NPCs", "Creatures", "Soul Gems", "Keys",
        "Alchemy", "Food", "All: Combat Wearable", "All: Wearable", "Weapons: None", "Weapons: Melee",
        "Weapons: Ranged", "Spells: Any", "Spells: Range Target", "Spells: Range Touch", "Spells: Range Self",
        "Spells: School Alteration", "Spells: School Conjuration", "Spells: School Destruction",
        "Spells: School Illusion", "Spells: School Mysticism", "Spells: School Restoration"
    ];

    // PSDT's "Any" for Month and Day of week (xEdit's 255).
    private const long AnyValue = 255;

    /// <summary>
    ///     The DIAL view of one Oblivion topic: its type, its associated (and removed) quests, the number of its INFO
    ///     records and their list. No Speaker, Flags, Priority, Journal Index or Dummy Prompt row: Oblivion's DIAL
    ///     stores none of them.
    /// </summary>
    internal static RecordDetailModel Topic(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver, RecordCollection? records)
    {
        var infos = records is null ? null : TopicInfos(records, formId);
        var sections = new List<RecordDetailSection>
        {
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                CodedEntry("Type", Int(TopBySignature(tree, "DATA")), TopicTypeNames),
                // The topic's INFO count, from the record set: one a FormID (the INFO Records list below holds the
                // same records).
                RecordDetailHelpers.Scalar("Responses", infos?.Count.ToString(CultureInfo.InvariantCulture))
            ]),
            RecordDetailHelpers.ListSection("Associated Quests", QuestLinks(tree, "Associated Quests", resolver)),
            RecordDetailHelpers.ListSection("Removed Quests", QuestLinks(tree, "Removed Quests", resolver))
        };

        if (infos != null)
        {
            sections.Add(
                RecordDetailBuilders.BuildTopicInfoSection(new RecordCollection { Dialogues = infos }, formId));
        }

        return RecordDetailHelpers.Model("DIAL", formId, editorId, displayName, sections);
    }

    /// <summary>
    ///     The topic's INFO records, one a FormID, in the order of each FormID's first record. The Xbox 360 master
    ///     stores 14,397 INFO as two records with one FormID: the base half in the topic's group, and outside every
    ///     group (8,392 at the top level after the last group, 6,005 inside its TOFT block) the complementary response
    ///     half, which holds the responses (TRDT, NAM1, NAM2) and, on 3,545, the compiled script. The schema parser
    ///     reads each pair as one record (ConsoleSplitInfo), so the list already holds each FormID once; the rule stays
    ///     as a guard, a no-op on both masters: of two records with one FormID the one that holds response text is
    ///     kept, in the first one's place (the first when neither or both do). Steam's master stores no INFO twice
    ///     (review/toft-x360.txt of OB-TOPIC-QUEST-SHOW measured the console's).
    /// </summary>
    internal static List<DialogueRecord> TopicInfos(RecordCollection records, uint formId)
    {
        var byFormId = new Dictionary<uint, int>();
        var infos = new List<DialogueRecord>();
        foreach (var info in records.Dialogues.Where(d => d.TopicFormId == formId))
        {
            if (!byFormId.TryGetValue(info.FormId, out var index))
            {
                byFormId[info.FormId] = infos.Count;
                infos.Add(info);
            }
            else if (!HasText(infos[index]) && HasText(info))
            {
                infos[index] = info;
            }
        }

        return infos;
    }

    private static bool HasText(DialogueRecord info)
    {
        return !string.IsNullOrEmpty(info.Responses.FirstOrDefault()?.Text) ||
               !string.IsNullOrEmpty(info.PromptText);
    }

    /// <summary>
    ///     The QUST view of one Oblivion quest: DATA's flags and priority, the script, the stages, the targets and the
    ///     icon. No Quest Delay row and no Objectives: Oblivion's QUST stores neither.
    /// </summary>
    internal static RecordDetailModel Quest(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver)
    {
        var data = TopBySignature(tree, "DATA");

        return RecordDetailHelpers.Model("QUST", formId, editorId, displayName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                FlagsEntry("Flags", Int(ChildByLabel(data, "Flags")), 2, QuestFlagNames),
                RecordDetailHelpers.Scalar("Priority", Number(ChildByLabel(data, "Priority")))
            ]),
            RecordDetailHelpers.ListSection(QuestStageEntrySection.Title, StageItems(tree)),
            RecordDetailHelpers.ListSection("Targets", TargetItems(tree, resolver)),
            // Under References as in the Oblivion item views (OblivionItemProfileFields).
            RecordDetailHelpers.Section("References",
            [
                RecordDetailHelpers.Link("Script", FormId(TopBySignature(tree, "SCRI")), resolver)
            ]),
            RecordDetailHelpers.Section("Presentation",
            [
                RecordDetailHelpers.Scalar("Icon Filename", Str(TopBySignature(tree, "ICON")))
            ])
        ]);
    }

    /// <summary>
    ///     The PACK view of one Oblivion AI package: PKDT's type and flags, the schedule, the location and the target,
    ///     each as stored. No Repeatable, Linked Start, secondary location or target, or Use Weapon rows: Oblivion's
    ///     PACK stores none of them.
    /// </summary>
    internal static RecordDetailModel Package(
        uint formId, string? editorId, IReadOnlyList<DecodedNode> tree, FormIdResolver resolver)
    {
        var (flags, flagDigits, type) = General(Bytes(TopBySignature(tree, "PKDT")));
        var schedule = TopBySignature(tree, "PSDT");

        return RecordDetailHelpers.Model("PACK", formId, editorId,
            type is { } code ? CodeName(code, PackageTypeNames) : null,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                CodedEntry("Type", type, PackageTypeNames),
                FlagsEntry("Flags", flags, flagDigits, PackageFlagNames)
            ]),
            RecordDetailHelpers.Section("Schedule",
            [
                CodedEntry("Month", Int(ChildByLabel(schedule, "Month")), MonthNames, true),
                CodedEntry("Day of Week", Int(ChildByLabel(schedule, "Day of week")), DayOfWeekNames, true),
                RecordDetailHelpers.Scalar("Date", Number(ChildByLabel(schedule, "Date"))),
                RecordDetailHelpers.Scalar("Time", Number(ChildByLabel(schedule, "Time"))),
                RecordDetailHelpers.Scalar("Duration", Number(ChildByLabel(schedule, "Duration")))
            ]),
            RecordDetailHelpers.Section("Location", Location(TopBySignature(tree, "PLDT"), resolver)),
            RecordDetailHelpers.Section("Target", Target(TopBySignature(tree, "PTDT"), resolver))
        ]);
    }

    /// <summary>The name of a coded value 0 to n - 1, else "Unknown ({n})".</summary>
    internal static string CodeName(long value, IReadOnlyList<string> names)
    {
        return value >= 0 && value < names.Count
            ? names[(int)value]
            : "Unknown (" + value.ToString(CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>
    ///     "0x{hex} ({names})": the set bits in ascending order, each its name or, unnamed, its own value in the same
    ///     width ("0x0800"); the hex alone when no bit is set.
    /// </summary>
    internal static string FlagsText(long value, int hexDigits, IReadOnlyDictionary<int, string> names)
    {
        var hex = Hex(value, hexDigits);
        return SetBitNames(value, hexDigits, names) is { } set ? $"{hex} ({set})" : hex;
    }

    // PKDT by its size, as wbPACKPKDTDecider chooses: 4 bytes are Flags u16 +0 and Type u8 +2; 8 bytes Flags u32 +0
    // and Type u8 +4. The unused bytes are not shown. Any other size gives no row.
    private static (long? Flags, int FlagDigits, long? Type) General(byte[]? pkdt)
    {
        return pkdt switch
        {
            { Length: 4 } b => (BinaryPrimitives.ReadUInt16LittleEndian(b), 4, b[2]),
            { Length: 8 } b => (BinaryPrimitives.ReadUInt32LittleEndian(b), 8, b[4]),
            _ => (null, 0, null)
        };
    }

    // PLDT: its Type, the union by that type (0 Reference, 1 Cell, 4 Object ID: a FormID; 5 Object Type: a number;
    // 2 and 3 are xEdit's "Unused", shown only when not zero) and Radius. The decoder reads the union by the same Type
    // (wbPxDTLocationDecider), boxing a FormID as uint and a number as long: Int reads either.
    private static RecordDetailEntry[] Location(DecodedNode? pldt, FormIdResolver resolver)
    {
        if (pldt is null)
        {
            return [];
        }

        var type = Int(ChildByLabel(pldt, "Type"));
        var union = Int(ChildByLabel(pldt, "Location"));
        var unionEntry = type switch
        {
            0 => Reference("Reference", union, resolver),
            1 => Reference("Cell", union, resolver),
            2 or 3 => RecordDetailHelpers.Scalar("Unused", union is { } unused and not 0 ? Hex(unused, 8) : null),
            4 => Reference("Object ID", union, resolver),
            5 => RecordDetailHelpers.Scalar("Object Type", union?.ToString(CultureInfo.InvariantCulture)),
            _ => RecordDetailHelpers.Scalar("Location", union is { } raw ? Hex(raw, 8) : null)
        };

        return
        [
            CodedEntry("Type", type, LocationTypeNames),
            unionEntry,
            RecordDetailHelpers.Scalar("Radius", Number(ChildByLabel(pldt, "Radius")))
        ];
    }

    // PTDT: its Type, the union by that type (0 Reference, 1 Object ID: a FormID; 2 Object Type by xEdit's names) and
    // Count. Oblivion's PTDT is 12 bytes: no acquire radius follows the count.
    private static RecordDetailEntry[] Target(DecodedNode? ptdt, FormIdResolver resolver)
    {
        if (ptdt is null)
        {
            return [];
        }

        var type = Int(ChildByLabel(ptdt, "Type"));
        var union = Int(ChildByLabel(ptdt, "Target"));
        var unionEntry = type switch
        {
            0 => Reference("Reference", union, resolver),
            1 => Reference("Object ID", union, resolver),
            2 => CodedEntry("Object Type", union, ObjectTypeNames),
            _ => RecordDetailHelpers.Scalar("Target", union is { } raw ? Hex(raw, 8) : null)
        };

        return
        [
            CodedEntry("Type", type, TargetTypeNames),
            unionEntry,
            RecordDetailHelpers.Scalar("Count", Number(ChildByLabel(ptdt, "Count")))
        ];
    }

    // A FormID union arm as a link; a stored zero reads "(none)".
    private static RecordDetailEntry Reference(string label, long? value, FormIdResolver resolver)
    {
        return value switch
        {
            null => RecordDetailHelpers.Scalar(label, null),
            0 => RecordDetailHelpers.Scalar(label, "(none)"),
            _ => RecordDetailHelpers.Link(label, (uint)value.Value, resolver)
        };
    }

    // The quests of a DIAL's QSTI (or QSTR) array, in stored order, each a link. The decoder keeps a run of the
    // subrecord in one array node labeled with xEdit's name; every such node is read.
    private static List<RecordDetailListItem> QuestLinks(
        IReadOnlyList<DecodedNode> tree, string label, FormIdResolver resolver)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var array in tree.Where(node => node.Label == label))
        {
            foreach (var element in array.Children)
            {
                if (element.RawValue is not uint quest)
                {
                    continue;
                }

                items.Add(quest == 0
                    ? new RecordDetailListItem { Label = Hex(0, 8), Value = "(none)" }
                    : RecordDetailHelpers.ListLinkItem(quest, resolver));
            }
        }

        return items;
    }

    // One item a stage, by index: how many log entries it stores (each log entry starts with a QSDT, which the
    // decoder leaves as a top-level raw node after the stage's own "Stages" node). The stage section built from the
    // record's subrecords (QuestStageEntrySection) replaces this list where the record can be re-read.
    private static List<RecordDetailListItem> StageItems(IReadOnlyList<DecodedNode> tree)
    {
        var stages = new List<(long Index, int Entries)>();
        long? stage = null;
        var entries = 0;

        void Flush()
        {
            if (stage is { } index)
            {
                stages.Add((index, entries));
            }

            stage = null;
            entries = 0;
        }

        foreach (var node in tree)
        {
            if (node.Label == "Stages")
            {
                foreach (var element in node.Children)
                {
                    Flush();
                    stage = Int(ChildByLabel(element, "Stage index"));
                }
            }
            else if (node.Signature == "QSDT" && stage is not null)
            {
                entries++;
            }
            else if (node.Label == "Targets")
            {
                Flush();
            }
        }

        Flush();
        return stages
            .OrderBy(s => s.Index)
            .Select(s => new RecordDetailListItem
            {
                Label = "[" + s.Index.ToString(CultureInfo.InvariantCulture) + "]",
                Value = s.Entries switch
                {
                    0 => "(this stage has no log entry)",
                    1 => "1 log entry",
                    _ => s.Entries.ToString(CultureInfo.InvariantCulture) + " log entries"
                }
            })
            .ToList();
    }

    // One item a QSTA target, in stored order: the target as a link, and "Compass Marker Ignores Locks" when its
    // boolean is set (any other stored value is shown as its number).
    private static List<RecordDetailListItem> TargetItems(IReadOnlyList<DecodedNode> tree, FormIdResolver resolver)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var array in tree.Where(node => node.Label == "Targets"))
        {
            foreach (var element in array.Children)
            {
                var qsta = element.Children.FirstOrDefault(child => child.Signature == "QSTA");
                if (ChildByLabel(qsta, "Target")?.RawValue is not uint target)
                {
                    continue;
                }

                var compass = Int(ChildByLabel(qsta, "Compass Marker Ignores Locks"));
                var note = compass switch
                {
                    null or 0 => "",
                    1 => " (Compass Marker Ignores Locks)",
                    _ => " (Compass Marker Ignores Locks: " + compass.Value.ToString(CultureInfo.InvariantCulture) + ")"
                };
                items.Add(new RecordDetailListItem
                {
                    Label = target == 0 ? Hex(0, 8) : resolver.GetBestNameWithRefChain(target) ?? Hex(target, 8),
                    Value = (target == 0 ? "(none)" : Hex(target, 8)) + note,
                    LinkedFormId = target == 0 ? null : target
                });
            }
        }

        return items;
    }

    // The name of a coded value; the panel shows the name and keeps the stored number under Advanced. With anyIs255,
    // 255 is xEdit's "Any". An unknown value is not marked as coded: its text "Unknown (n)" already is the number.
    private static RecordDetailEntry CodedEntry(
        string label, long? value, string[] names, bool anyIs255 = false)
    {
        if (value is not { } code)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var known = code >= 0 && code < names.Length;
        var name = anyIs255 && code == AnyValue ? "Any" : CodeName(code, names);
        var entry = RecordDetailHelpers.Scalar(label, name);
        return known || (anyIs255 && code == AnyValue)
            ? entry with { CodeMeaning = name, CodeText = code.ToString(CultureInfo.InvariantCulture) }
            : entry;
    }

    // FlagsText for `show`; the panel shows the names and keeps the hex under Advanced. A zero value is hex only (the
    // panel moves a hex-only Flags row to Advanced on its own).
    private static RecordDetailEntry FlagsEntry(
        string label, long? value, int hexDigits, IReadOnlyDictionary<int, string> names)
    {
        if (value is not { } bits)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var set = SetBitNames(bits, hexDigits, names);
        return set is null
            ? RecordDetailHelpers.Scalar(label, Hex(bits, hexDigits))
            : RecordDetailHelpers.Scalar(label, FlagsText(bits, hexDigits, names)) with
            {
                CodeMeaning = set,
                CodeText = Hex(bits, hexDigits)
            };
    }

    // The set bits in ascending order, each its name or its own value in hex, joined by ", "; null when none is set.
    private static string? SetBitNames(long value, int hexDigits, IReadOnlyDictionary<int, string> names)
    {
        var bits = new List<string>();
        for (var bit = 0; bit < 32; bit++)
        {
            if ((value & (1L << bit)) != 0)
            {
                bits.Add(names.TryGetValue(bit, out var name) ? name : Hex(1L << bit, hexDigits));
            }
        }

        return bits.Count == 0 ? null : string.Join(", ", bits);
    }

    private static string Hex(long value, int digits)
    {
        return "0x" + value.ToString("X" + digits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
    }

    private static string? Number(DecodedNode? node)
    {
        return Int(node)?.ToString(CultureInfo.InvariantCulture);
    }
}
