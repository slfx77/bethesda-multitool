using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What the PACK and DIAL views read for Fallout 4 and Fallout 76 (VIEWS-FO4-REST, 2026-11-20). Until then both
///     took New Vegas's reading of the schema tree, which looks for subrecords and labels these games do not store. A
///     package showed its type by New Vegas's names (Fallout 4's 18 read "Unknown (18)"), Repeatable and Linked Start
///     rows from a PKPT, a schedule by labels Fallout 4 does not use ("Day of week" and "Time": every package showed
///     Sunday and 12:00 AM), and Location, Target and Use Weapon sections from PLD2, PTDT, PTD2 and PKW3, which neither
///     game stores; its PLDT is a data input's value, which the view showed as the primary location. A topic showed
///     the type "Topic" (from a DATA "Type" child these games do not have), no quest (Fallout 4 and Fallout 76 name it
///     in QNAM, not QSTI), Flags 0x00 (the byte is "Topic Flags"), and Journal Index and Dummy Prompt rows of fields
///     their DIAL does not store. These rows use the games' generated schemas (wbDefinitionsFO4.pas and
///     wbDefinitionsFO76.pas), with Fallout 4's Guard page fields identified by its Creation Kit.
///     Measured over Fallout4.esm and SeventySix.esm (VIEWS-FO4-REST
///     measure/): 3,828 and 2,708 packages, 35,443 and 40,182 topics, no CREA record in either.
///     <list type="bullet">
///         <item>
///             PACK (wbDefinitionsFO4.pas lines 10856 to 11036, wbDefinitionsFO76.pas lines 13565 to 13742): PKDT
///             "Pack Data" (12 bytes in every package): General Flags u32 by xEdit's wbPackageFlags as it reads both
///             games (wbDefinitionsCommon.pas lines 6870 to 6914), Type u8 (18 Package and 19 Package Template, the
///             only values stored), Interrupt Override and Preferred Speed by the game's schema, Interrupt Flags u16 by
///             wbPKDTInterruptFlags (the same named bits in both games) and Fallout 76's Package Specific Flags u16.
///             PSDT "Schedule" as stored numbers: Month holds only -1 and 0, and 0 on 1,872 of 3,828 Fallout 4 and
///             2,659 of 2,708 Fallout 76 packages, so xEdit's name for 0 (January) is not given; Duration in minutes
///             (Fallout 76's label; Fallout 4's xEdit divides it by 60). QNAM Owner Quest, the CNAM Combat Style, and
///             PKCU's Package Template and Data Input Count. A CNAM after PKCU is a data input's value, which the
///             decoder reads as a Combat Style FormID: only a CNAM before the first PKCU is the combat style (18
///             Fallout 4 and 13 Fallout 76 packages store one; 3,616 and 2,627 carry data input CNAMs).
///         </item>
///         <item>
///             DIAL (wbDefinitionsFO4.pas lines 6663 to 6831, wbDefinitionsFO76.pas lines 8663 to 8829): DATA
///             "Topic Flags" u8 (bit 0 Do All Before Repeating), "Category" u8 by the game's schema (consistent with
///             the stored SNAM codes: category 2 holds only SCEN topics in both masters) and "Subtype" u16 as stored
///             (xEdit's names are Skyrim's, and 84 of Fallout 4's 116 subtype values carry more than one SNAM code),
///             SNAM the four-letter subtype code, PNAM priority, QNAM quest, BNAM branch, KNAM keyword, TIFC the
///             stored info count.
///         </item>
///     </list>
///     Conditions, data inputs, the procedure tree and the OnBegin, OnEnd and OnChange events of a package are not
///     shown (they were not shown before either).
///     <para>
///         Coded rows carry <see cref="RecordDetailEntry.CodeMeaning" /> and <see cref="RecordDetailEntry.CodeText" />:
///         the Records panel shows the meaning and keeps the stored code under Advanced; `show` prints the entry's
///         Value.
///     </para>
///     <para>
///         The row helpers (Reference, FlagsEntry, CodedEntry, SchemaCodedEntry, Number, StoredFormId, CombatStyle,
///         SubtypeCode) also build the Skyrim views (SK-VIEWS-2: <see cref="SkyrimItemProfileFields" />,
///         <see cref="SkyrimTopicPackageFields" />); <see cref="Package" /> and <see cref="Topic" /> read Fallout 4 and
///         Fallout 76 only.
///     </para>
/// </summary>
internal static class Fallout4PackageTopicFields
{
    /// <summary>PKDT Type: the two values xEdit names for both games, and the only two either master stores.</summary>
    internal static readonly IReadOnlyDictionary<long, string> PackageTypeNames = new Dictionary<long, string>
    {
        [18] = "Package",
        [19] = "Package Template"
    };

    /// <summary>
    ///     PKDT General Flags, the bits xEdit's wbPackageFlags names when it reads Fallout 4 or Fallout 76
    ///     (wbDefinitionsCommon.pas lines 6870 to 6914: neither game is TES4, FO3, TES5 or SF1 there).
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, string> GeneralFlagNames = new Dictionary<int, string>
    {
        [0] = "Offers Services",
        [2] = "Must Complete",
        [3] = "Maintain Speed At Goal",
        [4] = "Treat As Player Follower",
        [6] = "Unlock Doors At Package Start",
        [7] = "Unlock Doors At Package End",
        [8] = "Request Block Idles",
        [9] = "Continue If PC Near",
        [10] = "Once Per Day",
        [12] = "Skip Load Into Furniture",
        [13] = "Preferred Speed",
        [17] = "Always Sneak",
        [18] = "Allow Swimming",
        [20] = "Ignore Combat",
        [21] = "Weapons Unequipped",
        [23] = "Weapon Drawn",
        [27] = "No Combat Alert",
        [29] = "Wear Sleep Outfit"
    };

    /// <summary>
    ///     PKDT Interrupt Flags, the bits wbPKDTInterruptFlags names alike in both games (wbDefinitionsFO4.pas lines
    ///     10821 to 10838, wbDefinitionsFO76.pas lines 13383 to 13400); the rest are xEdit's "Unknown" bits.
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, string> InterruptFlagNames = new Dictionary<int, string>
    {
        [0] = "Hellos to player",
        [1] = "Random conversations",
        [2] = "Observe combat behavior",
        [3] = "Greet corpse behavior",
        [4] = "Reaction to player actions",
        [5] = "Friendly fire comments",
        [6] = "Aggro Radius Behavior",
        [7] = "Allow Idle Chatter",
        [9] = "World Interactions",
        [10] = "Off For Important Scene"
    };

    /// <summary>DIAL DATA Topic Flags, the bit both schemas name (bits 1 and 2 are xEdit's "Unknown").</summary>
    internal static readonly IReadOnlyDictionary<int, string> TopicFlagNames = new Dictionary<int, string>
    {
        [0] = "Do All Before Repeating"
    };

    /// <summary>
    ///     The PACK view of one Fallout 4 or Fallout 76 AI package: PKDT's type and flags, the schedule as stored, and
    ///     the owner quest, combat style and template. No Repeatable, Linked Start, Location, Target or Use Weapon row.
    /// </summary>
    internal static RecordDetailModel Package(
        uint formId, string? editorId, IReadOnlyList<DecodedNode> tree, FormIdResolver resolver, BethesdaGame game)
    {
        var pkdt = TopBySignature(tree, "PKDT");
        var schedule = TopBySignature(tree, "PSDT");
        var counter = TopBySignature(tree, "PKCU");
        var type = Int(ChildByLabel(pkdt, "Type"));
        string? typeName = null;
        if (type is { } code && PackageTypeNames.TryGetValue(code, out var name))
        {
            typeName = name;
        }

        return RecordDetailHelpers.Model("PACK", formId, editorId, typeName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                CodedEntry("Type", type, typeName),
                FlagsEntry("General Flags", Int(ChildByLabel(pkdt, "General Flags")), 8,
                    game == BethesdaGame.Fallout4 ? Fallout4GuardPage.GeneralFlags : GeneralFlagNames),
                SchemaCodedEntry("Interrupt Override", ChildByLabel(pkdt, "Interrupt Override")),
                SchemaCodedEntry("Preferred Speed", ChildByLabel(pkdt, "Preferred Speed")),
                FlagsEntry("Interrupt Flags", Int(ChildByLabel(pkdt, "Interrupt Flags")), 4, InterruptFlagNames),
                game == BethesdaGame.Fallout4
                    ? Fallout4GuardPage.Flags(pkdt)
                    : FlagsEntry("Package Specific Flags", Int(ChildByLabel(pkdt, "Package Specific Flags")), 4, null)
            ]),
            RecordDetailHelpers.Section("Schedule",
            [
                RecordDetailHelpers.Scalar("Month", Number(ChildByLabel(schedule, "Month"))),
                // Fallout 4's schema says "Day Of Week" and "Duration", Fallout 76's "Day of week" and
                // "Duration (minutes)".
                RecordDetailHelpers.Scalar("Day of Week",
                    Number(ChildByLabel(schedule, "Day Of Week") ?? ChildByLabel(schedule, "Day of week"))),
                RecordDetailHelpers.Scalar("Date", Number(ChildByLabel(schedule, "Date"))),
                RecordDetailHelpers.Scalar("Hour", Number(ChildByLabel(schedule, "Hour"))),
                RecordDetailHelpers.Scalar("Minute", Number(ChildByLabel(schedule, "Minute"))),
                RecordDetailHelpers.Scalar("Duration (minutes)",
                    Number(ChildByLabel(schedule, "Duration") ?? ChildByLabel(schedule, "Duration (minutes)")))
            ]),
            RecordDetailHelpers.Section("References",
            [
                Reference("Owner Quest", StoredFormId(TopBySignature(tree, "QNAM")), resolver),
                Reference("Combat Style", CombatStyle(tree), resolver),
                Reference("Package Template", StoredFormId(ChildByLabel(counter, "Package Template")), resolver),
                RecordDetailHelpers.Scalar("Data Input Count", Number(ChildByLabel(counter, "Data Input Count")))
            ])
        ]);
    }

    /// <summary>
    ///     The DIAL view of one Fallout 4 or Fallout 76 topic: its category, subtype and subtype code, flags, priority,
    ///     stored info count, the number of its INFO records, its quest, branch and keyword, and the INFO list. No
    ///     Type, Speaker, Flags, Journal Index or Dummy Prompt row.
    /// </summary>
    internal static RecordDetailModel Topic(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver, RecordCollection? records)
    {
        var data = TopBySignature(tree, "DATA");
        var sections = new List<RecordDetailSection>
        {
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                SchemaCodedEntry("Category", ChildByLabel(data, "Category")),
                RecordDetailHelpers.Scalar("Subtype", Number(ChildByLabel(data, "Subtype"))),
                RecordDetailHelpers.Scalar("Subtype Name", SubtypeCode(TopBySignature(tree, "SNAM"))),
                FlagsEntry("Topic Flags", Int(ChildByLabel(data, "Topic Flags")), 2, TopicFlagNames),
                RecordDetailHelpers.Scalar("Priority",
                    Float(TopBySignature(tree, "PNAM"))?.ToString("F2", CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Info Count", Number(TopBySignature(tree, "TIFC"))),
                // The topic's INFO records in the record set (the INFO Records list below holds the same records).
                RecordDetailHelpers.Scalar("Responses",
                    records?.Dialogues.Count(d => d.TopicFormId == formId).ToString(CultureInfo.InvariantCulture))
            ]),
            RecordDetailHelpers.Section("References",
            [
                Reference("Quest", StoredFormId(TopBySignature(tree, "QNAM")), resolver),
                Reference("Branch", StoredFormId(TopBySignature(tree, "BNAM")), resolver),
                Reference("Keyword", StoredFormId(TopBySignature(tree, "KNAM")), resolver)
            ])
        };

        if (records != null)
        {
            sections.Add(RecordDetailBuilders.BuildTopicInfoSection(records, formId));
        }

        return RecordDetailHelpers.Model("DIAL", formId, editorId, displayName, sections);
    }

    // The combat style: the CNAM before the first PKCU. A later CNAM is a data input's value (a bool, an integer or a
    // float), which the decoder reads as the schema's first CNAM member, Combat Style.
    internal static uint? CombatStyle(IReadOnlyList<DecodedNode> tree)
    {
        foreach (var node in tree)
        {
            if (node.Signature == "PKCU")
            {
                break;
            }

            if (node.Signature == "CNAM" && node.RawValue is uint style)
            {
                return style;
            }
        }

        return null;
    }

    // A FormID as stored, zero included (Reference shows a stored zero as "(none)").
    internal static uint? StoredFormId(DecodedNode? node)
    {
        return node?.RawValue as uint?;
    }

    // SNAM, four letters: Fallout 4's schema reads a 4-byte string, Fallout 76's a u32 (its letters in file order).
    // A value that is not four printable ASCII letters is shown in hex.
    internal static string? SubtypeCode(DecodedNode? snam)
    {
        if (Str(snam) is { } text)
        {
            return text;
        }

        if (Int(snam) is not { } value || value < 0 || value > uint.MaxValue)
        {
            return null;
        }

        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)value);
        return Array.TrueForAll(bytes, b => b is >= 0x20 and <= 0x7E)
            ? Encoding.ASCII.GetString(bytes)
            : "0x" + ((uint)value).ToString("X8", CultureInfo.InvariantCulture);
    }

    // A FormID as a link; a stored zero reads "(none)"; no subrecord gives no row.
    internal static RecordDetailEntry Reference(string label, uint? value, FormIdResolver resolver)
    {
        return value switch
        {
            null => RecordDetailHelpers.Scalar(label, null),
            0 => RecordDetailHelpers.Scalar(label, "(none)"),
            _ => RecordDetailHelpers.Link(label, value, resolver)
        };
    }

    // A coded value with a name of this view's table: the name, the stored number under Advanced; else the number.
    internal static RecordDetailEntry CodedEntry(string label, long? value, string? name)
    {
        if (value is not { } code)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var number = code.ToString(CultureInfo.InvariantCulture);
        return name is null
            ? RecordDetailHelpers.Scalar(label, number)
            : RecordDetailHelpers.Scalar(label, name) with { CodeMeaning = name, CodeText = number };
    }

    // A coded value named by the game's generated schema (the decoder's CodeMeaning), else the number.
    internal static RecordDetailEntry SchemaCodedEntry(string label, DecodedNode? node)
    {
        return CodedEntry(label, Int(node), node?.CodeMeaning);
    }

    // "0x{hex} ({names})": the set bits in ascending order, each its name or, unnamed, its own value in the same
    // width; the hex alone when no bit is set or no names are given. The panel shows the names and keeps the hex
    // under Advanced.
    internal static RecordDetailEntry FlagsEntry(
        string label, long? value, int hexDigits, IReadOnlyDictionary<int, string>? names)
    {
        if (value is not { } bits)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var hex = Hex(bits, hexDigits);
        var set = new List<string>();
        for (var bit = 0; bit < 32 && names is not null; bit++)
        {
            if ((bits & (1L << bit)) != 0)
            {
                set.Add(names.TryGetValue(bit, out var name) ? name : Hex(1L << bit, hexDigits));
            }
        }

        if (set.Count == 0)
        {
            return RecordDetailHelpers.Scalar(label, hex);
        }

        var meaning = string.Join(", ", set);
        return RecordDetailHelpers.Scalar(label, $"{hex} ({meaning})") with { CodeMeaning = meaning, CodeText = hex };
    }

    private static string Hex(long value, int digits)
    {
        return "0x" + value.ToString("X" + digits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
    }

    internal static string? Number(DecodedNode? node)
    {
        return Int(node)?.ToString(CultureInfo.InvariantCulture);
    }
}
