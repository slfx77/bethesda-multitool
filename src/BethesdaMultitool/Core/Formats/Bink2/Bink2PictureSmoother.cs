// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 13.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.CompilerServices;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Smooths a decoded picture: the flat intra blocks are drawn again, then the vertical edges between
///     blocks are filtered and then, on that result, the horizontal ones.
///     <para>
///         A horizontal edge changes two lines above and two below it, and its filter needs only these four
///         lines to have passed the steps before. So bands of macroblock rows can be smoothed at the same
///         time, with the edges inside each band, and the edges between two bands afterwards. The result is
///         the same as that of three passes over the whole picture.
///     </para>
/// </summary>
internal sealed class Bink2PictureSmoother
{
    private const int BlockSize = Bink2Plane.BlockSize;
    private const int FlatClass = 3;

    /// <summary>The two classes of an edge between squares that moved differently, as one number.</summary>
    private const int MovedClasses = (2 << 2) | 2;

    private readonly Bink2PictureState _state;
    private readonly Bink2SkipMasks _masks;

    /// <summary>Makes a smoother for pictures that use the given state and masks.</summary>
    internal Bink2PictureSmoother(Bink2PictureState state, Bink2SkipMasks masks)
    {
        _state = state;
        _masks = masks;
    }

    /// <summary>Smooths a band of macroblock rows, without the edge between it and the band above.</summary>
    internal void SmoothBand(Bink2Frame frame, Bink2PictureHeader header, int firstRow, int endRow)
    {
        for (var plane = 0; plane < Bink2Frame.PlaneCount; plane++)
        {
            var blocks = GetBlocksPerMacroblock(plane);
            var first = firstRow * blocks;
            var end = Math.Min(endRow * blocks, frame[plane].ShownHeight / BlockSize);
            for (var row = first; row < end; row++)
            {
                if (header.RedrawThreshold > 0)
                {
                    Bink2FlatBlockRedraw.RedrawRow(
                        frame[plane], _state.GetBlocks(plane), row, header.RedrawThreshold);
                }

                if (header.SmoothsColumnEdges)
                {
                    SmoothColumnEdges(frame[plane], plane, row);
                }

                if (header.SmoothsRowEdges && row > first)
                {
                    SmoothRowEdge(frame[plane], plane, row);
                }
            }
        }
    }

    /// <summary>Smooths the edge between a band and the one above it, after both were smoothed.</summary>
    internal void SmoothBandBorder(Bink2Frame frame, Bink2PictureHeader header, int firstRow)
    {
        if (!header.SmoothsRowEdges)
        {
            return;
        }

        for (var plane = 0; plane < Bink2Frame.PlaneCount; plane++)
        {
            SmoothRowEdge(frame[plane], plane, firstRow * GetBlocksPerMacroblock(plane));
        }
    }

    private static int GetBlocksPerMacroblock(int plane) => plane == 0 ? 4 : 2;

    /// <summary>
    ///     The classes that count at an edge with at least one intra block, as one number: the one before
    ///     the edge times 4, and the one after it. 0 when the edge is left alone.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetOwnClasses(int before, int after)
    {
        var classBefore = (before >> Bink2PictureState.ClassShift) & FlatClass;
        var classAfter = (after >> Bink2PictureState.ClassShift) & FlatClass;
        return (classBefore & classAfter) == FlatClass ? 0 : (classBefore << 2) | classAfter;
    }

    private void SmoothColumnEdges(Bink2Plane plane, int planeNumber, int row)
    {
        var columns = plane.Stride / BlockSize;
        var states = _state.GetBlocks(planeNumber).AsSpan(row * columns, columns);
        var shift = planeNumber == 0 ? 1 : 0;
        var squares = (row >> shift) * _state.SquareStride;
        var lines = plane.From(row * BlockSize, 0);
        for (var column = 1; column < columns; column++)
        {
            int before = states[column - 1];
            int after = states[column];
            int classes;
            if (((before | after) & Bink2PictureState.IntraMark) != 0)
            {
                classes = GetOwnClasses(before, after);
            }
            else
            {
                // Only edges between squares of 16 x 16 luma samples can have different vectors.
                var square = squares + (column >> shift);
                classes = (column & shift) == 0 && VectorsDiffer(square - 1, square) ? MovedClasses : 0;
            }

            if (classes != 0 && !_masks.SkipsColumnEdge(column << (1 - shift)))
            {
                Bink2EdgeFilter.FilterColumnEdge(
                    lines[((column * BlockSize) - 2)..], plane.Stride, classes >> 2, classes & FlatClass);
            }
        }
    }

    private void SmoothRowEdge(Bink2Plane plane, int planeNumber, int row)
    {
        var shift = planeNumber == 0 ? 1 : 0;
        if (_masks.SkipsRowEdge(row << (1 - shift)))
        {
            return;
        }

        var columns = plane.Stride / BlockSize;
        var blocks = _state.GetBlocks(planeNumber);
        var above = blocks.AsSpan((row - 1) * columns, columns);
        var below = blocks.AsSpan(row * columns, columns);
        var squares = (row >> shift) * _state.SquareStride;
        var lines = plane.From((row * BlockSize) - 2, 0);
        for (var column = 0; column < columns; column++)
        {
            int before = above[column];
            int after = below[column];
            int classes;
            if (((before | after) & Bink2PictureState.IntraMark) != 0)
            {
                classes = GetOwnClasses(before, after);
            }
            else
            {
                var square = squares + (column >> shift);
                classes = (row & shift) == 0 && VectorsDiffer(square - _state.SquareStride, square)
                    ? MovedClasses
                    : 0;
            }

            if (classes != 0)
            {
                Bink2EdgeFilter.FilterRowEdge(
                    lines[(column * BlockSize)..], plane.Stride, classes >> 2, classes & FlatClass);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool VectorsDiffer(int first, int second)
    {
        var x = _state.VectorsX;
        var y = _state.VectorsY;
        return Math.Abs(x[first] - x[second]) > 1 || Math.Abs(y[first] - y[second]) > 1;
    }
}
