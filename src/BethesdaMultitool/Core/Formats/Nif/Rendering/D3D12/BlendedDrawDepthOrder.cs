using System.Buffers;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Orders transparent draws farthest first, using registration order for equal depths.</summary>
internal static class BlendedDrawDepthOrder
{
    private const uint Sign = 0x80000000;
    private const uint Magnitude = ~Sign;

    /// <summary>Combines view-axis depth and original draw index into one unsigned sort key.</summary>
    /// <param name="depth">Clip-space W at the center of the draw bounds.</param>
    /// <param name="drawIndex">Nonnegative index in the published draw list.</param>
    /// <returns>A key ordered by descending depth, then ascending index.</returns>
    internal static ulong Pack(float depth, int drawIndex)
    {
        // Every nonfinite draw goes at the far end. Signed zeros compare equal in the renderer.
        var bits = BitConverter.SingleToUInt32Bits(float.IsFinite(depth) ? depth : float.PositiveInfinity);
        if ((bits & Magnitude) == 0)
        {
            bits = 0;
        }
        // Positive floats sort in reverse bit order. Negative floats sort in bit order after the positives.
        var rank = (bits & Sign) == 0 ? bits ^ Magnitude : bits;
        return ((ulong)rank << 32) | (uint)drawIndex;
    }

    /// <summary>Recovers view-axis depth for interleaving the sorted draw with water.</summary>
    /// <param name="key">A key produced by <see cref="Pack"/>.</param>
    /// <returns>The finite depth, or positive infinity for a draw pinned to the far end.</returns>
    internal static float Depth(ulong key)
    {
        var rank = (uint)(key >> 32);
        var bits = (rank & Sign) == 0 ? rank ^ Magnitude : rank;
        return BitConverter.UInt32BitsToSingle(bits);
    }

    /// <summary>Sorts the selected prefix and returns the original indices in submission order.</summary>
    /// <param name="keys">One packed key per selected draw, sorted in place.</param>
    /// <param name="order">Destination with room for each selected draw index.</param>
    internal static void Sort(Span<ulong> keys, Span<int> order)
    {
        if (keys.Length >= RadixThreshold)
        {
            SortByDigits(keys);
        }
        else
        {
            keys.Sort();
        }

        for (var i = 0; i < keys.Length; i++)
        {
            order[i] = unchecked((int)keys[i]);
        }
    }

    /// <summary>From this many keys on, counting by digits is faster than comparing.</summary>
    internal const int RadixThreshold = 2048;

    private const int DigitBits = 11;
    private const int DigitValues = 1 << DigitBits;
    private const int DigitCount = (64 + DigitBits - 1) / DigitBits;

    /// <summary>
    ///     Sorts ascending by counting one 11-bit digit at a time, lowest first. Each pass keeps the order of equal
    ///     digits, so the result is the same sequence a comparison sort gives. A digit every key shares is skipped.
    /// </summary>
    private static void SortByDigits(Span<ulong> keys)
    {
        var count = keys.Length;
        var scratchArray = ArrayPool<ulong>.Shared.Rent(count);
        var startsArray = ArrayPool<int>.Shared.Rent(DigitCount * DigitValues);
        try
        {
            var starts = startsArray.AsSpan(0, DigitCount * DigitValues);
            starts.Clear();
            foreach (var key in keys)
            {
                for (var digit = 0; digit < DigitCount; digit++)
                {
                    starts[(digit * DigitValues) + (int)((key >> (digit * DigitBits)) & (DigitValues - 1))]++;
                }
            }

            var source = keys;
            var target = scratchArray.AsSpan(0, count);
            for (var digit = 0; digit < DigitCount; digit++)
            {
                var digitStarts = starts.Slice(digit * DigitValues, DigitValues);
                var shift = digit * DigitBits;
                if (digitStarts[(int)((source[0] >> shift) & (DigitValues - 1))] == count)
                {
                    continue;
                }

                var next = 0;
                for (var value = 0; value < DigitValues; value++)
                {
                    var occurrences = digitStarts[value];
                    digitStarts[value] = next;
                    next += occurrences;
                }

                foreach (var key in source)
                {
                    target[digitStarts[(int)((key >> shift) & (DigitValues - 1))]++] = key;
                }

                var swap = source;
                source = target;
                target = swap;
            }

            if (source != keys)
            {
                source.CopyTo(keys);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(startsArray);
            ArrayPool<ulong>.Shared.Return(scratchArray);
        }
    }
}
