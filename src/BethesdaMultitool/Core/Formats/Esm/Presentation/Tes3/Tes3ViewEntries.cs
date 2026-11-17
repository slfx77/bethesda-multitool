using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;

/// <summary>
///     The entries every Morrowind view shares: an editor-id reference as a link (or, resolving nowhere, the
///     stored id and "(not found)" as a plain value), the identity rows, and invariant number text.
/// </summary>
internal static class Tes3ViewEntries
{
    /// <summary>
    ///     A reference row: a link to the winner of <paramref name="id" /> in <paramref name="types" />, its value
    ///     <see cref="Tes3IdIndex.Display" />; a plain value when nothing defines it; empty (dropped) without an id.
    /// </summary>
    internal static RecordDetailEntry Link(string label, string? id, string[] types, Tes3IdIndex ids)
    {
        if (string.IsNullOrEmpty(id))
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var resolution = ids.Resolve(id, types);
        return new RecordDetailEntry
        {
            Kind = resolution.FormId is null ? RecordDetailEntryKind.Scalar : RecordDetailEntryKind.Link,
            Label = label,
            Value = ids.Display(resolution),
            LinkedFormId = resolution.FormId
        };
    }

    /// <summary>
    ///     A list item labeled <paramref name="label" /> whose value is the reference's display (or
    ///     <paramref name="value" />) and whose link is its winner; without an id, the value alone and no link.
    /// </summary>
    internal static RecordDetailListItem ListLink(string label, string? id, string[] types, Tes3IdIndex ids,
        string? value = null)
    {
        if (string.IsNullOrEmpty(id))
        {
            return new RecordDetailListItem { Label = label, Value = value ?? "" };
        }

        var resolution = ids.Resolve(id, types);
        return new RecordDetailListItem
        {
            Label = label,
            Value = value ?? ids.Display(resolution),
            LinkedFormId = resolution.FormId
        };
    }

    /// <summary>A list item labeled by the reference's display, its value <paramref name="value" />.</summary>
    internal static RecordDetailListItem ListTarget(string id, string[] types, Tes3IdIndex ids, string value)
    {
        var resolution = ids.Resolve(id, types);
        return new RecordDetailListItem
        {
            Label = ids.Display(resolution),
            Value = value,
            LinkedFormId = resolution.FormId
        };
    }

    /// <summary>
    ///     A flags row worded as <see cref="Tes3RecordLabels.Flags" /> ("0x0000000A (Essential, Can Hold Items)"),
    ///     marked with its two parts (<see cref="Tes3RecordLabels.FlagsParts" />) for the record panel, which shows
    ///     the names and puts the hex in its Advanced area; empty (dropped) without a value.
    /// </summary>
    internal static RecordDetailEntry Flags(string label, uint? value, (int Bit, string Label)[] names)
    {
        if (value is not { } flags)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var (meaning, code) = Tes3RecordLabels.FlagsParts(flags, names);
        return RecordDetailHelpers.Scalar(label, Tes3RecordLabels.Flags(flags, names)) with
        {
            CodeMeaning = meaning,
            CodeText = code
        };
    }

    /// <summary>
    ///     Form ID, Editor ID, Name, and "Overridden By" (a link to the winner of the record's id in its own type)
    ///     when a later definition of the id wins over this record.
    /// </summary>
    internal static List<RecordDetailEntry> Identity(GenericEsmRecord record, Tes3IdIndex ids)
    {
        var entries = new List<RecordDetailEntry>
        {
            RecordDetailHelpers.Scalar("Form ID", Hex(record.FormId)),
            RecordDetailHelpers.Scalar("Editor ID", record.EditorId),
            RecordDetailHelpers.Scalar("Name", record.FullName)
        };

        if (!string.IsNullOrEmpty(record.EditorId))
        {
            var winner = ids.Resolve(record.EditorId, [record.RecordType]);
            if (winner.FormId is { } winnerFormId && winnerFormId != record.FormId)
            {
                entries.Add(new RecordDetailEntry
                {
                    Kind = RecordDetailEntryKind.Link,
                    Label = "Overridden By",
                    Value = ids.Display(winner),
                    LinkedFormId = winnerFormId
                });
            }
        }

        return entries;
    }

    internal static string Hex(uint formId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{formId:X8}");
    }

    internal static string? Number(int? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture);
    }

    internal static string? Number(uint? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture);
    }

    internal static string? TwoDecimals(float? value)
    {
        return value?.ToString("F2", CultureInfo.InvariantCulture);
    }

    internal static string? Range(int? minimum, int? maximum)
    {
        return minimum is { } low && maximum is { } high
            ? string.Create(CultureInfo.InvariantCulture, $"{low}-{high}")
            : null;
    }
}
