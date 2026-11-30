namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The Fallout or Fallout 2 row a Dialogue view record stands for (<c>DialogueRecord.Fallout</c>, F12-DIALOGUE-GUI
///     section 3): a line, a float, a run-time call, "No new line" or "No reply follows." of one step. The record is a
///     view row, never a stored record: it lives only in the Dialogue tab's tree. Public so the public record can hold
///     it; its members are internal, so no reflective walker reads them.
/// </summary>
public sealed class FalloutLineDetail
{
    /// <summary>The script the row belongs to.</summary>
    internal FalloutDialogueScript Script { get; init; } = null!;

    /// <summary>The step whose walk holds the row.</summary>
    internal FalloutStep Step { get; init; } = null!;

    /// <summary>The row, as the reader read it.</summary>
    internal FalloutStepRow Row { get; init; } = null!;
}
