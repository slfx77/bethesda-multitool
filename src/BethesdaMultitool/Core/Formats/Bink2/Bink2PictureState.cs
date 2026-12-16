// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 5, 8.4 and 10.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     What the macroblocks of the current picture leave behind for their neighbors and for the smoothing:
///     the state word of every block, the vectors of every square and both quantizers of every macroblock.
/// </summary>
/// <remarks>
///     A block state holds the block's dc in bits 0 to 12, its class in bits 13 and 14 and the intra mark in
///     bit 15. A block that is not intra has the state 0, which is also class 0.
/// </remarks>
internal sealed class Bink2PictureState
{
    /// <summary>The bits of a block state that hold the dc.</summary>
    internal const int DcMask = 0x1FFF;

    /// <summary>Position of the class in a block state.</summary>
    internal const int ClassShift = 13;

    /// <summary>The bit of a block state that marks an intra block.</summary>
    internal const int IntraMark = 0x8000;

    /// <summary>The smallest state of an intra block without any coefficient (class 3).</summary>
    internal const int FlatIntra = IntraMark | (3 << ClassShift);

    private readonly ushort[][] _blocks;

    /// <summary>Makes the state of a picture of the given layout.</summary>
    internal Bink2PictureState(Bink2PictureLayout layout)
    {
        MacroblockStride = layout.MacroblockColumns;
        var macroblocks = layout.MacroblockColumns * layout.MacroblockRows;
        _blocks = [new ushort[macroblocks * 16], new ushort[macroblocks * 4], new ushort[macroblocks * 4]];
        VectorsX = new int[macroblocks * 4];
        VectorsY = new int[macroblocks * 4];
        IntraQuantizers = new byte[macroblocks];
        ResidueQuantizers = new byte[macroblocks];
    }

    /// <summary>Macroblocks in a row.</summary>
    internal int MacroblockStride { get; }

    /// <summary>Squares of 16 x 16 luma samples in a row, which is also the chroma blocks in a row.</summary>
    internal int SquareStride => MacroblockStride * 2;

    /// <summary>The x parts of the squares' vectors, row by row.</summary>
    internal int[] VectorsX { get; }

    /// <summary>The y parts of the squares' vectors, row by row.</summary>
    internal int[] VectorsY { get; }

    /// <summary>The intra quantizers of the macroblocks.</summary>
    internal byte[] IntraQuantizers { get; }

    /// <summary>The residue quantizers of the macroblocks.</summary>
    internal byte[] ResidueQuantizers { get; }

    /// <summary>The block states of a plane, row by row.</summary>
    internal ushort[] GetBlocks(int plane) => _blocks[plane];

    /// <summary>The state of an intra block.</summary>
    /// <param name="dc">The block's dc, from 0 to 2047.</param>
    /// <param name="coefficientCount">The number of coefficients read for the block.</param>
    internal static ushort MakeIntra(int dc, int coefficientCount) =>
        (ushort)(IntraMark | (Classify(coefficientCount) << ClassShift) | dc);

    /// <summary>The class of a block by the number of its coefficients.</summary>
    internal static int Classify(int coefficientCount) => coefficientCount switch
    {
        0 => 3,
        <= 3 => 2,
        <= 7 => 1,
        _ => 0
    };
}
