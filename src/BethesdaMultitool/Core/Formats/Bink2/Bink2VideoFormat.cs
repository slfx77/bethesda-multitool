// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 1, 3 and 14.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     The header facts the picture decoder needs. The constructor of <see cref="Bink2PictureLayout" />
///     refuses the combinations the decoder does not support.
/// </summary>
/// <param name="Version">The version letter: <c>g</c>, <c>j</c> or <c>n</c>.</param>
/// <param name="Width">Width of the picture in pixels.</param>
/// <param name="Height">Height of the picture in pixels.</param>
/// <param name="Flags">The header flags.</param>
internal readonly record struct Bink2VideoFormat(char Version, int Width, int Height, uint Flags)
{
    /// <summary>The header flag for full-range color.</summary>
    internal const uint FullRangeFlag = 0x10;

    /// <summary>The header flag for pictures without chroma planes. No measured movie sets it.</summary>
    internal const uint GrayscaleFlag = 0x0002_0000;

    /// <summary>The header flag for an alpha plane. No measured movie sets it.</summary>
    internal const uint AlphaPlaneFlag = 0x0010_0000;

    /// <summary>True when the samples use the full range from 0 to 255.</summary>
    internal bool IsFullRange => (Flags & FullRangeFlag) != 0;
}
