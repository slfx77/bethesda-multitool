using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What the PACK and DIAL views read for Skyrim (SK-VIEWS-2, 2026-11-30; the original, Special Edition and Xbox 360
///     masters, one game value). Until then both took New Vegas's reading of the schema tree: a package showed the type
///     "Unknown (18)" (the 104 package templates "Unknown (19)"), Repeatable and Linked Start "No" (from a PKPT Skyrim
///     does not store), the schedule's day and hour as 0 (labels "Day of week" and "Time"; Skyrim's are "Day Of Week"
///     and "Hour") and a data input's PLDT as its primary location; a topic showed the type "Topic" (a DATA "Type"
///     Skyrim does not have), no quest (Skyrim names it in QNAM, not QSTI), Flags 0x00 and Speaker, Journal Index and
///     Dummy Prompt rows of fields its DIAL does not store. Skyrim's PACK and DIAL are laid out as Fallout 4's (whose
///     view's helpers, <see cref="Fallout4PackageTopicFields" />, build the rows), under the names of the generated
///     Skyrim schema (xEdit's wbDefinitionsTES5.pas); nothing here was read from TESV.exe. Measured on the three
///     masters by SK-VIEWS-2's read-only scripts (measure/analyze.txt, measure/dial-pack-domains-*.txt): 5,961 packages
///     and 15,037 topics in each.
///     <list type="bullet">
///         <item>
///             PACK: PKDT (12 bytes in every package) General Flags u32 by the bits xEdit's wbPackageFlags names when
///             it reads Skyrim (wbDefinitionsCommon.pas: bits 4, 8 and 12, which Fallout 4 names, are unnamed for
///             Skyrim and show as their value; 33, 5 and 180 packages set them), Type u8 (18 Package on 5,857, 19
///             Package Template on 104), Interrupt Override and Preferred Speed by the schema, Interrupt Flags u16 by
///             wbPKDTInterruptFlags (bits 0 to 7 and 9). PSDT by xEdit's names for Skyrim: Month 255 "Any" (every
///             package), Day Of Week 255 "Any" or a day (53 packages), Hour -1 "Any" or the hour, Minute 255 "Any" or
///             the minute, the Date as stored (0 in every package), the Duration in minutes as stored (xEdit shows it
///             divided by 60). QNAM Owner Quest, the Combat Style (a CNAM before the first PKCU: 113 packages; a later
///             CNAM is a data input's value), PKCU's Package Template and Data Input Count.
///         </item>
///         <item>
///             DIAL: DATA "Do All Before Repeating" u8 (0 on 15,018 topics, 1 on 19), Category u8 by the schema
///             (category 2 Scene holds exactly the 7,426 SCEN topics), Subtype u16 as stored, SNAM the four-letter
///             subtype code, PNAM priority, TIFC the stored info count, QNAM quest, BNAM branch. The subtype is shown
///             as its number: xEdit's subtype names do not fit the original master's values from 20 on (20 is ATCK,
///             which xEdit names FlyingMountLand; 73 is HELO, xEdit's RechargeExit), and the Special Edition master
///             stores 18 subtype values under more than one SNAM code; on the original and Xbox 360 masters each of the
///             72 values has one code. The Xbox 360 master stores SNAM byte-reversed (a big-endian u32 equal to PC's
///             little-endian one on 15,037 of 15,037), so the decoder's u32 reads the same letters.
///         </item>
///     </list>
///     Conditions, data inputs, the procedure tree and a package's events are not shown, as for Fallout 4.
/// </summary>
internal static class SkyrimTopicPackageFields
{
    /// <summary>
    ///     PKDT General Flags, the bits xEdit's wbPackageFlags names when it reads Skyrim (wbDefinitionsCommon.pas
    ///     lines 6870 to 6914, the TES5 arms).
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, string> GeneralFlagNames = new Dictionary<int, string>
    {
        [0] = "Offers Services",
        [2] = "Must Complete",
        [3] = "Maintain Speed At Goal",
        [6] = "Unlock Doors At Package Start",
        [7] = "Unlock Doors At Package End",
        [9] = "Continue If PC Near",
        [10] = "Once Per Day",
        [13] = "Preferred Speed",
        [17] = "Always Sneak",
        [18] = "Allow Swimming",
        [20] = "Ignore Combat",
        [21] = "Weapons Unequipped",
        [23] = "Weapon Drawn",
        [27] = "No Combat Alert",
        [29] = "Wear Sleep Outfit"
    };

    /// <summary>PKDT Interrupt Flags, the bits wbPKDTInterruptFlags names for Skyrim (wbDefinitionsTES5.pas).</summary>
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
        [9] = "World Interactions"
    };

    /// <summary>PSDT Month: 0 to 11 the months, 12 to 15 the seasons, 255 Any (xEdit's names for Skyrim).</summary>
    internal static readonly IReadOnlyDictionary<long, string> MonthNames = new Dictionary<long, string>
    {
        [0] = "January",
        [1] = "February",
        [2] = "March",
        [3] = "April",
        [4] = "May",
        [5] = "June",
        [6] = "July",
        [7] = "August",
        [8] = "September",
        [9] = "October",
        [10] = "November",
        [11] = "December",
        [12] = "Spring (MAM)",
        [13] = "Summer (JJA)",
        [14] = "Autumn (SON)",
        [15] = "Winter (DJF)",
        [255] = "Any"
    };

    /// <summary>PSDT Day Of Week: 0 to 6 the days, 7 to 10 day groups, 255 Any (xEdit's names for Skyrim).</summary>
    internal static readonly IReadOnlyDictionary<long, string> DayOfWeekNames = new Dictionary<long, string>
    {
        [0] = "Sunday",
        [1] = "Monday",
        [2] = "Tuesday",
        [3] = "Wednesday",
        [4] = "Thursday",
        [5] = "Friday",
        [6] = "Saturday",
        [7] = "Weekdays",
        [8] = "Weekends",
        [9] = "Monday, Wednesday, Friday",
        [10] = "Tuesday, Thursday",
        [255] = "Any"
    };

    /// <summary>
    ///     The PACK view of one Skyrim AI package: PKDT's type and flags, the schedule by xEdit's names, and the owner
    ///     quest, combat style and template. No Repeatable, Linked Start, Location, Target or Use Weapon row.
    /// </summary>
    internal static RecordDetailModel Package(
        uint formId, string? editorId, IReadOnlyList<DecodedNode> tree, FormIdResolver resolver)
    {
        var pkdt = TopBySignature(tree, "PKDT");
        var schedule = TopBySignature(tree, "PSDT");
        var counter = TopBySignature(tree, "PKCU");
        var type = Int(ChildByLabel(pkdt, "Type"));
        var typeName = type is { } code ? Fallout4PackageTopicFields.PackageTypeNames.GetValueOrDefault(code) : null;
        var hour = Int(ChildByLabel(schedule, "Hour"));
        var minute = Int(ChildByLabel(schedule, "Minute"));

        return RecordDetailHelpers.Model("PACK", formId, editorId, typeName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                Fallout4PackageTopicFields.CodedEntry("Type", type, typeName),
                Fallout4PackageTopicFields.FlagsEntry("General Flags", Int(ChildByLabel(pkdt, "General Flags")), 8,
                    GeneralFlagNames),
                Fallout4PackageTopicFields.SchemaCodedEntry("Interrupt Override",
                    ChildByLabel(pkdt, "Interrupt Override")),
                Fallout4PackageTopicFields.SchemaCodedEntry("Preferred Speed", ChildByLabel(pkdt, "Preferred Speed")),
                Fallout4PackageTopicFields.FlagsEntry("Interrupt Flags", Int(ChildByLabel(pkdt, "Interrupt Flags")), 4,
                    InterruptFlagNames)
            ]),
            RecordDetailHelpers.Section("Schedule",
            [
                Named("Month", Int(ChildByLabel(schedule, "Month")), MonthNames),
                Named("Day of Week", Int(ChildByLabel(schedule, "Day Of Week")), DayOfWeekNames),
                RecordDetailHelpers.Scalar("Date", Fallout4PackageTopicFields.Number(ChildByLabel(schedule, "Date"))),
                Fallout4PackageTopicFields.CodedEntry("Hour", hour, hour is -1 ? "Any" : null),
                Fallout4PackageTopicFields.CodedEntry("Minute", minute, minute is 255 ? "Any" : null),
                RecordDetailHelpers.Scalar("Duration (minutes)",
                    Fallout4PackageTopicFields.Number(ChildByLabel(schedule, "Duration")))
            ]),
            RecordDetailHelpers.Section("References",
            [
                Fallout4PackageTopicFields.Reference("Owner Quest",
                    Fallout4PackageTopicFields.StoredFormId(TopBySignature(tree, "QNAM")), resolver),
                Fallout4PackageTopicFields.Reference("Combat Style", Fallout4PackageTopicFields.CombatStyle(tree),
                    resolver),
                Fallout4PackageTopicFields.Reference("Package Template",
                    Fallout4PackageTopicFields.StoredFormId(ChildByLabel(counter, "Package Template")), resolver),
                RecordDetailHelpers.Scalar("Data Input Count",
                    Fallout4PackageTopicFields.Number(ChildByLabel(counter, "Data Input Count")))
            ])
        ]);
    }

    /// <summary>
    ///     The DIAL view of one Skyrim topic: its category, subtype and subtype code, Do All Before Repeating,
    ///     priority, stored info count, the number of its INFO records, its quest and branch, and the INFO list. No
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
                Fallout4PackageTopicFields.SchemaCodedEntry("Category", ChildByLabel(data, "Category")),
                RecordDetailHelpers.Scalar("Subtype", Fallout4PackageTopicFields.Number(ChildByLabel(data, "Subtype"))),
                RecordDetailHelpers.Scalar("Subtype Name",
                    Fallout4PackageTopicFields.SubtypeCode(TopBySignature(tree, "SNAM"))),
                RecordDetailHelpers.Scalar("Do All Before Repeating",
                    YesNo(Int(ChildByLabel(data, "Do All Before Repeating")))),
                RecordDetailHelpers.Scalar("Priority",
                    Float(TopBySignature(tree, "PNAM"))?.ToString("F2", CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Info Count",
                    Fallout4PackageTopicFields.Number(TopBySignature(tree, "TIFC"))),
                // The topic's INFO records in the record set (the INFO Records list below holds the same records).
                RecordDetailHelpers.Scalar("Responses",
                    records?.Dialogues.Count(d => d.TopicFormId == formId).ToString(CultureInfo.InvariantCulture))
            ]),
            RecordDetailHelpers.Section("References",
            [
                Fallout4PackageTopicFields.Reference("Quest",
                    Fallout4PackageTopicFields.StoredFormId(TopBySignature(tree, "QNAM")), resolver),
                Fallout4PackageTopicFields.Reference("Branch",
                    Fallout4PackageTopicFields.StoredFormId(TopBySignature(tree, "BNAM")), resolver)
            ])
        };

        if (records != null)
        {
            sections.Add(RecordDetailBuilders.BuildTopicInfoSection(records, formId));
        }

        return RecordDetailHelpers.Model("DIAL", formId, editorId, displayName, sections);
    }

    private static RecordDetailEntry Named(string label, long? value, IReadOnlyDictionary<long, string> names)
    {
        return Fallout4PackageTopicFields.CodedEntry(label, value,
            value is { } code ? names.GetValueOrDefault(code) : null);
    }

    // The u8 boolean (xEdit's wbBoolEnum): 0 No, 1 Yes, anything else the stored number.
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
}
