using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Exact mesh identity, independent of the renderer's compact draw hash.</summary>
/// <param name="SourceKey">Resolved actor/archive source identity, or the complete generated-mesh key.</param>
/// <param name="HasAlternateTextures">Distinguishes no alternate set from an alternate set with an empty variant.</param>
/// <param name="VariantKey">Material/appearance variant from the exact alternate texture set.</param>
/// <param name="FlamesOff">Effective detached-flame mode, after checking for a flame table.</param>
/// <param name="CombinedOrigin">Exact combined-geometry origin, absent for ordinary and generated meshes.</param>
internal readonly record struct ReferenceMeshDemandIdentity12(
    string SourceKey, bool HasAlternateTextures, string? VariantKey, bool FlamesOff, Vector3? CombinedOrigin)
{
    /// <summary>Formats the same complete identity for census protection and actual cache admission.</summary>
    /// <returns>The complete admission key.</returns>
    internal string ToCacheKey()
    {
        var key = HasAlternateTextures ? SourceKey + "#" + VariantKey : SourceKey;
        if (FlamesOff)
        {
            key += "#flames-off";
        }
        if (CombinedOrigin is { } origin)
        {
            // Vector3 identity equates signed zeros; its string identity must do the same.
            var x = origin.X.Equals(0f) ? 0f : origin.X;
            var y = origin.Y.Equals(0f) ? 0f : origin.Y;
            var z = origin.Z.Equals(0f) ? 0f : origin.Z;
            key += string.Create(CultureInfo.InvariantCulture, $"#combined-origin:{x},{y},{z}");
        }
        return key;
    }
}

/// <summary>A completed live desired-set witness; retirement still requires the exact resource owner's proof.</summary>
/// <param name="Generation">Monotonic census revision, including world replacements.</param>
/// <param name="Radius">The render radius that produced the complete desired set.</param>
/// <param name="IsComplete">All main and shadow demand identities have been enumerated.</param>
/// <param name="BudgetUnreachable">A hard budget rejected decoded demand with no inactive resident left to retire.</param>
/// <param name="RetirementPending">Exact reference retirements or an outstanding inactive trim have not completed.</param>
/// <param name="AdmissionHeld">Prepared current demand is stopped by the live growth hold.</param>
/// <param name="CensusOverflowed">A census or a protection set overflowed its bound: a separate governor reason,
/// worth one radius reduction, that never makes the census complete or the budget unreachable (C.8).</param>
/// <param name="OverflowRadius">The drawn radius the overflow was reported at, 0 without one.</param>
/// <param name="TrimCancellations">Requested inactive trims cancelled before they completed, monotonic (FB-2).</param>
internal readonly record struct ReferenceMemoryDemandSnapshot12(
    long Generation, float Radius, bool IsComplete, bool BudgetUnreachable, bool RetirementPending,
    bool AdmissionHeld = false, bool CensusOverflowed = false, float OverflowRadius = 0f,
    long TrimCancellations = 0);

/// <summary>Tracks exact mesh variants and every instance in a complete main/shadow demand census.</summary>
/// <remarks>Inactive cached identities retain their last observed instance positions solely for eviction ranking.
/// They are never counted as active demand. Unknown distances sort ahead of known near resources.</remarks>
internal sealed class ReferenceMeshDemand12
{
    /// <summary>Retains all observed instance positions for one exact mesh identity.</summary>
    private sealed class Demand
    {
        /// <summary>Identifies the census that last included this identity.</summary>
        internal long Generation;
        /// <summary>Stores every instance from that census for nearest-instance ranking.</summary>
        internal readonly List<Vector2> Positions = [];
    }

    private readonly Dictionary<string, Demand> _demands = new(StringComparer.OrdinalIgnoreCase);
    // Filled once by the existing census; reused frames never walk inactive position history.
    private readonly List<string> _currentKeys = [];
    private readonly HashSet<string> _blocked = new(StringComparer.OrdinalIgnoreCase);
    // Keys requested by live admission since coverage was lost (the stand-in set R). Bounded.
    private readonly HashSet<string> _standInRequests = new(StringComparer.OrdinalIgnoreCase);
    // Reused by Complete so publication takes no key array or HashSet snapshot.
    private readonly List<string> _removals = [];
    // The published members by stem (the key without its asset stat digest), for changed identities (C.10).
    private readonly Dictionary<string, string> _memberStems = new(AdmissionKeyStemComparer.Instance);
    // Keys seen at admission whose stem matches a member under another digest: protected until the next publication.
    private readonly HashSet<string> _changedIdentities = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _maxStandInRequests;
    private bool _changedIdentityDetected;
    private Vector2 _origin;
    private bool _covering = true;
    private bool _overflowed;
    private bool _overflowCurrent;
    private float _overflowRadius;

    /// <summary>Creates an empty demand.</summary>
    /// <param name="maxStandInRequests">Bound of the stand-in request set; tests pass a small one.</param>
    internal ReferenceMeshDemand12(int maxStandInRequests = ReferenceMemoryCensusPolicy12.MaxCensusKeys)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxStandInRequests);
        _maxStandInRequests = maxStandInRequests;
    }

    /// <summary>Gets the current demand revision.</summary>
    internal long Generation { get; private set; }
    /// <summary>Gets cache membership/publication revision for bounded negative victim-selection memoization.</summary>
    internal long CacheRevision { get; private set; }
    /// <summary>Invalidates negative selection only when cache membership or resident eligibility changes.</summary>
    /// <param name="key">Changed key, or null to invalidate every negative result.</param>
    internal void NotifyCacheMutation(string? key = null)
    {
        // An active key cannot become an inactive victim within this census. In particular,
        // failed active materialization must not invalidate the negative memo for every demand.
        if (key is null || !Contains(key))
        {
            CacheRevision = checked(CacheRevision + 1);
        }
    }

    /// <summary>Gets the radius that produced this census.</summary>
    internal float Radius { get; private set; }
    /// <summary>Gets whether the complete census has been published.</summary>
    internal bool IsComplete { get; private set; }
    /// <summary>Gets whether a completed render confirmed this census for the current frame.</summary>
    internal bool IsCurrent { get; private set; }
    /// <summary>Gets whether the complete census covers the camera, so its readers may use it.</summary>
    internal bool IsUsable => IsComplete && _covering;
    /// <summary>Gets whether the readers are on the stand-in: no census covers the camera.</summary>
    internal bool IsStandIn => !_covering;
    /// <summary>Gets the number of keys requested since coverage was lost.</summary>
    internal int StandInRequestedCount => _standInRequests.Count;
    /// <summary>Gets whether a request was not added because the stand-in request set reached its bound.</summary>
    internal bool StandInRequestedOverflow { get; private set; }
    /// <summary>Gets whether a changed identity was not recorded because the changed set reached its bound.</summary>
    internal bool ChangedIdentityOverflow { get; private set; }
    /// <summary>Gets whether a protection set is full: no live eviction may run until it recovers (C.6).</summary>
    internal bool ProtectionOverflow => StandInRequestedOverflow || ChangedIdentityOverflow;
    /// <summary>Gets the number of changed identities seen since the last publication.</summary>
    internal int ChangedIdentityCount => _changedIdentities.Count;
    /// <summary>Tests whether a key is a changed identity of a published member (C.10).</summary>
    /// <param name="key">Complete admission key.</param>
    /// <returns>Whether the key is protected as a changed identity.</returns>
    internal bool IsChangedIdentity(string key) => _changedIdentities.Contains(key);
    /// <summary>Gets whether an inactive trim was requested and has not drained or been cancelled.</summary>
    internal bool InactiveTrimRequested { get; private set; }
    /// <summary>
    ///     Gets how many requested trims were cancelled before they completed (coverage lost, an overflow latched,
    ///     or a drain refused while a protection set is full). Monotonic, never reset: the memory policy asks
    ///     again when it moves (InactiveTrimRequestPolicy, FB-2).
    /// </summary>
    internal long InactiveTrimCancellations { get; private set; }
    /// <summary>Requests a trim of inactive residents against the census that covers now.</summary>
    internal void RequestInactiveTrim() => InactiveTrimRequested = true;
    /// <summary>Ends a requested trim that drained or found nothing left to retire: it completed.</summary>
    internal void CancelInactiveTrim() => InactiveTrimRequested = false;
    /// <summary>Ends a requested trim before it completed, and counts it so the policy can ask again.</summary>
    internal void CancelUnfinishedInactiveTrim()
    {
        if (InactiveTrimRequested)
        {
            InactiveTrimCancellations++;
        }
        InactiveTrimRequested = false;
    }
    /// <summary>Returns whether a changed identity was detected since the last call, and clears the flag.</summary>
    /// <returns>Whether a refresh should be queued.</returns>
    internal bool TakeChangedIdentityDetected()
    {
        var detected = _changedIdentityDetected;
        _changedIdentityDetected = false;
        return detected;
    }
    /// <summary>Invalidates the public frame witness while preserving the reusable spatial census.</summary>
    internal void BeginFrame()
    {
        IsCurrent = false;
        _overflowCurrent = false;
    }
    /// <summary>Publishes only an already completed census after successful rendering.</summary>
    internal void ConfirmFrame()
    {
        IsCurrent = IsUsable;
        _overflowCurrent = _overflowed;
    }
    /// <summary>Gets whether any current decoded demand was rejected by a hard budget.</summary>
    internal bool BudgetUnreachable => IsUsable && _blocked.Count != 0;

    /// <summary>Starts a complete replacement census without discarding inactive cached position history.</summary>
    /// <param name="origin">World-space center used to establish coverage.</param>
    /// <param name="radius">Requested effective radius in world units.</param>
    internal void Begin(Vector2 origin, float radius)
    {
        Generation = checked(Generation + 1);
        _origin = origin;
        _covering = true;
        Radius = radius;
        IsComplete = false;
        IsCurrent = false;
        _currentKeys.Clear();
        _blocked.Clear();
    }

    /// <summary>
    ///     Replaces the published census with a complete staged one in one call: no reader runs between, because
    ///     every reader and this call run on the render thread. Positions are copied, never aliased.
    /// </summary>
    /// <param name="builder">A complete, not overflowed, staged census.</param>
    /// <param name="isCached">Cache membership whose old positions may be retained; must not touch recency.</param>
    /// <exception cref="InvalidOperationException">The builder overflowed a bound.</exception>
    internal void Publish(ReferenceMeshDemandCensusBuilder12 builder, Func<string, bool> isCached)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(isCached);
        if (builder.Overflowed)
        {
            throw new InvalidOperationException("An overflowed memory census is never published.");
        }
        Begin(builder.Origin, builder.Radius);
        for (var slot = 0; slot < builder.SlotCount; slot++)
        {
            IncludeAll(builder.KeyAt(slot), builder.PositionsAt(slot));
        }
        Complete(isCached);
        ClearOverflow();
        _memberStems.Clear();
        foreach (var key in _currentKeys)
        {
            _memberStems.TryAdd(key, key);
        }
        KeepUnpublishedChangedIdentities();
    }

    /// <summary>
    ///     After a publication, keeps each changed identity the new census lacks while its stem still matches a
    ///     member under another key (the census began before the change, or staged the old key again), and clears
    ///     every other (FB-1, C.10). A kept identity stays protected and keeps the refresh queued, so a census that
    ///     began after the change holds it and clears it. The overflow flag stays only while the set is full.
    /// </summary>
    private void KeepUnpublishedChangedIdentities()
    {
        _removals.Clear();
        foreach (var key in _changedIdentities)
        {
            var heldByCensus = _demands.TryGetValue(key, out var demand) && demand.Generation == Generation;
            if (heldByCensus || !_memberStems.TryGetValue(key, out var member) ||
                string.Equals(member, key, StringComparison.OrdinalIgnoreCase))
            {
                _removals.Add(key);
            }
        }
        foreach (var key in _removals)
        {
            _changedIdentities.Remove(key);
        }
        _removals.Clear();
        ChangedIdentityOverflow = ChangedIdentityOverflow && _changedIdentities.Count >= _maxStandInRequests;
        _changedIdentityDetected = _changedIdentities.Count != 0;
    }

    /// <summary>Sets whether the census covers the camera; coverage regained clears the request set.</summary>
    /// <param name="covering">Whether the readers may use the census.</param>
    internal void SetCoverage(bool covering)
    {
        if (!covering)
        {
            // A trim computed against a census that no longer covers has nothing valid to drain; left set it
            // would hold RetirementPending, and the governor, for the whole stand-in (BEH-1). Counted, so the
            // memory policy asks again once a census covers and the trim's condition still holds (FB-2).
            CancelUnfinishedInactiveTrim();
        }
        _covering = covering;
        if (covering && IsComplete)
        {
            ClearStandInRequests();
        }
    }

    /// <summary>
    ///     Notes one key a live request asked for. On the stand-in it joins the request set R. While a census
    ///     covers, a key that is not a member but whose stem matches a member under another asset digest is a
    ///     changed identity (C.10): it is protected and a refresh is requested. A full set raises the protection
    ///     overflow; the key is never dropped to recency (C.6).
    /// </summary>
    /// <param name="key">Complete admission key.</param>
    internal void NoteRequest(string key)
    {
        if (IsStandIn)
        {
            if (_standInRequests.Contains(key))
            {
                return;
            }
            if (_standInRequests.Count >= _maxStandInRequests)
            {
                StandInRequestedOverflow = true;
                return;
            }
            _standInRequests.Add(key);
            return;
        }
        if (!IsComplete || Contains(key) || _changedIdentities.Contains(key))
        {
            return;
        }
        if (!_memberStems.TryGetValue(key, out var member) ||
            string.Equals(member, key, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        if (_changedIdentities.Count >= _maxStandInRequests)
        {
            ChangedIdentityOverflow = true;
            return;
        }
        _changedIdentities.Add(key);
        _changedIdentityDetected = true;
    }

    /// <summary>
    ///     Tests stand-in protection: a member of the last complete census, a key requested since coverage was lost,
    ///     or a changed identity.
    /// </summary>
    /// <param name="key">Complete admission key.</param>
    /// <returns>Whether the stand-in must not evict the key.</returns>
    internal bool IsStandInProtected(string key) =>
        (IsComplete && _demands.TryGetValue(key, out var demand) && demand.Generation == Generation) ||
        _standInRequests.Contains(key) || _changedIdentities.Contains(key);

    /// <summary>Latches a census that overflowed its storage bounds, for the governor.</summary>
    /// <param name="radius">Drawn radius the overflowed census was gathered at.</param>
    internal void MarkOverflowed(float radius)
    {
        CancelUnfinishedInactiveTrim();
        _overflowed = true;
        _overflowRadius = radius;
    }

    /// <summary>Clears an overflow latch.</summary>
    internal void ClearOverflow()
    {
        _overflowed = false;
        _overflowCurrent = false;
    }

    /// <summary>
    ///     Builds the witness the cache returns. A latched overflow is its own reason (CensusOverflowed and its
    ///     radius); it never reads complete or budget-unreachable, so it authorizes no trim (C.8).
    /// </summary>
    /// <param name="livePolicy">Whether the render opted into live policy.</param>
    /// <param name="retirementPending">Exact retirements still pending; a requested trim is added here.</param>
    /// <param name="admissionHeld">Prepared current demand is held by the live growth hold.</param>
    /// <returns>The snapshot.</returns>
    internal ReferenceMemoryDemandSnapshot12 Snapshot(bool livePolicy, bool retirementPending, bool admissionHeld)
    {
        var current = livePolicy && IsCurrent;
        var overflow = livePolicy && _overflowCurrent;
        return new ReferenceMemoryDemandSnapshot12(
            Generation,
            Radius,
            current,
            current && BudgetUnreachable,
            retirementPending || InactiveTrimRequested,
            current && admissionHeld,
            overflow,
            overflow ? _overflowRadius : 0f,
            InactiveTrimCancellations);
    }

    /// <summary>Updates distance ranking inside a reused conservative spatial census without re-enumerating placements.</summary>
    /// <param name="origin">Current center for distance ranking.</param>
    internal void UpdateOrigin(Vector2 origin) => _origin = origin;

    /// <summary>Adds an instance using the same complete identity that actual mesh admission uses.</summary>
    /// <param name="key">Complete admission identity.</param>
    /// <param name="position">One instance position in world coordinates.</param>
    internal void Include(string key, Vector2 position)
    {
        if (IsComplete)
        {
            throw new InvalidOperationException("Cannot extend a published mesh demand census.");
        }
        if (!_demands.TryGetValue(key, out var demand))
        {
            _demands.Add(key, demand = new Demand());
        }
        if (demand.Generation != Generation)
        {
            demand.Generation = Generation;
            demand.Positions.Clear();
            _currentKeys.Add(key);
        }
        demand.Positions.Add(position);
    }

    /// <summary>Copies one staged key's positions into this census, as <see cref="Include" /> does singly.</summary>
    /// <param name="key">Complete admission identity.</param>
    /// <param name="positions">Every staged instance position of the key.</param>
    private void IncludeAll(string key, ReadOnlySpan<Vector2> positions)
    {
        if (!_demands.TryGetValue(key, out var demand))
        {
            _demands.Add(key, demand = new Demand());
        }
        if (demand.Generation != Generation)
        {
            demand.Generation = Generation;
            demand.Positions.Clear();
            _currentKeys.Add(key);
        }
        foreach (var position in positions)
        {
            demand.Positions.Add(position);
        }
    }

    /// <summary>Publishes the complete census and bounds old position history to keys still in the cache.</summary>
    /// <param name="cachedKeys">Current cache membership whose old positions may be retained.</param>
    internal void Complete(IEnumerable<string> cachedKeys)
    {
        var retained = new HashSet<string>(cachedKeys, StringComparer.OrdinalIgnoreCase);
        Complete(retained.Contains);
    }

    /// <summary>Publishes the complete census and bounds old position history to keys still in the cache.</summary>
    /// <param name="isCached">Cache membership test whose old positions may be retained; it must not mutate.</param>
    internal void Complete(Func<string, bool> isCached)
    {
        ArgumentNullException.ThrowIfNull(isCached);
        _removals.Clear();
        foreach (var (key, demand) in _demands)
        {
            if (demand.Generation != Generation && !isCached(key))
            {
                _removals.Add(key);
            }
        }
        foreach (var key in _removals)
        {
            _demands.Remove(key);
        }
        _removals.Clear();
        IsComplete = true;
    }

    /// <summary>Tests exact active identity, including shared variants and shadow-only demand.</summary>
    /// <param name="key">Complete admission identity.</param>
    /// <returns>Whether the identity belongs to this complete census and the census covers the camera.</returns>
    internal bool Contains(string key) => IsUsable &&
        _demands.TryGetValue(key, out var demand) && demand.Generation == Generation;

    /// <summary>Checks only this completed frame's exact demand, excluding retained inactive history.</summary>
    /// <param name="predicate">Current state lookup; it must not change the census.</param>
    /// <returns>Whether a confirmed active identity matches.</returns>
    internal bool AnyCurrent(Func<string, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (!IsCurrent || !IsComplete) return false;
        foreach (var key in _currentKeys)
        {
            if (predicate(key)) return true;
        }
        return false;
    }

    /// <summary>Gets the nearest known instance, never the first enumerated or farthest shared instance.</summary>
    /// <param name="key">Complete admission identity.</param>
    /// <returns>Nearest known squared distance, or positive infinity without history.</returns>
    internal float NearestDistanceSquared(string key)
    {
        var nearest = float.PositiveInfinity;
        if (_demands.TryGetValue(key, out var demand))
        {
            foreach (var position in demand.Positions)
            {
                nearest = MathF.Min(nearest, Vector2.DistanceSquared(position, _origin));
            }
        }
        return nearest;
    }

    /// <summary>Records a hard-budget failure only for an identity in the complete active census.</summary>
    /// <param name="key">Current demanded identity rejected by the hard budget.</param>
    internal void MarkBudgetBlocked(string key)
    {
        if (Contains(key))
        {
            _blocked.Add(key);
        }
    }

    /// <summary>Tests whether this census already proved an identity cannot fit.</summary>
    /// <param name="key">Complete admission identity.</param>
    /// <returns>Whether this census retains a hard-budget failure for the identity.</returns>
    internal bool IsBudgetBlocked(string key) => IsUsable && _blocked.Contains(key);

    /// <summary>Clears one identity's failure when its admission succeeds.</summary>
    /// <param name="key">Identity successfully reserved.</param>
    internal void MarkAdmitted(string key) => _blocked.Remove(key);

    /// <summary>Invalidates world-specific identities while keeping revision monotonic.</summary>
    internal void Reset()
    {
        Begin(default, 0);
        _demands.Clear();
        ClearStandInRequests();
        ClearOverflow();
        _memberStems.Clear();
        ClearChangedIdentities();
        InactiveTrimRequested = false;
    }

    /// <summary>Empties the stand-in request set and its overflow flag.</summary>
    private void ClearStandInRequests()
    {
        _standInRequests.Clear();
        StandInRequestedOverflow = false;
    }

    /// <summary>Empties the changed-identity set, its overflow flag and its detection flag.</summary>
    private void ClearChangedIdentities()
    {
        _changedIdentities.Clear();
        ChangedIdentityOverflow = false;
        _changedIdentityDetected = false;
    }
}
