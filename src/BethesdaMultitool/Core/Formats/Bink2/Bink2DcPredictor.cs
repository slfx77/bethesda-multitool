// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 9.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Predicts the dc values of a macroblock's plane from the blocks decoded before. The grid holds the
///     macroblock's own blocks and, around them, the last blocks of the macroblocks at the left and above.
/// </summary>
internal sealed class Bink2DcPredictor
{
    private const int GridStride = 5;
    private const int IntraStart = 1024;
    private const int IntraLimit = 2047;

    private readonly int[] _grid = new int[GridStride * GridStride];
    private bool _hasLeft;
    private bool _hasAbove;
    private int _start;
    private int _low;
    private int _high;

    /// <summary>Starts a plane of residue, which looks at nothing outside its macroblock.</summary>
    internal void StartResidue(int limit)
    {
        _hasLeft = false;
        _hasAbove = false;
        _start = 0;
        _low = -limit;
        _high = limit;
    }

    /// <summary>Starts a plane of an intra macroblock.</summary>
    /// <param name="plane">The plane being decoded.</param>
    /// <param name="states">The plane's block states.</param>
    /// <param name="blockRow">Row of the macroblock's first block.</param>
    /// <param name="blockColumn">Column of the macroblock's first block.</param>
    /// <param name="blocks">Blocks on each side of the macroblock: 4 for luma, 2 for chroma.</param>
    /// <param name="hasAbove">True when the slice has a macroblock above.</param>
    internal void StartIntra(
        Bink2Plane plane, ReadOnlySpan<ushort> states, int blockRow, int blockColumn, int blocks, bool hasAbove)
    {
        _hasLeft = blockColumn > 0;
        _hasAbove = hasAbove;
        _start = IntraStart;
        _low = 0;
        _high = IntraLimit;
        if (_hasLeft)
        {
            for (var row = 0; row < blocks; row++)
            {
                _grid[(row + 1) * GridStride] = GetNeighbor(plane, states, blockRow + row, blockColumn - 1);
            }
        }

        if (hasAbove)
        {
            for (var column = 0; column < blocks; column++)
            {
                _grid[column + 1] = GetNeighbor(plane, states, blockRow - 1, blockColumn + column);
            }
        }

        if (_hasLeft && hasAbove)
        {
            _grid[0] = GetNeighbor(plane, states, blockRow - 1, blockColumn - 1);
        }
    }

    /// <summary>Predicts a block's dc, adds its difference and keeps the result for the blocks after it.</summary>
    internal int Decode(int row, int column, int difference)
    {
        var index = ((row + 1) * GridStride) + column + 1;
        var value = Math.Clamp(Predict(index, row, column) + difference, _low, _high);
        _grid[index] = value;
        return value;
    }

    /// <summary>
    ///     The value a block of copied or moved samples has as a neighbor: eight times its average. The rows
    ///     are halved three times, with rounding up, and the eight values left are added.
    /// </summary>
    internal static int MeasureBlock(ReadOnlySpan<byte> samples, int stride)
    {
        var one = Vector128.Create((short)1);
        var rows0 = AverageRows(samples, stride, 0, one);
        var rows2 = AverageRows(samples, stride, 2, one);
        var rows4 = AverageRows(samples, stride, 4, one);
        var rows6 = AverageRows(samples, stride, 6, one);
        var upper = (rows0 + rows2 + one) >> 1;
        var lower = (rows4 + rows6 + one) >> 1;
        return Vector128.Sum((upper + lower + one) >> 1);
    }

    private static Vector128<short> AverageRows(
        ReadOnlySpan<byte> samples, int stride, int row, Vector128<short> one) =>
        (Bink2Simd.Load8(samples[(row * stride)..]) + Bink2Simd.Load8(samples[((row + 1) * stride)..]) + one) >> 1;

    private static int GetNeighbor(Bink2Plane plane, ReadOnlySpan<ushort> states, int blockRow, int blockColumn)
    {
        int state = states[(blockRow * (plane.Stride / Bink2Plane.BlockSize)) + blockColumn];
        return (state & Bink2PictureState.IntraMark) != 0
            ? state & Bink2PictureState.DcMask
            : MeasureBlock(
                plane.From(blockRow * Bink2Plane.BlockSize, blockColumn * Bink2Plane.BlockSize), plane.Stride);
    }

    private int Predict(int index, int row, int column)
    {
        var hasLeft = column > 0 || _hasLeft;
        var hasAbove = row > 0 || _hasAbove;
        if (hasLeft && hasAbove)
        {
            var left = _grid[index - 1];
            var above = _grid[index - GridStride];
            var corner = _grid[index - GridStride - 1];
            return Math.Clamp(
                left + above - corner,
                Math.Min(Math.Min(left, above), corner),
                Math.Max(Math.Max(left, above), corner));
        }

        if (hasLeft)
        {
            return (column & 1) != 0
                ? _grid[index - 1]
                : Bink2Math.Between(_grid[index - 1], _grid[index - 1 + GridStride]);
        }

        return hasAbove ? Bink2Math.Between(_grid[index - GridStride], _grid[index - GridStride + 1]) : _start;
    }
}
