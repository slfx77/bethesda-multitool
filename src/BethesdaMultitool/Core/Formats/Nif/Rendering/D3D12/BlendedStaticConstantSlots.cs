using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// Everything a static transparent draw's constant block depends on apart from its material lanes and the
/// render origin. Two identities are equal only when they name the same submesh object and every number has
/// the same bits, so -0 and +0 differ and equal NaNs match, and a block written for one is valid for the other.
/// </summary>
internal readonly struct BlendedStaticDrawIdentity : IEquatable<BlendedStaticDrawIdentity>
{
    private readonly object _submesh;
    private readonly uint _placedReference;
    private readonly uint _externalEmittance;
    private readonly Matrix4x4 _sourceWorld;
    private readonly Vector4 _alphaState;
    private readonly Vector4 _renderState;

    /// <summary>Captures the inputs; the submesh is taken as an object so this type names no GPU type.</summary>
    internal BlendedStaticDrawIdentity(object submesh, uint placedReference, uint externalEmittance,
        in Matrix4x4 sourceWorld, Vector4 alphaState, Vector4 renderState)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        _submesh = submesh;
        _placedReference = placedReference;
        _externalEmittance = externalEmittance;
        _sourceWorld = sourceWorld;
        _alphaState = alphaState;
        _renderState = renderState;
    }

    /// <summary>The translation of the source world matrix, from which a render-origin patch is computed.</summary>
    internal Vector3 SourceTranslation => _sourceWorld.Translation;

    /// <summary>Compares the submesh by reference and every number bit for bit.</summary>
    public bool Equals(BlendedStaticDrawIdentity other) =>
        ReferenceEquals(_submesh, other._submesh)
        && _placedReference == other._placedReference
        && _externalEmittance == other._externalEmittance
        && SameBits(in _sourceWorld, in other._sourceWorld)
        && SameBits(in _alphaState, in other._alphaState)
        && SameBits(in _renderState, in other._renderState);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is BlendedStaticDrawIdentity other && Equals(other);

    /// <summary>Hashes the submesh by reference and every number by its bits, consistent with Equals.</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(RuntimeHelpers.GetHashCode(_submesh));
        hash.Add(_placedReference);
        hash.Add(_externalEmittance);
        hash.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<Matrix4x4>(in _sourceWorld)));
        hash.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<Vector4>(in _alphaState)));
        hash.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<Vector4>(in _renderState)));
        return hash.ToHashCode();
    }

    private static bool SameBits<T>(in T left, in T right) where T : unmanaged =>
        MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in left))
            .SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in right)));
}

/// <summary>
/// Hands out persistent constant slots to static transparent draws by identity, so a slot and the blocks
/// written for it survive a batch publish. It also keeps, per frame slot, the sequence stamp of the last write
/// of each block, in plain arrays because the renderer reads them for every transparent draw of every frame.
/// Used from the render thread only.
/// </summary>
internal sealed class BlendedStaticConstantSlots
{
    /// <summary>The slot of a draw that keeps no persistent block.</summary>
    internal const int NoSlot = -1;

    private const int InitialCapacity = 256;

    private readonly Dictionary<BlendedStaticDrawIdentity, int> _slotByIdentity = new();
    private readonly ulong[][] _stamps;
    private readonly ulong _assignmentsKept;
    private BlendedStaticDrawIdentity[] _identities = new BlendedStaticDrawIdentity[InitialCapacity];
    private Vector3[] _sourceTranslations = new Vector3[InitialCapacity];
    private bool[] _live = new bool[InitialCapacity];
    private ulong[] _seenAssignment = new ulong[InitialCapacity];
    private int[] _free = new int[InitialCapacity];
    private int _freeCount;

    // The number of committed assignments (EndAssignment calls). An assignment that is begun and never ended
    // counts nothing.
    private ulong _assignment;

    /// <summary>Creates the table with one stamp array per frame slot that can be in flight.</summary>
    /// <param name="frameSlots">The number of frame slots that can be in flight.</param>
    /// <param name="assignmentsKept">
    ///     A slot is freed when this many commits in a row did not acquire it. 1 frees it at the first; 2
    ///     keeps the blocks of a batch alive across one commit of another batch.
    /// </param>
    internal BlendedStaticConstantSlots(int frameSlots, int assignmentsKept = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(frameSlots, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(assignmentsKept, 1);
        _assignmentsKept = (ulong)assignmentsKept;
        _stamps = new ulong[frameSlots][];
        for (var frameSlot = 0; frameSlot < frameSlots; frameSlot++)
        {
            _stamps[frameSlot] = new ulong[InitialCapacity];
        }
    }

    /// <summary>
    /// One more than the highest slot ever handed out since the last Clear: the number of blocks a persistent
    /// buffer must hold. It never shrinks except in Clear, so a buffer sized once stays large enough.
    /// </summary>
    internal int HighWater { get; private set; }

    /// <summary>The number of slots that belong to an identity now.</summary>
    internal int LiveCount { get; private set; }

    /// <summary>
    /// Starts an assignment whose acquisitions count for the next commit; an assignment that is never ended
    /// frees nothing. EndAssignment, the commit, frees every live slot that the last commits (as many as the
    /// constructor was given) did not acquire.
    /// </summary>
    internal void BeginAssignment()
    {
        // Acquisitions count for the next commit: Acquire marks a slot with the count EndAssignment reaches next.
    }

    /// <summary>
    /// Returns the slot of a live identity (equal identities share one slot), else a free slot whose stamps are
    /// zero in every frame slot. Marks the slot as seen by the next commit.
    /// </summary>
    internal int Acquire(in BlendedStaticDrawIdentity identity)
    {
        if (_slotByIdentity.TryGetValue(identity, out var existing))
        {
            _seenAssignment[existing] = _assignment + 1;
            return existing;
        }

        int slot;
        if (_freeCount > 0)
        {
            slot = _free[--_freeCount];
        }
        else
        {
            slot = HighWater;
            EnsureCapacity(slot + 1);
            HighWater = slot + 1;
        }

        for (var frameSlot = 0; frameSlot < _stamps.Length; frameSlot++)
        {
            _stamps[frameSlot][slot] = 0;
        }
        _identities[slot] = identity;
        _sourceTranslations[slot] = identity.SourceTranslation;
        _live[slot] = true;
        _seenAssignment[slot] = _assignment + 1;
        _slotByIdentity.Add(identity, slot);
        LiveCount++;
        return slot;
    }

    /// <summary>
    /// The commit: counts one more committed assignment, then frees every live slot that the last commits (as
    /// many as the constructor was given) did not acquire and drops its identity, so a submesh object stays
    /// reachable through a slot for at most that many commits after its last published draw. Lower slots are
    /// handed out again first. Nothing else frees a slot except <see cref="Clear" />.
    /// </summary>
    internal void EndAssignment()
    {
        _assignment++;
        for (var slot = HighWater - 1; slot >= 0; slot--)
        {
            if (_live[slot] && _assignment - _seenAssignment[slot] >= _assignmentsKept)
            {
                Free(slot);
            }
        }
    }

    /// <summary>Frees every slot and every stamp; used when the published draws and their submeshes go away.</summary>
    internal void Clear()
    {
        _slotByIdentity.Clear();
        Array.Clear(_identities);
        Array.Clear(_sourceTranslations);
        Array.Clear(_live);
        Array.Clear(_seenAssignment);
        foreach (var stamps in _stamps)
        {
            Array.Clear(stamps);
        }
        _freeCount = 0;
        HighWater = 0;
        LiveCount = 0;
    }

    /// <summary>True when the slot belongs to an identity; false for NoSlot and any slot out of range.</summary>
    internal bool IsLive(int slot) => (uint)slot < (uint)HighWater && _live[slot];

    /// <summary>The source translation of the live slot's identity, the base of a render-origin patch.</summary>
    internal Vector3 SourceTranslation(int slot)
    {
        CheckLive(slot);
        return _sourceTranslations[slot];
    }

    /// <summary>The sequence at which the slot's block was last written in this frame slot; 0 when never.</summary>
    internal ulong Stamp(int frameSlot, int slot)
    {
        CheckRange(slot);
        return _stamps[frameSlot][slot];
    }

    /// <summary>Records that the live slot's block was written in this frame slot at this sequence.</summary>
    internal void SetStamp(int frameSlot, int slot, ulong sequence)
    {
        CheckLive(slot);
        _stamps[frameSlot][slot] = sequence;
    }

    /// <summary>Forgets every write in one frame slot, because that frame slot's buffer was replaced.</summary>
    internal void ForgetFrameSlot(int frameSlot) => Array.Clear(_stamps[frameSlot]);

    private void Free(int slot)
    {
        _slotByIdentity.Remove(_identities[slot]);
        _identities[slot] = default;
        _sourceTranslations[slot] = default;
        _live[slot] = false;
        for (var frameSlot = 0; frameSlot < _stamps.Length; frameSlot++)
        {
            _stamps[frameSlot][slot] = 0;
        }
        _free[_freeCount++] = slot;
        LiveCount--;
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
        Array.Resize(ref _identities, capacity);
        Array.Resize(ref _sourceTranslations, capacity);
        Array.Resize(ref _live, capacity);
        Array.Resize(ref _seenAssignment, capacity);
        Array.Resize(ref _free, capacity);
        for (var frameSlot = 0; frameSlot < _stamps.Length; frameSlot++)
        {
            Array.Resize(ref _stamps[frameSlot], capacity);
        }
    }

    private void CheckRange(int slot)
    {
        if ((uint)slot >= (uint)HighWater)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot, "The slot was never handed out.");
        }
    }

    private void CheckLive(int slot)
    {
        if (!IsLive(slot))
        {
            throw new InvalidOperationException($"Constant slot {slot} is not live.");
        }
    }
}
