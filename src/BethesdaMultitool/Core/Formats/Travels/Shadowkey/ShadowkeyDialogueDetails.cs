using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

internal sealed class ShadowkeyDialogueTopic : ClassicDialogueTopic
{
    internal IStringCatalog Strings { get; init; } = null!;
    internal string Path { get; init; } = string.Empty;
    internal ShadowkeyMenuMember? Member { get; init; }
    internal ShadowkeyMenuVariant? Page { get; init; }
    internal ShadowkeyMenuEntry? Choice { get; init; }
    internal override bool PlayerSpeaks => false;
    internal override string? PickerDetail() => ConditionSummary(Page?.Heads);

    internal override List<DetailRow> StepDetails()
    {
        List<DetailRow> rows = [new(Strings.GetString("Dialogue_Shadowkey_Script"), Path)];
        if (Member is not null)
        {
            rows.Add(new DetailRow(Strings.GetString("Dialogue_Shadowkey_Member"),
                Strings.Format("Dialogue_Shadowkey_Page", Member.Name, Member.Line.ToString(Strings.Culture))));
        }

        AddConditions(rows, Page?.Heads);
        if (Page is not null && Member is not null)
        {
            foreach (var statement in Member.Outside)
            {
                AddEntryDetails(rows, statement);
            }
        }

        if (Choice is not null)
        {
            AddEntryDetails(rows, Choice);
        }

        return rows;
    }

    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source) => StepDetails();

    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog catalog) =>
        FlowNote(Strings, Choice) ?? ConditionSummary(Choice?.Within ?? Page?.Heads);

    internal void AddEntryDetails(List<DetailRow> rows, ShadowkeyMenuEntry entry)
    {
        rows.Add(new DetailRow(Strings.Format("Dialogue_Shadowkey_Statement", entry.Line.ToString(Strings.Culture)),
            entry.Source) { Code = CodeRole.Block });
        if (entry.Text?.Id is int id)
        {
            rows.Add(new DetailRow(Strings.GetString("Dialogue_Shadowkey_TextId"), id.ToString(Strings.Culture)));
        }

        if (entry.Target is { Written.Length: > 0 } target)
        {
            rows.Add(new DetailRow(Strings.GetString("Dialogue_Shadowkey_Callback"), target.Written));
        }

        AddConditions(rows, entry.Within);
        if (FlowNote(Strings, entry) is { } flow)
        {
            rows.Add(new DetailRow(Strings.GetString("Dialogue_Shadowkey_Flow"), flow));
        }
    }

    internal static string? FlowNote(IStringCatalog strings, ShadowkeyMenuEntry? entry)
    {
        if (entry?.BlockingReturnLine is int unreachable)
        {
            return strings.Format("Dialogue_Shadowkey_BlockedByReturn", unreachable.ToString(strings.Culture));
        }

        return entry?.AfterReturnLine is int earlier
            ? strings.Format("Dialogue_Shadowkey_AfterReturn", earlier.ToString(strings.Culture)) : null;
    }

    private void AddConditions(List<DetailRow> rows, IReadOnlyList<ShadowkeyMenuHead>? heads)
    {
        if (heads is null)
        {
            return;
        }

        foreach (var head in heads)
        {
            rows.Add(new DetailRow(Strings.Format("Dialogue_Shadowkey_Condition", head.Line.ToString(Strings.Culture)),
                ShadowkeyMenuRecords.HeaderPart(head)) { Code = CodeRole.Phrase });
        }
    }

    private static string? ConditionSummary(IReadOnlyList<ShadowkeyMenuHead>? heads) =>
        heads is { Count: > 0 } ? string.Join(" · ", heads.Select(ConditionText)) : null;

    internal static string ConditionText(ShadowkeyMenuHead head)
    {
        var source = ShadowkeyMenuRecords.HeaderPart(head);
        return head.Reading?.Text is { } readable && head.Kind != ShadowkeySimkinBlockKind.While &&
               (head.Head?.Length ?? 0) + (head.IfHead?.Length ?? 0) + (head.SwitchHead?.Length ?? 0) <=
               ShadowkeyMenuRecords.MaximumHeadCharacters ? readable : source;
    }
}

internal sealed class ShadowkeyDialogueLine(ShadowkeyDialogueTopic topic, ShadowkeyMenuEntry? entry, string? noteKey)
    : ClassicDialogueLine
{
    internal override string Label =>
        entry is { Kind: ShadowkeyMenuEntryKind.StaticItem, BlockingReturnLine: null }
            ? entry.Line.ToString(topic.Strings.Culture) : string.Empty;

    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName, IStringCatalog strings) =>
        string.Empty;

    internal override string? Note(IStringCatalog strings)
    {
        if (noteKey is not null)
        {
            return strings.GetString(noteKey);
        }

        if (entry is not null && ShadowkeyDialogueTopic.FlowNote(strings, entry) is { } flow)
        {
            return flow + " " + entry.Source;
        }

        return entry?.Kind == ShadowkeyMenuEntryKind.Effect
            ? strings.Format("Dialogue_Shadowkey_StoredAction", entry.Source) : null;
    }

    internal override ResponseWhen Conditions()
    {
        var heads = (topic.Page?.Heads ?? []).Concat(entry?.Within ?? []);
        var lines = heads.Select(static head =>
        {
            var source = ShadowkeyMenuRecords.HeaderPart(head);
            var display = ShadowkeyDialogueTopic.ConditionText(head);
            return new ConditionLine([new PhrasePart(display, Raw: source == display)], null,
                source == display ? null : source);
        }).ToArray();
        return lines.Length == 0 ? ResponseWhen.None : new ResponseWhen(lines, null, null, null, null, null);
    }

    internal override List<DetailRow> Details()
    {
        var rows = topic.StepDetails();
        if (entry is not null)
        {
            topic.AddEntryDetails(rows, entry);
        }

        return rows;
    }

    internal override bool ShortFormRuleApplies => false;
    internal override string? EndLine(IStringCatalog strings) => null;
    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings) => string.Empty;
    internal override string? OrderNote(IStringCatalog strings) => strings.GetString("Dialogue_Shadowkey_Order");
}
