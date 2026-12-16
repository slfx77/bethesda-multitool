// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 5 and 6.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Predicts and reads the quantizers of macroblocks.</summary>
internal static class Bink2QuantizerReader
{
    private const int FirstPrediction = 16;

    /// <summary>Predicts a macroblock's quantizer from its neighbors in the slice.</summary>
    /// <param name="quantizers">The quantizers of the picture's macroblocks.</param>
    /// <param name="index">Index of the macroblock.</param>
    /// <param name="stride">Macroblocks in a row.</param>
    /// <param name="hasLeft">True when there is a macroblock at the left.</param>
    /// <param name="hasAbove">True when the slice has a macroblock above.</param>
    internal static int Predict(
        ReadOnlySpan<byte> quantizers, int index, int stride, bool hasLeft, bool hasAbove)
    {
        if (!hasAbove)
        {
            return hasLeft ? quantizers[index - 1] : FirstPrediction;
        }

        int above = quantizers[index - stride];
        return hasLeft
            ? Bink2Math.Median(quantizers[index - 1], above, quantizers[index - stride - 1])
            : above;
    }

    /// <summary>Reads a difference and returns the new quantizer.</summary>
    internal static int Read(ref Bink2BitReader bits, int prediction)
    {
        var zeros = BitOperations.TrailingZeroCount(bits.Peek() | 0x10);
        int magnitude;
        if (zeros < 4)
        {
            bits.Skip(zeros + 1);
            magnitude = zeros < 3 ? zeros : 3 + bits.Read(1);
        }
        else
        {
            bits.Skip(4);
            magnitude = 5 + bits.Read(5);
        }

        if (magnitude != 0 && bits.ReadFlag())
        {
            magnitude = -magnitude;
        }

        var quantizer = (prediction + magnitude) & 255;
        if (quantizer > Bink2Tables.LargestQuantizer)
        {
            throw new InvalidDataException($"A macroblock has the quantizer {quantizer}, which does not exist.");
        }

        return quantizer;
    }
}
