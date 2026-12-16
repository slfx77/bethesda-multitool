// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 8.1 and 8.2.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.CompilerServices;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Reads the DC differences and the coefficients of blocks.</summary>
internal static class Bink2CoefficientReader
{
    private const int LongSkipCode = 11;
    private const int EndCode = 12;
    private const int ChainCode = 13;
    private const int ChainLength = 7;

    /// <summary>Reads the DC differences of a macroblock's plane, scaled by its quantizer.</summary>
    /// <param name="bits">The slice's bits.</param>
    /// <param name="quantizer">The macroblock's quantizer.</param>
    /// <param name="differences">Receives one difference for each block, in block order.</param>
    /// <returns>False when all differences are 0.</returns>
    internal static bool ReadDcDifferences(ref Bink2BitReader bits, int quantizer, Span<int> differences)
    {
        if (!bits.ReadFlag())
        {
            differences.Clear();
            return false;
        }

        var scale = Bink2Tables.DcScale[Math.Max(Bink2Tables.SmallestDcQuantizer, quantizer)];
        for (var i = 0; i < differences.Length; i++)
        {
            var word = bits.Peek();
            var ones = Bink2BitReader.CountOnes(word);
            word >>= ones + 1;
            var used = ones + 1;
            var value = ones;
            if (ones > 3)
            {
                var extra = ones - 3;
                value = (1 << extra) + 2 + (int)(word & ((1ul << extra) - 1));
                word >>= extra;
                used += extra;
            }

            var magnitude = ((value * scale) + 512) >> 10;
            if (value != 0)
            {
                used++;
                magnitude = (word & 1) != 0 ? -magnitude : magnitude;
            }

            bits.Skip(used);
            differences[i] = magnitude;
        }

        return true;
    }

    /// <summary>Reads the coefficients of one block beyond the DC.</summary>
    /// <param name="bits">The slice's bits.</param>
    /// <param name="runs">The run code lookup the block's pattern selects.</param>
    /// <param name="weights">The 64 weights of the quantizer, in coding order.</param>
    /// <param name="coefficients">The block's 64 coefficients, all 0 before.</param>
    /// <returns>The number of coefficients read.</returns>
    internal static int ReadBlock(
        ref Bink2BitReader bits, ReadOnlySpan<ushort> runs, ReadOnlySpan<int> weights, Span<short> coefficients)
    {
        var scan = Bink2Tables.Scan;
        var position = 1;
        var count = 0;
        var chained = 0;
        while (position < Bink2LookupTables.BlockSize)
        {
            // One peek holds a run code (15 bits at most) and a coefficient (22 bits at most).
            var word = bits.Peek();
            if (chained == 0)
            {
                int entry = runs[(int)(word & ((1 << Bink2LookupTables.RunCodeBits) - 1))];
                var length = entry & 15;
                var code = entry >> 4;
                word >>= length;
                bits.Skip(length);
                if (code < LongSkipCode)
                {
                    position += code;
                }
                else if (code == EndCode)
                {
                    break;
                }
                else if (code == ChainCode)
                {
                    chained = ChainLength;
                }
                else
                {
                    position += (int)(word & 63);
                    word >>= 6;
                    bits.Skip(6);
                }

                if (position >= Bink2LookupTables.BlockSize)
                {
                    break;
                }
            }

            chained = Math.Max(chained - 1, 0);
            var level = ReadLevel(ref bits, word);
            coefficients[scan[position]] = (short)(((level * weights[position]) + 64) >> 7);
            position++;
            count++;
        }

        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadLevel(ref Bink2BitReader bits, ulong word)
    {
        var ones = Bink2BitReader.CountOnes(word);
        word >>= ones + 1;
        var used = ones + 2;
        var magnitude = ones + 1;
        if (ones > 2)
        {
            var extra = ones - 2;
            magnitude = (1 << extra) + 2 + (int)(word & ((1ul << extra) - 1));
            word >>= extra;
            used += extra;
        }

        bits.Skip(used);
        var sign = -(int)(word & 1);
        return (magnitude ^ sign) - sign;
    }
}
