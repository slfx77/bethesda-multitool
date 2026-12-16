// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 5.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>What a macroblock consists of.</summary>
internal enum Bink2MacroblockKind
{
    /// <summary>Samples coded without the previous picture.</summary>
    Intra = 0,

    /// <summary>The macroblock of the previous picture at the same place.</summary>
    Copy = 1,

    /// <summary>Samples moved from the previous picture.</summary>
    Motion = 2,

    /// <summary>Samples moved from the previous picture, and the difference to them.</summary>
    MotionAndResidue = 3
}
