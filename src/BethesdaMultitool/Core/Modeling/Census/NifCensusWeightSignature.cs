namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The weight curve of one morph interpolator, the probe's <c>_float_signature</c>: the interpolator's type when it
///     is not an NiFloatInterpolator (<c>none</c> when the reference names no block), <c>const</c> when its data is not a
///     key group, else the group's key type name (null for an empty group) and its key time bits. Two keyed signatures are
///     equal when both parts are equal.
/// </summary>
/// <param name="Kind">The signature kind.</param>
/// <param name="TypeName">The interpolator type (<see cref="NifCensusWeightSignatureKind.Type" />), or null.</param>
/// <param name="KeyTypeName">The key type name of a keyed signature (null for an empty group), or null.</param>
/// <param name="Times">The key time bits of a keyed signature, comma-joined hexadecimal, or empty.</param>
internal sealed record NifCensusWeightSignature(
    NifCensusWeightSignatureKind Kind,
    string? TypeName,
    string? KeyTypeName,
    string Times)
{
    /// <summary>The signature of a reference that names no block.</summary>
    public static NifCensusWeightSignature None { get; } = new(NifCensusWeightSignatureKind.Type, "none", null, "");

    /// <summary>The signature of an interpolator whose data is not a key group.</summary>
    public static NifCensusWeightSignature Constant { get; } = new(NifCensusWeightSignatureKind.Constant, null, null, "");
}
