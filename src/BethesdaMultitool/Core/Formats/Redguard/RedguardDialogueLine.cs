using BethesdaMultitool.Core.EsmView.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     A spoken-tag occurrence or a menu control row (<c>DialogueRecord.Classic</c>). Only the former can have audio.
///     Public so the public record can hold it; its members are internal and it has no constructor parameters, as
///     RedguardDialogueTopic.
/// </summary>
public sealed class RedguardDialogueLine : ClassicDialogueLine
{
    /// <summary>The listed menu or the answer the row belongs to.</summary>
    internal RedguardDialogueTopic Topic { get; init; } = null!;

    /// <summary>The spoken line; null for a menu control row.</summary>
    internal RedguardTalkLine? Line { get; init; }

    /// <summary>The place the answer ends at, for the row that says so; null for any other row.</summary>
    internal RedguardTalkEnd? End { get; init; }

    /// <summary>The sentence under a spoken line that nothing follows, by its resource key; null for none.</summary>
    internal string? EndKey { get; init; }

    /// <summary>The row's place in its topic's chain, counted from 1.</summary>
    internal int Ordinal { get; init; }

    internal RedguardTalkMenu Menu => Topic.Menu;
    internal override string Label => Line is null ? string.Empty : Ordinal.ToString(Topic.Strings.Culture);
    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings) =>
        Line is null ? string.Empty : speakerName(speakerFormId);

    internal override string? Note(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return Line is not null ? null : strings.GetString(End switch
        {
            null => "Dialogue_Redguard_Choose",
            { MenuOffset: null } => "Dialogue_Redguard_Ended",
            _ => "Dialogue_Redguard_MenuReturn"
        });
    }

    /// <summary>
    ///     The branches of the script that lead to the row, in the script's own words. When a menu offers an option
    ///     stands on that option.
    /// </summary>
    /// <returns>One line for each branch.</returns>
    internal override ResponseWhen Conditions()
    {
        var conditions = Line?.Conditions ?? End?.Conditions ?? [];
        return conditions.Count == 0
            ? ResponseWhen.None
            : new ResponseWhen([.. conditions.Select(static text => new ConditionLine([new PhrasePart(text)], null))],
                null, null, null, null, null);
    }

    internal override List<DetailRow> Details()
    {
        var rows = Topic.StepDetails();
        if (Line is not null)
        {
            rows.Add(new DetailRow(Topic.Strings.GetString("Dialogue_Redguard_LineTag"), Line.Tag, Line.RecordId));
            rows.Add(new DetailRow(Topic.Strings.GetString("Dialogue_Redguard_LineOffset"), Topic.Offset(Line.Offset)));
        }
        return rows;
    }

    internal override string? EndLine(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return EndKey is null ? null : strings.GetString(EndKey);
    }

    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(strings);
        var spoken = shown.Count(static row => row is RedguardDialogueLine { Line: not null });
        return spoken > 1 ? strings.Format("Dialogue_Redguard_Lines", spoken.ToString(strings.Culture)) : string.Empty;
    }

    internal override string? OrderNote(IStringCatalog strings) =>
        Line is null ? null : strings.GetString("Dialogue_Redguard_Order");
}
