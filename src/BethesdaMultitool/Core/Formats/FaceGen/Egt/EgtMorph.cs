namespace BethesdaMultitool.Core.Formats.FaceGen.Egt;

/// <summary>
///     A single EGT texture morph basis as the engine holds it after parsing: a scale factor and per-texel int8 RGB
///     deltas in image order (top row first). The file stores each channel's rows bottom to top, padded to eight bytes;
///     <see cref="EgtReader" /> undoes both.
/// </summary>
internal sealed class EgtMorph
{
    /// <summary>Scale factor applied to all deltas before adding to texture pixels.</summary>
    public required float Scale { get; init; }

    /// <summary>Red channel deltas, length = rows * cols.</summary>
    public required sbyte[] DeltaR { get; init; }

    /// <summary>Green channel deltas, length = rows * cols.</summary>
    public required sbyte[] DeltaG { get; init; }

    /// <summary>Blue channel deltas, length = rows * cols.</summary>
    public required sbyte[] DeltaB { get; init; }
}
