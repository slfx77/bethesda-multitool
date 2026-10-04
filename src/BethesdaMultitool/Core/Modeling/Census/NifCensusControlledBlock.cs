namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     One NiControllerSequence controlled block as the census reads it: its interpolator and controller references and,
///     when known, its five strings. They come from the sequence's <c>bmt.nif.animation.clip</c> row when the reader
///     produced one (which resolves a 20.0.0.4 sequence's palette offsets too), else from the block's own
///     <c>Controlled Blocks</c> field while it is inline.
/// </summary>
/// <param name="InterpolatorRef">The Interpolator reference (-1 for none).</param>
/// <param name="ControllerRef">The Controller reference (-1 for none).</param>
/// <param name="NodeName">The Node Name text, or null for none.</param>
/// <param name="ControllerType">The Controller Type text, or null for none.</param>
/// <param name="ControllerId">The Controller ID text, or null for none.</param>
/// <param name="InterpolatorId">The Interpolator ID text, or null for none.</param>
/// <param name="HasStrings">False when the strings could not be read (a palette offset without a clip row).</param>
internal sealed record NifCensusControlledBlock(
    long InterpolatorRef,
    long ControllerRef,
    string? NodeName,
    string? ControllerType,
    string? ControllerId,
    string? InterpolatorId,
    bool HasStrings);
