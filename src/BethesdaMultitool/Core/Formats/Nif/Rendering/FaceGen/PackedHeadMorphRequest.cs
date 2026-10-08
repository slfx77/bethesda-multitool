using BethesdaMultitool.Core.Formats.FaceGen.Egm;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;

/// <summary>
///     Static FaceGen morph inputs used by the packed base-head extraction path.
/// </summary>
internal sealed class PackedHeadMorphRequest
{
    public required EgmDocument Egm { get; init; }
    public float[]? SymmetricCoeffs { get; init; }
    public float[]? AsymmetricCoeffs { get; init; }
}
