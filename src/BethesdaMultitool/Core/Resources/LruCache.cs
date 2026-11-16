using BethesdaMultitool.Core.Diagnostics;

namespace BethesdaMultitool.Core.Resources;

/// <summary>
///     Single-threaded LRU cache with optional entry-count and byte budgets — the shared core behind
///     the render-thread cell mesh caches and the byte-budgeted decoded-payload caches.
///     <para>
///         <b>Deliberately not thread-safe</b>: the render-thread caches must pay zero
///         synchronization on their hot path. Concurrent callers wrap calls in their own lock (the
///         decoded CPU mesh cache does exactly that today). <see cref="GetStats" /> may be called
///         from other threads and tolerates slightly stale plain-field reads (x64 aligned 64-bit
///         reads are atomic).
///     </para>
///     <para>
///         <see cref="TryGet" /> bumps a hit to most-recently-used; <see cref="ContainsKey" /> does
///         not touch recency. <see cref="Set" /> evicts the existing value for the key (via
///         <c>onEvicted</c>), then evicts least-recently-used entries until both budgets are
///         satisfied. <see cref="Remove" /> hands ownership back to the caller and does NOT invoke
///         <c>onEvicted</c>.
///     </para>
/// </summary>
internal sealed class LruCache<TKey, TValue> : ITrackableResource, IDisposable
    where TKey : notnull
{
    private readonly Dictionary<TKey, Node> _entries;
    private readonly Action<TKey, TValue>? _onEvicted;
    private readonly LinkedList<TKey> _order = new();
    private readonly Func<TKey, TValue, long>? _sizeOf;

    private long _estimatedBytes;
    private long _evictions;
    private long _hits;
    private long? _maxBytes;
    private int? _maxEntries;
    private long _misses;
    private ResourceRegistration? _registration;
    private GpuMemorySegment _segment;

    /// <summary>Creates an LRU cache with the given budgets and hooks.</summary>
    /// <param name="resourceName">Stable name for diagnostics (e.g. <c>"TerrainCellMeshes"</c>).</param>
    /// <param name="category">Diagnostics category of the cached values.</param>
    /// <param name="maxEntries">Optional entry-count cap.</param>
    /// <param name="maxBytes">Optional byte cap; requires <paramref name="sizeOf" /> to be meaningful.</param>
    /// <param name="sizeOf">Computes a value's footprint once at <see cref="Set" /> time. Defaults to 1 byte/entry.</param>
    /// <param name="onEvicted">
    ///     Invoked for values displaced by <see cref="Set" />, evicted over budget, trimmed, or
    ///     cleared — the dispose hook for GPU buffer holders. NOT invoked by <see cref="Remove" />.
    /// </param>
    /// <param name="comparer">Key comparer (e.g. OrdinalIgnoreCase for path keys).</param>
    public LruCache(
        string resourceName,
        ResourceCategory category,
        int? maxEntries = null,
        long? maxBytes = null,
        Func<TKey, TValue, long>? sizeOf = null,
        Action<TKey, TValue>? onEvicted = null,
        IEqualityComparer<TKey>? comparer = null)
    {
        if (maxEntries is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "Capacity must be > 0.");
        }

        if (maxBytes is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes), "Byte budget must be > 0.");
        }

        ResourceName = resourceName;
        Category = category;
        _maxEntries = maxEntries;
        _maxBytes = maxBytes;
        _sizeOf = sizeOf;
        _onEvicted = onEvicted;
        _entries = new Dictionary<TKey, Node>(comparer);
    }

    public int Count => _entries.Count;

    public long EstimatedBytes => _estimatedBytes;

    public void Dispose()
    {
        // Unregister first so the retired-stats record captures the cache as it was at teardown
        // (entries/bytes still resident) rather than post-Clear zeros.
        _registration?.Dispose();
        _registration = null;
        Clear();
    }

    public string ResourceName { get; }

    public ResourceCategory Category { get; }

    public ResourceStats GetStats()
    {
        return new ResourceStats
        {
            EstimatedBytes = Volatile.Read(ref _estimatedBytes),
            EntryCount = _entries.Count,
            Hits = Volatile.Read(ref _hits),
            Misses = Volatile.Read(ref _misses),
            Evictions = Volatile.Read(ref _evictions),
            Segment = _segment
        };
    }

    /// <summary>
    ///     Declares which physical GPU pool this cache's bytes occupy, for GPU-backed values. Fluent
    ///     rather than a constructor parameter to stay inside the repo's ctor-parameter limit.
    /// </summary>
    public LruCache<TKey, TValue> WithSegment(GpuMemorySegment segment)
    {
        _segment = segment;
        return this;
    }

    /// <summary>
    ///     Registers the cache with <paramref name="registry" /> (unregistered again on
    ///     <see cref="Dispose" />). Returns the cache for fluent construction.
    /// </summary>
    public LruCache<TKey, TValue> RegisterWith(ResourceRegistry registry, string? instanceTag = null)
    {
        _registration?.Dispose();
        _registration = registry.Register(this, instanceTag);
        return this;
    }

    /// <summary>Tests for an entry without touching recency or hit/miss counters.</summary>
    public bool ContainsKey(TKey key)
    {
        return _entries.ContainsKey(key);
    }

    /// <summary>Fetches an entry, bumping it to most-recently-used on a hit.</summary>
    public bool TryGet(TKey key, out TValue value)
    {
        if (_entries.TryGetValue(key, out var node))
        {
            _order.Remove(node.OrderNode);
            _order.AddFirst(node.OrderNode);
            value = node.Value;
            _hits++;
            return true;
        }

        value = default!;
        _misses++;
        return false;
    }

    /// <summary>
    ///     Fetches an entry WITHOUT touching recency or hit/miss counters — for guard probes that
    ///     must not perturb eviction order or stats (e.g. the reference mesh cache validating a
    ///     de-queued decode key: a stale queue entry shouldn't MRU-bump a node nobody asked for).
    /// </summary>
    public bool TryPeek(TKey key, out TValue value)
    {
        if (_entries.TryGetValue(key, out var node))
        {
            value = node.Value;
            return true;
        }

        value = default!;
        return false;
    }

    /// <summary>
    ///     Inserts or replaces an entry (the replaced value goes through <c>onEvicted</c>), then
    ///     evicts least-recently-used entries until the count and byte budgets are satisfied.
    /// </summary>
    public void Set(TKey key, TValue value)
    {
        if (_entries.TryGetValue(key, out var existing))
        {
            _order.Remove(existing.OrderNode);
            _entries.Remove(key);
            _estimatedBytes -= existing.Size;
            _onEvicted?.Invoke(key, existing.Value);
        }

        var size = _sizeOf?.Invoke(key, value) ?? 1;
        var orderNode = new LinkedListNode<TKey>(key);
        _order.AddFirst(orderNode);
        _entries[key] = new Node(value, size, orderNode);
        _estimatedBytes += size;

        // The just-inserted entry always survives its own Set (Count > 1 guard) — evicting it
        // would run onEvicted (typically Dispose) on a value the caller just handed over and may
        // still be using. A single oversized value simply resides alone, over budget, until the
        // next insert or an explicit trim displaces it.
        EvictWhile(() =>
            _entries.Count > 1 &&
            ((_maxEntries.HasValue && _entries.Count > _maxEntries.Value) ||
             (_maxBytes.HasValue && _estimatedBytes > _maxBytes.Value)));
    }

    /// <summary>
    ///     Snapshot of the current keys, for callers that must rank entries by something the cache
    ///     cannot know (the terrain sweep ranks by camera distance). O(n) copy on purpose: the
    ///     caller is about to evict while iterating, and enumerating the live dictionary during
    ///     removal is undefined. Single-threaded contract, like every other member.
    /// </summary>
    public TKey[] SnapshotKeys()
    {
        return [.. _entries.Keys];
    }

    /// <summary>
    ///     Finds the least-recently-used key that <paramref name="eligible" /> accepts, walking the recency list from
    ///     its tail, WITHOUT touching recency or hit/miss counters. Evicts nothing.
    /// </summary>
    /// <param name="eligible">Receives each key and value, least recent first.</param>
    /// <returns>The tail-most eligible key, or default when none is eligible.</returns>
    public TKey? FindLeastRecent(Func<TKey, TValue, bool> eligible)
    {
        ArgumentNullException.ThrowIfNull(eligible);
        for (var node = _order.Last; node is not null; node = node.Previous)
        {
            if (_entries.TryGetValue(node.Value, out var entry) && eligible(node.Value, entry.Value))
            {
                return node.Value;
            }
        }

        return default;
    }

    /// <summary>
    ///     Evicts one specific entry THROUGH <c>onEvicted</c> (the dispose cascade) — unlike
    ///     <see cref="Remove" />, which hands ownership to the caller. Exists for policy-ordered
    ///     eviction (distance, cost-to-rebuild) where LRU order is the wrong order. Returns the
    ///     entry's recorded byte size, 0 when absent.
    /// </summary>
    public long Evict(TKey key)
    {
        if (!_entries.TryGetValue(key, out var node))
        {
            return 0;
        }

        _order.Remove(node.OrderNode);
        _entries.Remove(key);
        _estimatedBytes -= node.Size;
        _evictions++;
        _onEvicted?.Invoke(key, node.Value);
        return node.Size;
    }

    /// <summary>
    ///     Removes an entry WITHOUT invoking <c>onEvicted</c> — the caller takes ownership of the
    ///     value (and is responsible for disposing it, where applicable).
    /// </summary>
    public bool Remove(TKey key)
    {
        if (!_entries.TryGetValue(key, out var node))
        {
            return false;
        }

        _order.Remove(node.OrderNode);
        _entries.Remove(key);
        _estimatedBytes -= node.Size;
        return true;
    }

    /// <summary>
    ///     Evicts least-recently-used entries until at most <paramref name="targetBytes" /> remain. Returns bytes
    ///     released.
    /// </summary>
    public long TrimToBytes(long targetBytes)
    {
        var before = _estimatedBytes;
        EvictWhile(() => _estimatedBytes > targetBytes && _entries.Count > 0);
        return before - _estimatedBytes;
    }

    /// <summary>
    ///     Evicts least-recently-used entries until at most <paramref name="targetBytes" /> remain,
    ///     skipping any entry <paramref name="isPinned" /> rejects. Returns bytes released.
    ///     <para>
    ///         This walks the recency list exactly once, tail (LRU) toward head (MRU), so it always
    ///         terminates — including the case where every remaining entry is pinned, which a
    ///         condition-loop formulation would spin on forever. Falling short of the target is a
    ///         legitimate outcome: the caller asked for bytes that are not currently releasable and
    ///         must escalate elsewhere rather than evict something it declared pinned.
    ///     </para>
    /// </summary>
    public long TrimToBytes(long targetBytes, Func<TKey, TValue, bool>? isPinned)
    {
        if (isPinned is null)
        {
            return TrimToBytes(targetBytes);
        }

        var before = _estimatedBytes;
        var node = _order.Last;
        while (node is not null && _estimatedBytes > targetBytes)
        {
            // Captured before the removal below detaches the node from its neighbours.
            var previous = node.Previous;
            var key = node.Value;
            if (_entries.TryGetValue(key, out var entry) && !isPinned(key, entry.Value))
            {
                _order.Remove(node);
                _entries.Remove(key);
                _estimatedBytes -= entry.Size;
                _evictions++;
                _onEvicted?.Invoke(key, entry.Value);
            }

            node = previous;
        }

        return before - _estimatedBytes;
    }

    /// <summary>
    ///     Evicts least-recently-used entries until at most <paramref name="targetCount" /> remain. Returns entries
    ///     evicted.
    /// </summary>
    public int TrimToCount(int targetCount)
    {
        var before = _entries.Count;
        EvictWhile(() => _entries.Count > Math.Max(0, targetCount));
        return before - _entries.Count;
    }

    /// <summary>
    ///     Adjusts the entry-count cap, then evicts least-recently-used entries (each through
    ///     <c>onEvicted</c>) down to the new cap. Raising the cap is a no-op eviction-wise; lowering
    ///     fires the same cascade as <see cref="Set" /> (reusing its exact predicate, including the
    ///     byte-budget term and the just-one-survivor guard). Single-threaded contract: call on the
    ///     owning thread (the same one that calls <see cref="Set" /> / <see cref="TryGet" />).
    /// </summary>
    public void SetMaxEntries(int newMax)
    {
        if (newMax <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(newMax), "Capacity must be greater than zero.");
        }

        _maxEntries = newMax;
        EvictWhile(() =>
            _entries.Count > 1 &&
            ((_maxEntries.HasValue && _entries.Count > _maxEntries.Value) ||
             (_maxBytes.HasValue && _estimatedBytes > _maxBytes.Value)));
    }

    /// <summary>
    ///     Adjusts the byte cap, then evicts least-recently-used entries down to it — the byte-budget
    ///     twin of <see cref="SetMaxEntries" />, reusing the identical predicate so a runtime budget
    ///     change behaves exactly like the cascade a <see cref="Set" /> would have run.
    /// </summary>
    public void SetMaxBytes(long newMax)
    {
        if (newMax <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(newMax), "Byte budget must be greater than zero.");
        }

        _maxBytes = newMax;
        EvictWhile(() =>
            _entries.Count > 1 &&
            ((_maxEntries.HasValue && _entries.Count > _maxEntries.Value) ||
             (_maxBytes.HasValue && _estimatedBytes > _maxBytes.Value)));
    }

    /// <summary>
    ///     Re-states an existing entry's footprint, adjusting the running byte total in O(1). Returns
    ///     false when the key is absent (already evicted).
    ///     <para>
    ///         <b>Deliberately does not evict</b>, even if the new size puts the cache over budget.
    ///         The caller for this is a cache whose values are populated AFTER insertion — the
    ///         resident-mesh cache inserts a placeholder node, decodes asynchronously, then assigns
    ///         the mesh in place — so <c>sizeOf</c> at <see cref="Set" /> time can only ever observe
    ///         an empty node. Evicting here would run <c>onEvicted</c> (typically Dispose) on the very
    ///         value the caller is midway through publishing. Budget enforcement resumes at the next
    ///         <see cref="Set" />, <see cref="SetMaxBytes" />, or explicit trim.
    ///     </para>
    /// </summary>
    public bool UpdateSize(TKey key, long newSize)
    {
        if (!_entries.TryGetValue(key, out var node))
        {
            return false;
        }

        var clamped = Math.Max(0, newSize);
        _estimatedBytes += clamped - node.Size;
        _entries[key] = node with { Size = clamped };
        return true;
    }

    /// <summary>Evicts every entry (each through <c>onEvicted</c>) and resets the cache to empty.</summary>
    public void Clear()
    {
        // Walk the order list so eviction order stays LRU-last even in Clear.
        EvictWhile(() => _entries.Count > 0);
    }

    private void EvictWhile(Func<bool> condition)
    {
        while (condition())
        {
            var tail = _order.Last;
            if (tail is null)
            {
                break;
            }

            _order.RemoveLast();
            if (_entries.Remove(tail.Value, out var evicted))
            {
                _estimatedBytes -= evicted.Size;
                _evictions++;
                _onEvicted?.Invoke(tail.Value, evicted.Value);
            }
        }
    }

    private readonly record struct Node(TValue Value, long Size, LinkedListNode<TKey> OrderNode);
}
