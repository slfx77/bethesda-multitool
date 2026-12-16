// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 8.5.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     The order of the blocks in a macroblock: groups of four in reading order, and the blocks of a group
///     in reading order. The four chroma blocks are the first group.
/// </summary>
internal static class Bink2BlockOrder
{
    /// <summary>The row, inside the macroblock, of a block by its number.</summary>
    internal static int GetRow(int block) => ((block >> 2) & 2) | ((block >> 1) & 1);

    /// <summary>The column, inside the macroblock, of a block by its number.</summary>
    internal static int GetColumn(int block) => ((block >> 1) & 2) | (block & 1);
}
