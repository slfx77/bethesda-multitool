// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 5 and 10.1.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Builds the samples of a macroblock from the previous picture.</summary>
internal sealed class Bink2MotionCompensator
{
    private const int MacroblockSize = Bink2PictureLayout.MacroblockSize;
    private const int SquareSize = 16;
    private const int FilterReach = 2;
    private const int ExtraLines = 5;

    private readonly Vector256<short>[] _lines = new Vector256<short>[SquareSize + ExtraLines];

    /// <summary>Copies a macroblock from the same place of the previous picture.</summary>
    /// <param name="reference">The previous picture, after its smoothing.</param>
    /// <param name="current">The picture being decoded.</param>
    /// <param name="row">Row of the macroblock.</param>
    /// <param name="column">Column of the macroblock.</param>
    /// <param name="halfRow">
    ///     True when only the upper half belongs to the picture: the lower half then repeats the upper one.
    /// </param>
    internal static void Copy(Bink2Frame reference, Bink2Frame current, int row, int column, bool halfRow)
    {
        CopyPlane(reference[0], current[0], row, column, MacroblockSize, halfRow);
        CopyPlane(reference[1], current[1], row, column, MacroblockSize / 2, halfRow);
        CopyPlane(reference[2], current[2], row, column, MacroblockSize / 2, halfRow);
    }

    /// <summary>Predicts a macroblock with the vectors of its four squares.</summary>
    /// <param name="reference">The previous picture, after its smoothing.</param>
    /// <param name="current">The picture being decoded.</param>
    /// <param name="state">The state that holds the vectors.</param>
    /// <param name="row">Row of the macroblock.</param>
    /// <param name="column">Column of the macroblock.</param>
    /// <param name="signedLimit">True for the second form of the vector limit.</param>
    internal void Predict(
        Bink2Frame reference, Bink2Frame current, Bink2PictureState state, int row, int column, bool signedLimit)
    {
        var width = 2 * reference[0].Stride;
        var height = 2 * reference[0].ShownHeight;
        for (var square = 0; square < 4; square++)
        {
            var squareRow = (2 * row) + (square >> 1);
            var squareColumn = (2 * column) + (square & 1);
            var index = (squareRow * state.SquareStride) + squareColumn;
            var x = Limit(state.VectorsX[index] + (2 * SquareSize * squareColumn), width, signedLimit);
            var y = Limit(state.VectorsY[index] + (2 * SquareSize * squareRow), height, signedLimit);
            PredictLuma(reference[0], x, y, current[0].From(squareRow * SquareSize, squareColumn * SquareSize));
            for (var plane = 1; plane < Bink2Frame.PlaneCount; plane++)
            {
                var target = current[plane].From(squareRow * SquareSize / 2, squareColumn * SquareSize / 2);
                PredictChroma(reference[plane], x, y, target);
            }
        }
    }

    /// <summary>Limits a position, in half samples, so that the filter stays inside the picture.</summary>
    internal static int Limit(int position, int size, bool signedLimit)
    {
        var half = (position & 1) != 0;
        var range = size - (half ? 42 : 32);
        if (signedLimit)
        {
            var first = half ? 5 : 0;
            return Math.Clamp(position, first, first + range);
        }

        var low = half ? 4 : 0;
        if (position >= low && position <= low + range)
        {
            return position;
        }

        // The library compares without a sign here, so a negative position goes to the far end.
        return position >= 0 && position < low ? low : range;
    }

    private static void CopyPlane(
        Bink2Plane source, Bink2Plane target, int row, int column, int size, bool halfRow)
    {
        var stride = target.Stride;
        var from = source.From(row * size, column * size);
        var to = target.From(row * size, column * size);
        var lines = halfRow ? size / 2 : size;
        for (var y = 0; y < lines; y++)
        {
            from.Slice(y * stride, size).CopyTo(to[(y * stride)..]);
        }

        for (var y = lines; y < size; y++)
        {
            to.Slice((y - lines) * stride, size).CopyTo(to[(y * stride)..]);
        }
    }

    private static void PredictChroma(Bink2Plane source, int x, int y, Span<byte> target)
    {
        var stride = source.Stride;
        var from = source.From(y >> 2, x >> 2);
        var right = (short)(x & 3);
        var down = (short)(y & 3);
        if (right == 0 && down == 0)
        {
            for (var line = 0; line < SquareSize / 2; line++)
            {
                from.Slice(line * stride, SquareSize / 2).CopyTo(target[(line * stride)..]);
            }

            return;
        }

        // A weight of 0 takes the same sample again, so nothing outside the plane is read.
        var nextColumn = right == 0 ? 0 : 1;
        var nextRow = down == 0 ? 0 : stride;
        var rounding = Vector128.Create((short)8);
        for (var line = 0; line < SquareSize / 2; line++)
        {
            var upper = BlendColumns(from[(line * stride)..], nextColumn, right);
            var lower = BlendColumns(from[((line * stride) + nextRow)..], nextColumn, right);
            var value = ((upper * (short)(4 - down)) + (lower * down) + rounding) >> 4;
            Bink2Simd.Store8(value, target[(line * stride)..]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> BlendColumns(ReadOnlySpan<byte> samples, int nextColumn, short right) =>
        (Bink2Simd.Load8(samples) * (short)(4 - right)) + (Bink2Simd.Load8(samples[nextColumn..]) * right);

    private static void FilterRows(ReadOnlySpan<byte> source, int stride, Span<byte> target)
    {
        for (var line = 0; line < SquareSize; line++)
        {
            var from = source.Slice(line * stride, SquareSize + ExtraLines);
            Bink2Simd.Store16(FilterRow(from), target[(line * stride)..]);
        }
    }

    private static void FilterColumns(ReadOnlySpan<byte> source, int stride, Span<byte> target)
    {
        var a = Bink2Simd.Load16(source);
        var b = Bink2Simd.Load16(source[stride..]);
        var c = Bink2Simd.Load16(source[(2 * stride)..]);
        var d = Bink2Simd.Load16(source[(3 * stride)..]);
        var e = Bink2Simd.Load16(source[(4 * stride)..]);
        for (var line = 0; line < SquareSize; line++)
        {
            var f = Bink2Simd.Load16(source[((line + ExtraLines) * stride)..]);
            Bink2Simd.Store16(Filter(a, b, c, d, e, f), target[(line * stride)..]);
            a = b;
            b = c;
            c = d;
            d = e;
            e = f;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> FilterRow(ReadOnlySpan<byte> samples) => Filter(
        Bink2Simd.Load16(samples),
        Bink2Simd.Load16(samples[1..]),
        Bink2Simd.Load16(samples[2..]),
        Bink2Simd.Load16(samples[3..]),
        Bink2Simd.Load16(samples[4..]),
        Bink2Simd.Load16(samples[5..]));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> Filter(
        Vector256<short> a,
        Vector256<short> b,
        Vector256<short> c,
        Vector256<short> d,
        Vector256<short> e,
        Vector256<short> f) =>
        ((((c + d) * 19) >> 1) + ((a + f) >> 1) - ((b + e) << 1) + Vector256.Create((short)8)) >> 4;

    private void PredictLuma(Bink2Plane source, int x, int y, Span<byte> target)
    {
        var stride = source.Stride;
        var halfColumn = (x & 1) != 0;
        var halfRow = (y & 1) != 0;
        var row = (y >> 1) - (halfRow ? FilterReach : 0);
        var column = (x >> 1) - (halfColumn ? FilterReach : 0);
        ReadOnlySpan<byte> from = source.From(row, column);
        if (halfColumn)
        {
            if (halfRow)
            {
                FilterBoth(from, stride, target);
            }
            else
            {
                FilterRows(from, stride, target);
            }
        }
        else if (halfRow)
        {
            FilterColumns(from, stride, target);
        }
        else
        {
            for (var line = 0; line < SquareSize; line++)
            {
                from.Slice(line * stride, SquareSize).CopyTo(target[(line * stride)..]);
            }
        }
    }

    private void FilterBoth(ReadOnlySpan<byte> source, int stride, Span<byte> target)
    {
        Span<Vector256<short>> lines = _lines;
        for (var line = 0; line < lines.Length; line++)
        {
            lines[line] = FilterRow(source.Slice(line * stride, SquareSize + ExtraLines));
        }

        for (var line = 0; line < SquareSize; line++)
        {
            var window = lines.Slice(line, ExtraLines + 1);
            var value = Filter(window[0], window[1], window[2], window[3], window[4], window[5]);
            Bink2Simd.Store16(value, target[(line * stride)..]);
        }
    }
}
