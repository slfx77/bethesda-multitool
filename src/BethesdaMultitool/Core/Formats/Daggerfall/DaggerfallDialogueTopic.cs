using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     A quest step and its source, shared by the picker, reply and response details
///     (<c>DialogTopicRecord.Classic</c>). Public so the public record can hold it; its members are internal, so no
///     reflective walker reads them.
/// </summary>
public sealed class DaggerfallDialogueTopic : ClassicDialogueTopic
{
    /// <summary>The quest conversation the step belongs to.</summary>
    internal DaggerfallQuestConversation Quest { get; init; } = null!;

    /// <summary>The step.</summary>
    internal DaggerfallConversationStep Step { get; init; } = null!;

    /// <summary>The quest's record in Records, or null when Records lists no such quest.</summary>
    internal uint? RecordId { get; init; }

    /// <summary>The catalog the step's rows are written in.</summary>
    internal IStringCatalog Strings { get; init; } = null!;

    /// <inheritdoc />
    internal override bool PlayerSpeaks => false;

    /// <inheritdoc />
    internal override string? PickerDetail() => null;

    /// <inheritdoc />
    internal override List<DetailRow> StepDetails()
    {
        List<DetailRow> details =
        [
            new(Strings.GetString("Dialogue_Daggerfall_QuestRecord"), Quest.Stem, RecordId),
            MessageRow()
        ];
        if (Step.Condition is { } condition)
        {
            details.Add(new DetailRow(Strings.GetString("Dialogue_Daggerfall_Condition"), condition.Resolve(Strings)));
        }

        return details;
    }

    /// <summary>
    ///     A reply names its message only: the quest record is the source row's, shown once above it (look 130).
    /// </summary>
    /// <param name="source">The view row offering it (not read).</param>
    /// <returns>The message number row.</returns>
    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source) => [MessageRow()];

    /// <summary>The step's message number row.</summary>
    private DetailRow MessageRow() =>
        new(Strings.GetString("Dialogue_Daggerfall_MessageId"), Step.MessageId.ToString(Strings.Culture));

    /// <inheritdoc />
    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings) =>
        null;
}
