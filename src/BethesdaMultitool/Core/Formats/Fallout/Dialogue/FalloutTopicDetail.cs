using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The Fallout or Fallout 2 topic a Dialogue view topic stands for (<c>DialogTopicRecord.Classic</c>, read as
///     <c>DialogTopicRecord.Fallout</c> by the Fallout view; F12-DIALOGUE-GUI section 3): a step (Start, Node, Choice),
///     an option call or a run-time candidate. Its place among its script's steps is the seam's
///     <see cref="ClassicDialogueTopic.Order" />. Each member of the classic seam (BS-TALK-VIEW-2) calls the Fallout
///     routine the pane called before the seam, with the same arguments. Public so the public record can hold it; its
///     members are internal, so no reflective walker reads them.
/// </summary>
public sealed class FalloutTopicDetail : ClassicDialogueTopic
{
    /// <summary>What the topic stands for.</summary>
    internal FalloutTopicKind Kind { get; init; }

    /// <summary>The script the topic belongs to.</summary>
    internal FalloutDialogueScript Script { get; init; } = null!;

    /// <summary>A step's own step; for an option or a candidate the step choosing it opens, or null.</summary>
    internal FalloutStep? Step { get; init; }

    /// <summary>An option topic's option as its first row reads it; null for the other kinds.</summary>
    internal FalloutStepOption? Option { get; init; }

    /// <summary>A candidate's run-time call row; null for the other kinds.</summary>
    internal FalloutStepRow? RunTimeCall { get; init; }

    /// <summary>A candidate's procedure name; null for the other kinds.</summary>
    internal string? CandidateName { get; init; }

    /// <summary>An option topic is the player's chosen line; a step and a run-time candidate never are.</summary>
    internal override bool PlayerSpeaks => Kind == FalloutTopicKind.Option;

    /// <inheritdoc />
    internal override string? PickerDetail() => FalloutDialoguePane.PickerDetail(this);

    /// <inheritdoc />
    internal override List<DetailRow> StepDetails() => FalloutDialogueDetails.Step(this);

    /// <summary>FalloutDialogueDetails.Choice as the Fallout row offering it reads it (null for any other row).</summary>
    /// <param name="source">The view row offering it, or null.</param>
    /// <returns>The rows.</returns>
    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source) =>
        FalloutDialogueDetails.Choice(this, source as FalloutLineDetail);

    /// <inheritdoc />
    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings) =>
        FalloutDialoguePane.ChoiceWords(linked, source, strings);
}
