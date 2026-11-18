namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>One finding of an Oblivion PSP block resource reader.</summary>
/// <param name="Class">A value finding or a content note.</param>
/// <param name="Check">
///     The id of the layout study's check the finding repeats (<c>C9</c>, <c>C14</c>), so that a reader's findings and the
///     study's census can be compared check by check.
/// </param>
/// <param name="Text">The finding, one sentence.</param>
/// <param name="BlockOffset">The block offset of the record or field it is about.</param>
internal sealed record OblivionPspFinding(OblivionPspFindingClass Class, string Check, string Text, int BlockOffset);
