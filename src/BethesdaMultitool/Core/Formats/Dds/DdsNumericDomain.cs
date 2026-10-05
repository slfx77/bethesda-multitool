namespace BethesdaMultitool.Core.Formats.Dds;

/// <summary>
///     The numeric domain a DDS pixel format's samples decode to, as its DXGI_FORMAT suffix (or the legacy code that
///     stands for it) states it (cut-2 plan TEXTURES-BC, slice T1). It says what a decoder must produce, independent of
///     the color space and of whether any writer can hold it.
/// </summary>
internal enum DdsNumericDomain
{
    /// <summary>Not stated: a typeless DXGI format leaves the domain to the view that reads it.</summary>
    Unknown,

    /// <summary>Unsigned normalized (<c>_UNORM</c>, <c>_UNORM_SRGB</c>): each channel decodes to [0, 1].</summary>
    Unorm,

    /// <summary>Signed normalized (<c>_SNORM</c>): each channel decodes to [-1, 1].</summary>
    Snorm,

    /// <summary>Signed floating point (<c>_FLOAT</c>, BC6H_SF16): half or single precision, unbounded.</summary>
    Float,

    /// <summary>Floating point without a sign bit (BC6H_UF16, R11G11B10_FLOAT): zero and above, unbounded.</summary>
    UnsignedFloat
}
