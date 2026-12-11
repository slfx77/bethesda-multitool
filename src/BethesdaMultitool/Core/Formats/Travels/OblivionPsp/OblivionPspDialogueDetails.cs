using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

internal sealed class OblivionPspDialogueTopic : ClassicDialogueTopic
{
    internal IStringCatalog Strings { get; init; } = null!;
    internal string Member { get; init; } = string.Empty;
    internal string? HintKey { get; init; }
    internal byte? Next { get; init; }
    internal OblivionPspConversationChoice? Choice { get; init; }

    // The option is a menu caption. The pack doesn't identify it as a voiced line.
    internal override bool PlayerSpeaks => false;
    internal override string? PickerDetail() => HintKey is null ? null : Strings.GetString(HintKey);

    internal override List<DetailRow> StepDetails()
    {
        List<DetailRow> rows = [new(Strings.GetString("Dialogue_Psp_Member"), Member)];
        if (Next is byte value && value != OblivionPspConversation.NoState)
        {
            rows.Add(new DetailRow(Strings.GetString("Dialogue_Psp_NextState"), value.ToString(Strings.Culture)));
        }

        rows.AddRange(ChoiceDetails(null));
        return rows;
    }

    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source)
    {
        if (Choice is not { } choice)
        {
            return [];
        }

        List<DetailRow> rows = [new(Strings.GetString("Dialogue_Psp_TextId"), choice.IdName)];
        AddStoredFields(rows, Strings, choice.Target, choice.Actions);
        if (!string.IsNullOrEmpty(choice.Tag))
        {
            rows.Add(new DetailRow(Strings.GetString("Dialogue_Psp_Tag"), choice.Tag));
        }

        return rows;
    }

    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings) =>
        Choice is null ? null : PickerDetail();

    internal static void AddStoredFields(List<DetailRow> rows, IStringCatalog strings, byte? target,
        IReadOnlyList<OblivionPspConversationAction> actions)
    {
        if (target is byte value)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Psp_Target"), value.ToString(strings.Culture)));
        }

        foreach (var action in actions)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Psp_Action"), action.Text));
            if (!string.IsNullOrEmpty(action.SecondText))
            {
                rows.Add(new DetailRow(strings.GetString("Dialogue_Psp_ActionArgument"), action.SecondText));
            }
        }
    }
}

internal sealed class OblivionPspDialogueLine : ClassicDialogueLine
{
    internal OblivionPspDialogueTopic Topic { get; init; } = null!;
    internal int Ordinal { get; init; }
    internal string? TextId { get; init; }
    internal string? NoteKey { get; init; }
    internal string? EndKey { get; init; }
    internal byte? Target { get; init; }
    internal IReadOnlyList<OblivionPspConversationAction> Actions { get; init; } = [];

    internal override string Label => TextId is null ? string.Empty : Ordinal.ToString(Topic.Strings.Culture);

    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings) => TextId is null ? string.Empty : strings.GetString("Dialogue_Speaker_Unnamed");

    internal override string? Note(IStringCatalog strings) => NoteKey is null ? null : strings.GetString(NoteKey);
    internal override ResponseWhen Conditions() => ResponseWhen.None;
    internal override string? EndLine(IStringCatalog strings) => EndKey is null ? null : strings.GetString(EndKey);
    internal override bool ShortFormRuleApplies => false;

    internal override List<DetailRow> Details()
    {
        var rows = Topic.StepDetails();
        if (TextId is not null)
        {
            rows.Add(new DetailRow(Topic.Strings.GetString("Dialogue_Psp_TextId"), TextId));
        }

        OblivionPspDialogueTopic.AddStoredFields(rows, Topic.Strings, Target, Actions);
        return rows;
    }

    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings) =>
        string.Empty;

    internal override string? OrderNote(IStringCatalog strings) => strings.GetString("Dialogue_Psp_Order");
}
