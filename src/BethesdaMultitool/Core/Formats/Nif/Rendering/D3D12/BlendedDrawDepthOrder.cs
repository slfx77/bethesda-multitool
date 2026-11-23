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
        keys.Sort();
        for (var i = 0; i < keys.Length; i++)
        {
            order[i] = unchecked((int)keys[i]);
        }
    }
}
