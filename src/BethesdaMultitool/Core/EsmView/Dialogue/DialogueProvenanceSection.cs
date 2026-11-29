namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     One record's part of a <see cref="DialogueProvenancePlan" />: its title ("This response (INFO 0x0012ABCD)"),
///     its rows (DialogueProvenanceRows), or, for a FormID the dump's records do not hold, no rows and the note saying
///     so.
/// </summary>
/// <param name="Title">The section's heading.</param>
/// <param name="Rows">The record's labelled rows, each only where it has a value.</param>
/// <param name="Note">The sentence shown under the heading in place of rows, or null.</param>
internal sealed record DialogueProvenanceSection(
    string Title,
    IReadOnlyList<DialogueRecordDetailBuilder.DetailRow> Rows,
    string? Note = null);
