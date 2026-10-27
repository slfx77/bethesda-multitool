namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>How a NIF shape's transparency is rasterized, derived from its NiAlphaProperty.</summary>
internal enum NifAlphaRenderMode
{
    Opaque,
    Cutout,
    Blend,

    /// <summary>
    ///     Alpha-to-coverage: pixels are alpha-tested against a stochastic per-pixel threshold
    ///     (Bayer 2x2 in screen space). Pass = opaque write with depth, fail = discard. Combined
    ///     with the supersampled rasterization buffer + downsample (or hardware MSAA on the GPU),
    ///     this produces coverage-based edges without blend stacking. Admission is profile-specific:
    ///     original Skyrim's blend-only hairlines and brows use ordinary <see cref="Blend" />.
    /// </summary>
    AlphaToCoverage
}
