namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>The kinds of <see cref="NifCensusWeightSignature" />, the probe's tuple shapes.</summary>
internal enum NifCensusWeightSignatureKind
{
    /// <summary>A one-element tuple naming a type (an interpolator that is not an NiFloatInterpolator, or <c>none</c>).</summary>
    Type,

    /// <summary>The <c>('const',)</c> tuple: an NiFloatInterpolator whose data is no key group.</summary>
    Constant,

    /// <summary>A two-element tuple: the key type name and the key time bits.</summary>
    Keyed
}
