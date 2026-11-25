using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// Keeps the material lanes of the static transparent draws, one entry per submesh object and external
/// emittance. Each pass re-evaluates an entry once and compares the lanes bit for bit; a change gives the entry
/// a new version from the renderer-wide sequence, which makes every block written before it stale. Per-entry
/// data lives in plain arrays because the renderer reads it for every transparent draw. Used from the render
/// thread only.
/// </summary>
internal sealed class BlendedStaticMaterialTable
{
    /// <summary>The material of a draw that keeps no persistent block.</summary>
    internal const int NoMaterial = -1;

    private const int InitialCapacity = 64;

    private readonly Dictionary<Key, int> _indexByKey = new();
    private object?[] _owners = new object?[InitialCapacity];
    private uint[] _emittance = new uint[InitialCapacity];
    private bool[] _live = new bool[InitialCapacity];
    private ulong[] _seenAssignment = new ulong[InitialCapacity];
    private BlendedMaterialPass12.Material[] _lanes = new BlendedMaterialPass12.Material[InitialCapacity];
    private ulong[] _versions = new ulong[InitialCapacity];
    private bool[] _evaluated = new bool[InitialCapacity];
    private ulong[] _evaluatedPass = new ulong[InitialCapacity];
    private bool[] _eligible = new bool[InitialCapacity];
    private int[] _free = new int[InitialCapacity];
    private int _freeCount;
    private int _highWater;
    private ulong _assignment;
    private readonly ulong _assignmentsKept;

    /// <summary>Creates an empty table.</summary>
    /// <param name="assignmentsKept">
    ///     An entry is freed when this many assignments in a row did not acquire it. 1 frees it at the first; 2
    ///     keeps the entries of a batch alive across one assignment of another batch.
    /// </param>
    internal BlendedStaticMaterialTable(int assignmentsKept = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(assignmentsKept, 1);
        _assignmentsKept = (ulong)assignmentsKept;
    }

    /// <summary>The number of entries that belong to a submesh now.</summary>
    internal int Count { get; private set; }

    /// <summary>
    /// Starts an assignment. EndAssignment frees every entry that the last assignments (as many as the
    /// constructor was given) did not acquire.
    /// </summary>
    internal void BeginAssignment() => _assignment++;

    /// <summary>
    /// Returns the entry of this submesh object and external emittance, creating one when needed. A new entry,
    /// including one that reuses a freed index, has version 0 and has not been evaluated.
    /// </summary>
    internal int Acquire(object submesh, uint externalEmittance)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        var key = new Key(submesh, externalEmittance);
        if (_indexByKey.TryGetValue(key, out var existing))
        {
            _seenAssignment[existing] = _assignment;
            return existing;
        }

        int material;
        if (_freeCount > 0)
        {
            material = _free[--_freeCount];
        }
        else
        {
            material = _highWater;
            EnsureCapacity(material + 1);
            _highWater = material + 1;
        }

        _owners[material] = submesh;
        _emittance[material] = externalEmittance;
        _live[material] = true;
        _seenAssignment[material] = _assignment;
        _lanes[material] = default;
        _versions[material] = 0;
        _evaluated[material] = false;
        _evaluatedPass[material] = 0;
        _eligible[material] = false;
        _indexByKey.Add(key, material);
        Count++;
        return material;
    }

    /// <summary>
    /// Marks a live entry as seen in this assignment, exactly as an Acquire of its submesh and emittance would,
    /// without the lookup; its lanes, version and evaluation stay as they are. The caller must know the entry
    /// still belongs to the submesh and emittance it stands for. False, and nothing changes, for an entry that
    /// is not live: NoMaterial, a freed entry or one out of range.
    /// </summary>
    internal bool TryRenew(int material)
    {
        if ((uint)material >= (uint)_highWater || !_live[material])
        {
            return false;
        }

        _seenAssignment[material] = _assignment;
        return true;
    }

    /// <summary>
    /// Frees every entry that the last assignments (as many as the constructor was given) did not acquire and
    /// drops its submesh, so a submesh stays reachable through the table for at most that many assignments
    /// after its last published draw. Lower indices are handed out again first.
    /// </summary>
    internal void EndAssignment()
    {
        for (var material = _highWater - 1; material >= 0; material--)
        {
            if (_live[material] && _assignment - _seenAssignment[material] >= _assignmentsKept)
            {
                Free(material);
            }
        }
    }

    /// <summary>Frees every entry; used when the published draws and their submeshes go away.</summary>
    internal void Clear()
    {
        _indexByKey.Clear();
        Array.Clear(_owners);
        Array.Clear(_emittance);
        Array.Clear(_live);
        Array.Clear(_seenAssignment);
        Array.Clear(_lanes);
        Array.Clear(_versions);
        Array.Clear(_evaluated);
        Array.Clear(_evaluatedPass);
        Array.Clear(_eligible);
        _freeCount = 0;
        _highWater = 0;
        Count = 0;
    }

    /// <summary>
    /// True when Evaluate already ran for this entry with this pass serial, so the pass reuses the version and
    /// eligibility it stored instead of resolving the lanes again.
    /// </summary>
    internal bool TryGetEvaluated(int material, ulong passSerial, out ulong version, out bool eligible)
    {
        CheckLive(material);
        if (_evaluated[material] && _evaluatedPass[material] == passSerial)
        {
            version = _versions[material];
            eligible = _eligible[material];
            return true;
        }
        version = _versions[material];
        eligible = false;
        return false;
    }

    /// <summary>
    /// Stores this pass's lanes and eligibility. A first evaluation, or lanes that differ bit for bit from the
    /// stored ones, sets the entry's version to ++sequence. Returns the entry's version.
    /// </summary>
    internal ulong Evaluate(int material, ulong passSerial, in BlendedMaterialPass12.Material lanes,
        bool eligible, ref ulong sequence)
    {
        CheckLive(material);
        if (!_evaluated[material] || !SameBits(in _lanes[material], in lanes))
        {
            _lanes[material] = lanes;
            _versions[material] = ++sequence;
        }
        _evaluated[material] = true;
        _evaluatedPass[material] = passSerial;
        _eligible[material] = eligible;
        return _versions[material];
    }

    private static bool SameBits(in BlendedMaterialPass12.Material left, in BlendedMaterialPass12.Material right) =>
        MemoryMarshal.AsBytes(new ReadOnlySpan<BlendedMaterialPass12.Material>(in left))
            .SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<BlendedMaterialPass12.Material>(in right)));

    private void Free(int material)
    {
        _indexByKey.Remove(new Key(_owners[material]!, _emittance[material]));
        _owners[material] = null;
        _emittance[material] = 0;
        _live[material] = false;
        _lanes[material] = default;
        _versions[material] = 0;
        _evaluated[material] = false;
        _evaluatedPass[material] = 0;
        _eligible[material] = false;
        _free[_freeCount++] = material;
        Count--;
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _live.Length)
        {
            return;
        }
        var capacity = _live.Length;
        while (capacity < required)
        {
            capacity *= 2;
        }
        Array.Resize(ref _owners, capacity);
        Array.Resize(ref _emittance, capacity);
        Array.Resize(ref _live, capacity);
        Array.Resize(ref _seenAssignment, capacity);
        Array.Resize(ref _lanes, capacity);
        Array.Resize(ref _versions, capacity);
        Array.Resize(ref _evaluated, capacity);
        Array.Resize(ref _evaluatedPass, capacity);
        Array.Resize(ref _eligible, capacity);
        Array.Resize(ref _free, capacity);
    }

    private void CheckLive(int material)
    {
        if ((uint)material >= (uint)_highWater || !_live[material])
        {
            throw new InvalidOperationException($"Static material {material} is not live.");
        }
    }

    // The submesh is compared by reference, as BlendedMaterialPass12 does, never by any equality it defines.
    private readonly struct Key(object submesh, uint externalEmittance) : IEquatable<Key>
    {
        private readonly object _submesh = submesh;
        private readonly uint _externalEmittance = externalEmittance;

        public bool Equals(Key other) =>
            ReferenceEquals(_submesh, other._submesh) && _externalEmittance == other._externalEmittance;

        public override bool Equals(object? obj) => obj is Key other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(_submesh), _externalEmittance);
    }
}
