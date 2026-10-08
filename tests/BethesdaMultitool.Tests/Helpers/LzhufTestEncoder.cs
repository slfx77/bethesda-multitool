namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     A literal-only LZHUF encoder for test fixtures (Arena .MIF voxel planes, type-08 images): every byte is written as
///     its adaptive-Huffman code, the leaf-to-root path read root first, and the tree then updated exactly as a decoder
///     updates it after decoding that symbol, so <c>LzhufCodec.Decompress</c> returns the input. No match is ever emitted,
///     which keeps the encoder small; the output is about 9/8 of the input.
/// </summary>
/// <remarks>
///     <para>
///         Restated from the Okumura/Yoshizaki LZHUF scheme the production decoder ports (314 symbols, 627 tree slots, the
///         root at slot 626, children of a slot at the even slot it points to and the next, leaves stored as 627 + symbol),
///         sharing no code with it. Like the decoder it keeps 16-bit frequency counters and never rebuilds the tree, which
///         only matters past about 32K symbols.
///     </para>
///     <para>
///         Pinned: "AAB" encodes to E6 E2 F3 80, the vector <c>LzhufCodecTests</c> hand-derived and the MIF tests already
///         decode; the round trip through the production decoder is checked in <c>ArenaSceneFixtureTests</c>. A Python
///         mirror of both directions round-tripped 200 random streams of up to 3,000 bytes before this was written.
///     </para>
/// </remarks>
internal static class LzhufTestEncoder
{
    private const int CharCount = 314;
    private const int TreeSize = 627;
    private const int RootIndex = 626;
    private const int LeafBase = 627;

    /// <summary>Encodes bytes as literals (see the type remarks).</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The LZHUF stream, its last byte padded with zero bits.</returns>
    public static byte[] Compress(ReadOnlySpan<byte> data)
    {
        var parent = new ushort[TreeSize + CharCount];
        var tree = new ushort[TreeSize];
        var frequency = new ushort[TreeSize];
        Initialize(parent, tree, frequency);
        var bits = new List<bool>(data.Length * 10);
        var path = new List<bool>(16);
        foreach (var value in data)
        {
            path.Clear();
            int slot = parent[LeafBase + value];
            while (slot != RootIndex)
            {
                // Siblings occupy an even slot and the next one, so the low bit is the branch taken to reach this slot.
                path.Add((slot & 1) != 0);
                slot = parent[slot];
            }

            for (var i = path.Count - 1; i >= 0; i--)
            {
                bits.Add(path[i]);
            }

            Update(LeafBase + value, parent, tree, frequency);
        }

        var output = new byte[(bits.Count + 7) / 8];
        for (var i = 0; i < bits.Count; i++)
        {
            if (bits[i])
            {
                output[i >> 3] |= (byte)(0x80 >> (i & 7));
            }
        }

        return output;
    }

    /// <summary>The uniform starting tree: 314 leaves of frequency 1, paired bottom-up, the root at slot 626.</summary>
    private static void Initialize(ushort[] parent, ushort[] tree, ushort[] frequency)
    {
        for (var i = 0; i < RootIndex; i++)
        {
            parent[i] = (ushort)((i >> 1) + CharCount);
        }

        parent[RootIndex] = 0;
        for (var symbol = 0; symbol < CharCount; symbol++)
        {
            parent[LeafBase + symbol] = (ushort)symbol;
            tree[symbol] = (ushort)(LeafBase + symbol);
            frequency[symbol] = 1;
        }

        for (var i = CharCount; i < TreeSize; i++)
        {
            var first = 2 * (i - CharCount);
            tree[i] = (ushort)first;
            frequency[i] = (ushort)(frequency[first] + frequency[first + 1]);
        }
    }

    /// <summary>Counts one more of a symbol and keeps the slots ordered by frequency, as the decoder does after it.</summary>
    private static void Update(int leaf, ushort[] parent, ushort[] tree, ushort[] frequency)
    {
        int slot = parent[leaf];
        do
        {
            var counted = (ushort)(frequency[slot] + 1);
            frequency[slot] = counted;
            var next = slot + 1;
            if (next < TreeSize && frequency[next] < counted)
            {
                do
                {
                    next++;
                } while (next < TreeSize && frequency[next] < counted);

                next--;
                frequency[slot] = frequency[next];
                frequency[next] = counted;
                (tree[slot], tree[next]) = (tree[next], tree[slot]);

                int moved = tree[next];
                parent[moved] = (ushort)next;
                if (moved < TreeSize)
                {
                    parent[moved + 1] = (ushort)next;
                }

                moved = tree[slot];
                parent[moved] = (ushort)slot;
                if (moved < TreeSize)
                {
                    parent[moved + 1] = (ushort)slot;
                }

                slot = next;
            }

            slot = parent[slot];
        } while (slot != 0);
    }
}
