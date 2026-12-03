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

    /// <summary>The row's place in its topic's chain, counted from 1.</summary>
    internal int Ordinal { get; init; }

    internal RedguardTalkMenu Menu => Topic.Menu;
    internal override string Label => Line is null ? string.Empty : Ordinal.ToString(Topic.Strings.Culture);
    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings) =>
        Line is null ? string.Empty : speakerName(speakerFormId);
    internal override string? Note(IStringCatalog strings) => Line is not null ? null :
        strings.GetString(Topic.Choice is null ? "Dialogue_Redguard_Choose" : "Dialogue_Redguard_MenuReturn");

    // A menu guard controls which option appears. It is shown on that option, outside the spoken lines.
    internal override ResponseWhen Conditions() => ResponseWhen.None;
    internal override bool ShortFormRuleApplies => false;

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
        var choice = Topic.Choice;
        if (Line is null || choice is null || Ordinal != choice.Lines.Count || Topic.ReturnsToMenu)
        {
            return null;
        }
        return strings.GetString(choice.ReplyComplete && choice.NextMenuOffset is null
            ? "Dialogue_Redguard_Ended" : "Dialogue_Redguard_Unresolved");
    }

    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings) =>
        shown.Count > 1
            ? strings.Format("Dialogue_Redguard_Lines", shown.Count.ToString(strings.Culture))
            : string.Empty;
    internal override string? OrderNote(IStringCatalog strings) =>
        Line is null ? null : strings.GetString("Dialogue_Redguard_Order");
}
