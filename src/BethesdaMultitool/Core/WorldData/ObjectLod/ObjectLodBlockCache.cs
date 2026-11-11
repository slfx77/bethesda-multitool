using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Diagnostics;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     A least-recently-used cache of decoded blocks of ONE world (one <see cref="ObjectLodArchiveIndex" />), keyed by
///     block key and bounded by an estimated byte cap (64 MiB by default, Assumed: the whole retail instanced set is about
///     61 MB of transforms). The decoded blocks keep every source value, so an inspection can show them (rule R11).
///     Decoding is synchronous here; package OBJLOD-C calls it from its own bounded background queue. Thread-safe: one
///     lock guards the list, and <see cref="GetStats" /> reads counters only. It is a <see cref="ResourceCategory.CpuCache" />
///     resource; registering it with the resource registry, and whether it joins the memory budget coordinator, is its
///     owner's decision (package OBJLOD-C).
/// </summary>
internal sealed class ObjectLodBlockCache : ITrackableResource
{
    /// <summary>The default byte cap.</summary>
    public const long DefaultByteCap = 64L * 1024 * 1024;

    private readonly long _byteCap;
    private readonly Dictionary<ObjectLodBlockKey, LinkedListNode<ObjectLodInstancedBlock>> _entries = [];
    private readonly object _gate = new();
    private readonly LinkedList<ObjectLodInstancedBlock> _order = new();
    private long _bytes;
    private long _entryCount;
    private long _evictions;
    private long _hits;
    private long _misses;

    /// <summary>Creates a cache.</summary>
    /// <param name="byteCap">The estimated byte cap; a block larger than the cap is returned but not kept.</param>
    public ObjectLodBlockCache(long byteCap = DefaultByteCap)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(byteCap);
        _byteCap = byteCap;
    }

    /// <inheritdoc />
    public string ResourceName => nameof(ObjectLodBlockCache);

    /// <inheritdoc />
    public ResourceCategory Category => ResourceCategory.CpuCache;

    /// <summary>Returns a cached block and marks it recently used.</summary>
    /// <param name="key">The block key.</param>
    /// <param name="block">The cached block.</param>
    /// <returns>True on a hit.</returns>
    public bool TryGet(ObjectLodBlockKey key, [NotNullWhen(true)] out ObjectLodInstancedBlock? block)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                Interlocked.Increment(ref _hits);
                block = node.Value;
                return true;
            }
        }

        Interlocked.Increment(ref _misses);
        block = null;
        return false;
    }

    /// <summary>Returns the cached block, or reads, decodes and keeps it.</summary>
    /// <param name="index">The world's archive index.</param>
    /// <param name="key">The block key.</param>
    /// <param name="cellSize">The world's cell size.</param>
    /// <param name="block">The block.</param>
    /// <param name="refusal">Why it was not read (not cached: a later call reads again).</param>
    /// <returns>True when the block is available.</returns>
    public bool GetOrRead(ObjectLodArchiveIndex index, ObjectLodBlockKey key, float cellSize,
        [NotNullWhen(true)] out ObjectLodInstancedBlock? block, [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (TryGet(key, out block))
        {
            refusal = null;
            return true;
        }

        if (!index.TryReadBlock(key, cellSize, out block, out refusal))
        {
            return false;
        }

        Add(block);
        return true;
    }

    /// <summary>Drops every cached block.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _order.Clear();
            Volatile.Write(ref _bytes, 0);
            Volatile.Write(ref _entryCount, 0);
        }
    }

    /// <inheritdoc />
    public ResourceStats GetStats()
    {
        return new ResourceStats
        {
            EstimatedBytes = Volatile.Read(ref _bytes),
            EntryCount = Volatile.Read(ref _entryCount),
            Hits = Interlocked.Read(ref _hits),
            Misses = Interlocked.Read(ref _misses),
            Evictions = Interlocked.Read(ref _evictions)
        };
    }

    private void Add(ObjectLodInstancedBlock block)
    {
        if (block.EstimatedBytes > _byteCap)
        {
            return;
        }

        lock (_gate)
        {
            if (_entries.ContainsKey(block.Key))
            {
                return;
            }

            while (_bytes + block.EstimatedBytes > _byteCap && _order.Last is { } oldest)
            {
                _order.RemoveLast();
                _entries.Remove(oldest.Value.Key);
                Volatile.Write(ref _bytes, _bytes - oldest.Value.EstimatedBytes);
                Interlocked.Increment(ref _evictions);
            }

            _entries[block.Key] = _order.AddFirst(block);
            Volatile.Write(ref _bytes, _bytes + block.EstimatedBytes);
            Volatile.Write(ref _entryCount, _entries.Count);
        }
    }
}
