using BethesdaMultitool.Core.EsmView.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     One variant of a town conversation entry (<c>DialogueRecord.Classic</c>; ArenaTownTalk). Public so the public
///     record can hold it; its members are internal and it has no constructor parameters, as ArenaDialogueLine.
/// </summary>
public sealed class ArenaTownTalkLine : ClassicDialogueLine
{
    /// <summary>The entry the variant belongs to.</summary>
    internal ArenaTownTalkTopic Topic { get; init; } = null!;

    /// <summary>The variant's place among the entry's '&amp;'-terminated variants, from 0.</summary>
    internal int Variant { get; init; }

    /// <summary>The variant as shown: runs of spaces and line breaks one space, trimmed (ArenaTemplateDat).</summary>
    internal string Text { get; init; } = string.Empty;

    internal override string Label => Variant.ToString(Topic.Strings.Culture);

    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings) => string.Empty;

    internal override string? Note(IStringCatalog strings) =>
        Topic.Entry.Unused ? strings.GetString("Dialogue_Arena_Town_Unused") : null;

    internal override ResponseWhen Conditions() => ResponseWhen.None;
    internal override string? EndLine(IStringCatalog strings) => null;

    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings) =>
        shown.Count == 1
            ? strings.GetString("Dialogue_Arena_OneLine")
            : strings.Format("Dialogue_Arena_LineCount", shown.Count);

    internal override string OrderNote(IStringCatalog strings) => strings.GetString("Dialogue_Arena_Town_Order");

    internal override List<DetailRow> Details()
    {
        var strings = Topic.Strings;
        var rows = Topic.StepDetails();
        rows.Add(new DetailRow(strings.GetString("ClassicRecord_Variant"), Label));
        foreach (var code in ArenaHaggleText.Codes(Text))
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Arena_TemplateCode"),
                strings.Format("ClassicRecord_PairValue", code,
                    strings.GetString(ArenaTemplateCodes.MeaningKey(code, Topic.Entry.Key)))));
        }

        return rows;
    }
}
