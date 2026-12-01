using BethesdaMultitool.Core.EsmView.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The Fallout or Fallout 2 row a Dialogue view record stands for (<c>DialogueRecord.Classic</c>, read as
///     <c>DialogueRecord.Fallout</c> by the Fallout view; F12-DIALOGUE-GUI section 3): a line, a float, a run-time call,
///     "No new line" or "No reply follows." of one step. The record is a view row, never a stored record: it lives only
///     in the Dialogue tab's tree. Each member of the classic seam (BS-TALK-VIEW-2) calls the Fallout routine the pane
///     called before the seam, with the same arguments: FalloutDialoguePane, FalloutResponseWhen,
///     FalloutDialogueDetails. Public so the public record can hold it; its members are internal, so no reflective
///     walker reads them.
/// </summary>
public sealed class FalloutLineDetail : ClassicDialogueLine
{
    /// <summary>The script the row belongs to.</summary>
    internal FalloutDialogueScript Script { get; init; } = null!;

    /// <summary>The step whose walk holds the row.</summary>
    internal FalloutStep Step { get; init; } = null!;

    /// <summary>The row, as the reader read it.</summary>
    internal FalloutStepRow Row { get; init; } = null!;

    /// <inheritdoc />
    internal override string Label => Row.Label;

    /// <inheritdoc />
    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings) => FalloutDialoguePane.Speaker(Row, speakerFormId, speakerName, strings);

    /// <inheritdoc />
    internal override string? Note(IStringCatalog strings) => FalloutDialoguePane.Note(Row, strings);

    /// <inheritdoc />
    internal override ResponseWhen Conditions() => FalloutResponseWhen.Describe(this);

    /// <inheritdoc />
    internal override List<DetailRow> Details() => FalloutDialogueDetails.Row(this);

    /// <inheritdoc />
    internal override string? EndLine(IStringCatalog strings) => FalloutDialoguePane.EndLine(Step, Row, strings);

    /// <summary>
    ///     FalloutDialoguePane.CountLine over the Fallout rows among <paramref name="shown" />, in their order (the rows
    ///     the plan counted before the seam).
    /// </summary>
    /// <param name="shown">The shown rows.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The count line, or empty.</returns>
    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings) =>
        FalloutDialoguePane.CountLine(
            [.. shown.OfType<FalloutLineDetail>().Select(static line => line.Row).OfType<FalloutStepRow>()], strings);

    /// <inheritdoc />
    internal override string? OrderNote(IStringCatalog strings) => FalloutDialoguePane.OrderNote(strings);
}
