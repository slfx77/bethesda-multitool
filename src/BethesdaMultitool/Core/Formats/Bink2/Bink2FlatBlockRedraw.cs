// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 13.1.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Draws the flat intra blocks again, as a smooth surface between their own dc and those of the flat
///     intra blocks around them. Only the block states are read, so the order of the blocks does not matter.
/// </summary>
internal static class Bink2FlatBlockRedraw
{
    private const int BlockSize = Bink2Plane.BlockSize;

    // The weights of section 13.1 in units of 1 / 65536. The shifts by 4, 5 and 7 are weights too: the upper
    // half of a product with 0x1000, 0x0800 or 0x0200.
    private static Vector128<short> NearWeights =>
        Vector128.Create(0x6800, 0x4800, 0x3000, 0x1C00, 0x1000, 0x0800, 0x0200, 0);

    private static Vector128<short> FarWeights =>
        Vector128.Create(0, 0x0200, 0x0800, 0x1000, 0x1C00, 0x3000, 0x4800, 0x6800);

    /// <summary>Redraws the flat intra blocks of one row of blocks.</summary>
    /// <param name="plane">The plane to draw in.</param>
    /// <param name="states">The plane's block states.</param>
    /// <param name="blockRow">The row of blocks.</param>
    /// <param name="threshold">Neighbors whose dc differs by this much or more do not count.</param>
    internal static void RedrawRow(Bink2Plane plane, ReadOnlySpan<ushort> states, int blockRow, int threshold)
    {
        var columns = plane.Stride / BlockSize;
        var lastRow = (plane.Height / BlockSize) - 1;
        var row = states.Slice(blockRow * columns, columns);
        var above = states.Slice(Math.Max(blockRow - 1, 0) * columns, columns);
        var below = states.Slice(Math.Min(blockRow + 1, lastRow) * columns, columns);
        for (var column = 0; column < columns; column++)
        {
            if (row[column] < Bink2PictureState.FlatIntra)
            {
                continue;
            }

            var own = row[column] & Bink2PictureState.DcMask;
            var left = Pick(row, column - 1, own, threshold, own);
            var right = Pick(row, column + 1, own, threshold, own);
            var surface = new Surface(
                own,
                left,
                right,
                Pick(above, column, own, threshold, own),
                Pick(above, column - 1, own, threshold, left),
                Pick(above, column + 1, own, threshold, right),
                Pick(below, column, own, threshold, own),
                Pick(below, column - 1, own, threshold, left),
                Pick(below, column + 1, own, threshold, right));

            // Without any difference the block keeps the value it was filled with.
            if (!surface.IsFlat)
            {
                Draw(surface, plane.From(blockRow * BlockSize, column * BlockSize), plane.Stride);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Pick(ReadOnlySpan<ushort> row, int column, int own, int threshold, int otherwise)
    {
        if ((uint)column >= (uint)row.Length || row[column] < Bink2PictureState.FlatIntra)
        {
            return otherwise;
        }

        var dc = row[column] & Bink2PictureState.DcMask;
        return Math.Abs(dc - own) < threshold ? dc : otherwise;
    }

    private static void Draw(in Surface surface, Span<byte> target, int stride)
    {
        var upper = MakeLine(surface.Above, surface.AboveLeft, surface.AboveRight);
        var middle = MakeLine(surface.Own, surface.Left, surface.Right);
        var lower = MakeLine(surface.Below, surface.BelowLeft, surface.BelowRight);
        var up = upper - middle;
        var down = lower - middle;
        var near = NearWeights;
        var far = FarWeights;
        for (var y = 0; y < BlockSize; y++)
        {
            var value = middle
                        + Bink2Simd.MultiplyHigh(up, Vector128.Create(near.GetElement(y)))
                        + Bink2Simd.MultiplyHigh(down, Vector128.Create(far.GetElement(y)));
            Bink2Simd.Store8(value >> 3, target[(y * stride)..]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> MakeLine(int middle, int left, int right) =>
        Vector128.Create((short)(middle + 4))
        + Bink2Simd.MultiplyHigh(Vector128.Create((short)(left - middle)), NearWeights)
        + Bink2Simd.MultiplyHigh(Vector128.Create((short)(right - middle)), FarWeights);

    private readonly record struct Surface(
        int Own,
        int Left,
        int Right,
        int Above,
        int AboveLeft,
        int AboveRight,
        int Below,
        int BelowLeft,
        int BelowRight)
    {
        /// <summary>True when all nine values are the same.</summary>
        internal bool IsFlat =>
            ((Own ^ Left) | (Own ^ Right) | (Own ^ Above) | (Own ^ AboveLeft) | (Own ^ AboveRight)
             | (Own ^ Below) | (Own ^ BelowLeft) | (Own ^ BelowRight)) == 0;
    }
}
