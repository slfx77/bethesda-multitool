// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 10.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Reads the vectors of macroblocks and keeps them, with their prediction from the neighbors.</summary>
internal static class Bink2VectorReader
{
    private const int Squares = 4;
    private const int FirstLongCode = 4;
    private const int LongestZeroRun = 16;

    /// <summary>Reads the vectors of a macroblock: one for the whole, or one for each of its four squares.</summary>
    internal static void Read(
        ref Bink2BitReader bits, Bink2PictureState state, int row, int column, bool hasAbove)
    {
        var single = bits.ReadFlag();
        var count = single ? 1 : Squares;
        Span<int> differences = stackalloc int[2 * Squares];
        for (var i = 0; i < count; i++)
        {
            differences[i] = ReadDifference(ref bits);
        }

        for (var i = 0; i < count; i++)
        {
            differences[Squares + i] = ReadDifference(ref bits);
        }

        Store(state, row, column, hasAbove, differences, single);
    }

    /// <summary>Keeps the predicted vectors for an intra macroblock, which has none of its own.</summary>
    internal static void StorePrediction(Bink2PictureState state, int row, int column, bool hasAbove)
    {
        Span<int> differences = stackalloc int[2 * Squares];
        differences.Clear();
        Store(state, row, column, hasAbove, differences, false);
    }

    /// <summary>Keeps four zero vectors.</summary>
    internal static void StoreZero(Bink2PictureState state, int row, int column)
    {
        var stride = state.SquareStride;
        var index = 2 * ((row * stride) + column);
        state.VectorsX.AsSpan(index, 2).Clear();
        state.VectorsY.AsSpan(index, 2).Clear();
        state.VectorsX.AsSpan(index + stride, 2).Clear();
        state.VectorsY.AsSpan(index + stride, 2).Clear();
    }

    private static void Store(
        Bink2PictureState state, int row, int column, bool hasAbove, ReadOnlySpan<int> differences, bool single)
    {
        var stride = state.SquareStride;
        var index = 2 * ((row * stride) + column);
        StorePart(state.VectorsX, index, stride, column > 0, hasAbove, differences[..Squares], single);
        StorePart(state.VectorsY, index, stride, column > 0, hasAbove, differences[Squares..], single);
    }

    private static void StorePart(
        Span<int> part, int index, int stride, bool hasLeft, bool hasAbove, ReadOnlySpan<int> d, bool single)
    {
        var v0 = PredictFirst(part, index, stride, hasLeft, hasAbove) + d[0];
        var v1 = v0;
        var v2 = v0;
        var v3 = v0;
        if (!single)
        {
            if (hasAbove)
            {
                var above2 = part[index - stride];
                v1 = Bink2Math.Median(above2, v0, part[index - stride + 1]) + d[1];
                v2 = hasLeft
                    ? Bink2Math.Median(part[index - 1], v0, part[index + stride - 1])
                    : Bink2Math.Median(v0, v1, above2);
                v2 += d[2];
            }
            else if (hasLeft)
            {
                var left1 = part[index - 1];
                v2 = Bink2Math.Median(left1, v0, part[index + stride - 1]) + d[2];
                v1 = Bink2Math.Median(v0, v2, left1) + d[1];
            }
            else
            {
                v1 = v0 + d[1];
                v2 = v0 + d[2];
            }

            v3 = Bink2Math.Median(v0, v1, v2) + d[3];
        }

        part[index] = v0;
        part[index + 1] = v1;
        part[index + stride] = v2;
        part[index + stride + 1] = v3;
    }

    private static int PredictFirst(ReadOnlySpan<int> part, int index, int stride, bool hasLeft, bool hasAbove)
    {
        if (hasAbove)
        {
            return hasLeft
                ? Bink2Math.Median(part[index - stride], part[index - 1], part[index - stride - 1])
                : Bink2Math.Median(part[index - (2 * stride)], part[index - stride], part[index - stride + 1]);
        }

        return hasLeft
            ? Bink2Math.Median(part[index - 2], part[index - 1], part[index + stride - 1])
            : 0;
    }

    private static int ReadDifference(ref Bink2BitReader bits)
    {
        var word = bits.Peek();
        int entry = Bink2LookupTables.VectorDifferences[
            (int)(word & ((1 << Bink2LookupTables.VectorCodeBits) - 1))];
        if (entry != 0)
        {
            bits.Skip(entry & 15);
            return (entry >> 4) - Bink2LookupTables.VectorBias;
        }

        var zeros = BitOperations.TrailingZeroCount(word | (1ul << LongestZeroRun));
        if (zeros < FirstLongCode)
        {
            throw new InvalidDataException("A vector of the picture has a code that does not exist.");
        }

        bits.Skip(zeros < LongestZeroRun ? zeros + 1 : LongestZeroRun);
        var value = bits.Read(zeros) + (1 << zeros) - 1;
        return (value >> 1) ^ -(value & 1);
    }
}
