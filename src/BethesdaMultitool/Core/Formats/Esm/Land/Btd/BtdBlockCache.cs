using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Formats.Esm.Land.Btd;

/// <summary>
///     Decoded height blocks of a Fallout 76 terrain file kept from one <see cref="BtdFile.ReadLevelWindow" /> call to
///     the next (fix pass BEH-1 part a, Ours): the terrain grids read their windows in thin bands (28 rows at 1,024
///     texels, one at 16,384), so without it every band inflates again each block its rows touch. A block is keyed by
///     its OWN level and its index in that level's table (one window of level L reads the blocks of levels 3 down to
///     L, and the indices of two levels overlap), and held as the reader decodes it: 12,288 height words then 12,288
///     stored land-texture words (<see cref="BlockBytes" />). Only a block that decoded is stored; one that fails is
///     tried again by the next read and counted there again. The least recently used block makes room, so the cache
///     never holds more than <see cref="Capacity" /> blocks, and the buffer of an evicted block is reused.
///     <para>
///         Not thread-safe: one thread at a time (the caller's own, as <see cref="BtdFile" /> is thread-affine). The
///         blocks belong to one file: the owner clears the cache before it reads another file through it.
///     </para>
/// </summary>
internal sealed class BtdBlockCache
{
    /// <summary>A stored block's side in its own level's texels (the reader's block index: texel &gt;&gt; 7).</summary>
    public const int BlockTexels = 128;

    /// <summary>A decoded height block in bytes (the reader's 49,152: 12,288 height, 12,288 texture words).</summary>
    public const int BlockBytes = 49_152;

    /// <summary>The coarsest level that stores blocks (level 4 is the base arrays alone).</summary>
    public const int CoarsestBlockLevel = 3;

    private readonly Dictionary<(int Level, long Index), LinkedListNode<Entry>> _entries;

    // Most recently used first.
    private readonly LinkedList<Entry> _order = new();

    /// <summary>An empty cache of at most <paramref name="capacity" /> blocks.</summary>
    /// <param name="capacity">The most blocks held; 0 holds none.</param>
    /// <exception cref="ArgumentOutOfRangeException">The capacity is negative.</exception>
    public BtdBlockCache(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        Capacity = capacity;
        _entries = new Dictionary<(int Level, long Index), LinkedListNode<Entry>>(capacity);
    }

    /// <summary>The most blocks the cache holds.</summary>
    public int Capacity { get; }

    /// <summary>The blocks held now.</summary>
    public int Count => _entries.Count;

    /// <summary>Blocks a read took from the cache instead of inflating them.</summary>
    public long Hits { get; private set; }

    /// <summary>Blocks a read inflated with this cache given (each decoded block, stored or not).</summary>
    public long Inflations { get; private set; }

    /// <summary>
    ///     The most stored blocks one row of <paramref name="texels" /> level-<paramref name="level" /> texels can
    ///     touch, over the block levels <paramref name="level" /> to 3: a row spans S = texels x 2^level file samples
    ///     and a level-l block B = 128 x 2^l samples, so at most (S + B - 2) / B + 1 blocks (integer division; S
    ///     samples from any start). 248 for a 16,384-texel level 0 with the one-texel margin on each side (130 + 66 +
    ///     34 + 18), 23 at the game's 1,024; 0 for level 4.
    /// </summary>
    /// <param name="level">The window's level, 0 to 4.</param>
    /// <param name="texels">The row's texels, at least 1.</param>
    /// <returns>The block count.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A level outside 0 to 4, or fewer than one texel.</exception>
    public static int BlocksForRow(int level, int texels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, CoarsestBlockLevel + 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(texels, 1);
        var samples = (long)texels << level;
        var blocks = 0L;
        for (var blockLevel = level; blockLevel <= CoarsestBlockLevel; blockLevel++)
        {
            var side = (long)BlockTexels << blockLevel;
            blocks += ((samples + side - 2) / side) + 1;
        }

        return (int)blocks;
    }

    /// <summary>Forgets every block (another file, or a world load); the counters stay.</summary>
    public void Clear()
    {
        _entries.Clear();
        _order.Clear();
    }

    /// <summary>The decoded block of a level and table index, when held; it becomes the most recently used.</summary>
    /// <param name="level">The block's own level, 0 to 3.</param>
    /// <param name="index">Its index in that level's table.</param>
    /// <param name="block">The held block (<see cref="BlockBytes" /> bytes); null when not held.</param>
    /// <returns>True when held.</returns>
    internal bool TryGet(int level, long index, [NotNullWhen(true)] out byte[]? block)
    {
        if (_entries.TryGetValue((level, index), out var node))
        {
            _order.Remove(node);
            _order.AddFirst(node);
            Hits++;
            block = node.Value.Data;
            return true;
        }

        block = null;
        return false;
    }

    /// <summary>
    ///     Stores a block the reader has just decoded (its first <see cref="BlockBytes" /> bytes are copied), evicting
    ///     the least recently used block when full, and counts the inflation.
    /// </summary>
    /// <param name="level">The block's own level, 0 to 3.</param>
    /// <param name="index">Its index in that level's table.</param>
    /// <param name="decoded">The decoded bytes, at least <see cref="BlockBytes" />.</param>
    /// <exception cref="ArgumentException">Fewer than <see cref="BlockBytes" /> bytes.</exception>
    internal void Add(int level, long index, ReadOnlySpan<byte> decoded)
    {
        if (decoded.Length < BlockBytes)
        {
            throw new ArgumentException("A decoded height block holds 49,152 bytes.", nameof(decoded));
        }

        Inflations++;
        if (Capacity == 0 || _entries.ContainsKey((level, index)))
        {
            return;
        }

        LinkedListNode<Entry> node;
        if (_entries.Count >= Capacity)
        {
            node = _order.Last!;
            _order.RemoveLast();
            _entries.Remove(node.Value.Key);
        }
        else
        {
            node = new LinkedListNode<Entry>(new Entry());
        }

        node.Value.Key = (level, index);
        decoded[..BlockBytes].CopyTo(node.Value.Data);
        _order.AddFirst(node);
        _entries.Add((level, index), node);
    }

    private sealed class Entry
    {
        public (int Level, long Index) Key { get; set; }

        public byte[] Data { get; } = new byte[BlockBytes];
    }
}
