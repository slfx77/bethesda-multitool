// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 1.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>A run of bytes in a movie file.</summary>
/// <param name="Offset">Offset of the first byte from the start of the file.</param>
/// <param name="Length">Number of bytes.</param>
internal readonly record struct Bink2ByteRange(long Offset, int Length)
{
    /// <summary>Offset of the first byte after the run.</summary>
    internal long End => Offset + Length;
}
