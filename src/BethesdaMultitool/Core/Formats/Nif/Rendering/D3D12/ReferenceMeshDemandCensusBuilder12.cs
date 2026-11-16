using System.Numerics;
using System.Runtime.InteropServices;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Stages one live memory census (complete admission keys and their placement positions) apart from the published
///     <see cref="ReferenceMeshDemand12" />, so the readers never see a partial census. Bounded: a key past
///     <c>maxKeys</c> or a placement past <c>maxPlacements</c> marks the census overflowed, and an overflowed census is
///     never published. The builder clears and reuses its own lists; <see cref="ReferenceMeshDemand12.Publish" />
///     copies the positions, so no list is ever owned twice.
/// </summary>
internal sealed class ReferenceMeshDemandCensusBuilder12
{
    private readonly Dictionary<string, int> _slots = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _keys = [];
    private readonly List<List<Vector2>> _positions = [];
    private int _maxPlacements;
    private int _maxKeys;

    /// <summary>Gets the census origin.</summary>
    internal Vector2 Origin { get; private set; }

    /// <summary>Gets the drawn radius the census is gathered at.</summary>
    internal float Radius { get; private set; }

    /// <summary>Gets the census's per-axis slack.</summary>
    internal float Slack { get; private set; }

    /// <summary>Gets the number of distinct admission keys staged.</summary>
    internal int SlotCount => _keys.Count;

    /// <summary>Gets the number of placements staged.</summary>
    internal int PlacementCount { get; private set; }

    /// <summary>Gets whether a bound was reached; the census can then never be published.</summary>
    internal bool Overflowed { get; private set; }

    /// <summary>Gets the summed capacity of the staged position lists, released ones excluded.</summary>
    internal int RetainedCapacity
    {
        get
        {
            var capacity = 0;
            foreach (var positions in _positions)
            {
                capacity += positions.Capacity;
            }
            return capacity;
        }
    }

    /// <summary>Starts a census, discarding anything staged.</summary>
    /// <param name="origin">Census origin.</param>
    /// <param name="radius">Drawn radius the census is gathered at.</param>
    /// <param name="slack">Per-axis slack.</param>
    /// <param name="maxPlacements">Placement bound.</param>
    /// <param name="maxKeys">Distinct key bound.</param>
    internal void Begin(Vector2 origin, float radius, float slack, int maxPlacements, int maxKeys)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPlacements);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxKeys);
        Clear();
        Origin = origin;
        Radius = radius;
        Slack = slack;
        _maxPlacements = maxPlacements;
        _maxKeys = maxKeys;
    }

    /// <summary>Gets the slot of one admission key (case-insensitive), adding it when new.</summary>
    /// <param name="key">Complete admission key.</param>
    /// <returns>The slot, or -1 when the key bound is reached (the census is then overflowed).</returns>
    internal int SlotFor(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (Overflowed)
        {
            return -1;
        }
        if (_slots.TryGetValue(key, out var slot))
        {
            return slot;
        }
        if (_keys.Count >= _maxKeys)
        {
            Overflowed = true;
            return -1;
        }
        slot = _keys.Count;
        _keys.Add(key);
        _slots.Add(key, slot);
        if (_positions.Count <= slot)
        {
            _positions.Add([]);
        }
        return slot;
    }

    /// <summary>Stages one placement position under a slot.</summary>
    /// <param name="slot">A slot from <see cref="SlotFor" />.</param>
    /// <param name="position">Placement position (its bounds center's X and Y).</param>
    /// <returns>False when the placement bound is reached (the census is then overflowed).</returns>
    internal bool TryAdd(int slot, Vector2 position)
    {
        if (Overflowed)
        {
            return false;
        }
        if ((uint)slot >= (uint)_keys.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(slot));
        }
        if (PlacementCount >= _maxPlacements)
        {
            Overflowed = true;
            return false;
        }
        _positions[slot].Add(position);
        PlacementCount++;
        return true;
    }

    /// <summary>Gets one staged key.</summary>
    /// <param name="slot">Slot index.</param>
    /// <returns>The admission key.</returns>
    internal string KeyAt(int slot) => _keys[slot];

    /// <summary>Gets one key's staged positions; valid until the builder changes.</summary>
    /// <param name="slot">Slot index.</param>
    /// <returns>The positions, read only.</returns>
    internal ReadOnlySpan<Vector2> PositionsAt(int slot) => CollectionsMarshal.AsSpan(_positions[slot]);

    /// <summary>
    ///     Clears the keys and lists for reuse. When the lists' summed capacity exceeds twice the cleared census's
    ///     placement count, they are dropped, so a run of large censuses does not pin its peak.
    /// </summary>
    internal void Clear()
    {
        if (PlacementCount == 0 && _keys.Count == 0 && !Overflowed)
        {
            // Already clear (the renderer's publish-time Clear, then Cancel and Begin): keep the lists.
            return;
        }
        var cleared = PlacementCount;
        foreach (var positions in _positions)
        {
            positions.Clear();
        }
        if (RetainedCapacity > 2L * cleared)
        {
            _positions.Clear();
            _positions.TrimExcess();
        }
        _keys.Clear();
        _slots.Clear();
        PlacementCount = 0;
        Overflowed = false;
    }

    /// <summary>
    ///     Clears the census and drops the capacity of every list, also when it was already clear (Clear keeps the
    ///     lists then, for the next census). For disposal only (FB-8).
    /// </summary>
    internal void ReleaseStorage()
    {
        Clear();
        _positions.Clear();
        _positions.TrimExcess();
        _keys.TrimExcess();
        _slots.TrimExcess();
    }
}
