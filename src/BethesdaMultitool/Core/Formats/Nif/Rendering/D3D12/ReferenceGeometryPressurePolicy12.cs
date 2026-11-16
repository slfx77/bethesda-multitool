using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Resources;
using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Requests one resident eviction at a time until physical arena backing can be admitted.</summary>
/// <remarks>The retained entry identifies completion, not ownership. Its existing retirement owner still
/// supplies GPU proof and returns its bytes. A reused key or an unrelated failed candidate cannot complete it.</remarks>
internal sealed class ReferenceGeometryPressurePolicy12
{
    private ResourceResidencyEntry<string, GpuMeshResources12>? _pendingVictim;
    private SelectionStamp _noResident;
    private SelectionStamp _noUnowned;

    /// <summary>Identifies the census and inactive eligibility revision of a negative search.</summary>
    /// <param name="Demand">Exact census owner.</param>
    /// <param name="Generation">Spatial demand revision.</param>
    /// <param name="Revision">Inactive membership/publication revision.</param>
    private readonly record struct SelectionStamp(ReferenceMeshDemand12? Demand, long Generation, long Revision)
    {
        /// <summary>Tests whether the negative search still applies.</summary>
        /// <param name="demand">Current complete demand owner.</param>
        /// <returns>Whether both demand and inactive eligibility are unchanged.</returns>
        internal bool Matches(ReferenceMeshDemand12 demand) => ReferenceEquals(Demand, demand) &&
            Generation == demand.Generation && Revision == demand.CacheRevision;
    }

    /// <summary>Gets whether the exact selected victim still owns its charged resources.</summary>
    internal bool RetirementPending => _pendingVictim is { State: not ResourceResidencyState.Released };

    /// <summary>Evicts the oldest eligible resident only after the previous exact victim has actually released.</summary>
    /// <typeparam name="TNode">Existing cache node whose identity and recency remain application-owned.</typeparam>
    /// <param name="requestedBytes">Device-measured charge for the rejected complete arena block.</param>
    /// <param name="maximumBytes">Fixed physical ceiling; requests above it cannot benefit from eviction.</param>
    /// <param name="meshes">Existing LRU with positive attributed sizes for resident meshes.</param>
    /// <param name="demandedNode">Current demand node, which must remain available for retry.</param>
    /// <param name="getResidency">Returns the node's exact entry without changing cache state.</param>
    /// <param name="demand">Optional complete live demand; exact capture callers retain recency behavior.</param>
    /// <returns>Whether one resident eviction was requested; removal does not imply physical bytes are free.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Either byte count is not positive.</exception>
    /// <exception cref="ArgumentNullException">A cache, node or entry selector is null.</exception>
    internal bool TryRequestEviction<TNode>(long requestedBytes, long maximumBytes,
        LruCache<string, TNode> meshes, TNode demandedNode,
        Func<TNode, ResourceResidencyEntry<string, GpuMeshResources12>?> getResidency,
        ReferenceMeshDemand12? demand = null)
        where TNode : class
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(demandedNode);
        ArgumentNullException.ThrowIfNull(getResidency);
        if (requestedBytes > maximumBytes ||
            _pendingVictim is { State: not ResourceResidencyState.Released })
        {
            return false;
        }

        _pendingVictim = null;
        if (demand is not null)
        {
            if (demand.IsStandIn)
            {
                if (demand.ProtectionOverflow)
                {
                    // A full protection set: a dropped request could be active, so nothing is evicted (C.6).
                    return false;
                }
                // Stand-in: no census covers the camera. The last census and every key requested since
                // coverage was lost stay protected; the least recent other resident is the victim.
                var standInKey = meshes.FindLeastRecent((key, candidate) =>
                    !ReferenceEquals(candidate, demandedNode) &&
                    !demand.IsStandInProtected(key) &&
                    getResidency(candidate) is { State: ResourceResidencyState.Resident });
                if (standInKey is null || !meshes.TryPeek(standInKey, out var standInVictim))
                {
                    return false;
                }
                _pendingVictim = getResidency(standInVictim);
                meshes.Evict(standInKey);
                return true;
            }
            if (!demand.IsComplete)
            {
                return false;
            }
            var victimKey = FindInactiveVictim(meshes, demand,
                candidate => !ReferenceEquals(candidate, demandedNode) &&
                    getResidency(candidate) is { State: ResourceResidencyState.Resident });
            if (victimKey is null || !meshes.TryPeek(victimKey, out var victim))
            {
                return false;
            }
            _pendingVictim = getResidency(victim);
            meshes.Evict(victimKey);
            return true;
        }
        // Physical fragmentation can reject a block while attributed LRU bytes remain well below
        // the logical cap. Ask for one positive resident range, not a physical-byte trim target.
        meshes.TrimToBytes(Math.Max(0, meshes.EstimatedBytes - 1), (_, candidate) =>
        {
            if (ReferenceEquals(candidate, demandedNode) || _pendingVictim is not null ||
                getResidency(candidate) is not { State: ResourceResidencyState.Resident } entry)
            {
                return true;
            }
            _pendingVictim = entry;
            return false;
        });
        return _pendingVictim is not null;
    }

    /// <summary>Finds the farthest inactive identity using its nearest known instance; does not mutate ownership.</summary>
    /// <typeparam name="TNode">Existing cache demand node.</typeparam>
    /// <param name="meshes">Cache whose current keys bound the search.</param>
    /// <param name="demand">Completed live demand census.</param>
    /// <param name="eligible">Selects only nodes safe for the requested operation.</param>
    /// <param name="resident">True for resident pressure selection; false for unowned node-count selection.</param>
    /// <returns>The farthest eligible inactive key, or null when all remaining nodes are protected.</returns>
    internal string? FindInactiveVictim<TNode>(LruCache<string, TNode> meshes,
        ReferenceMeshDemand12 demand, Func<TNode, bool> eligible, bool resident = true)
    {
        if (demand.IsStandIn)
        {
            // Stand-in: recency, never a negative memo, over everything the stand-in does not protect; nothing
            // at all while a protection set is full (C.6).
            return demand.ProtectionOverflow
                ? null
                : meshes.FindLeastRecent((key, candidate) => eligible(candidate) && !demand.IsStandInProtected(key));
        }
        if (!demand.IsComplete || demand.ChangedIdentityOverflow ||
            (resident ? _noResident : _noUnowned).Matches(demand))
        {
            return null;
        }
        string? victim = null;
        var farthest = float.NegativeInfinity;
        foreach (var key in meshes.SnapshotKeys())
        {
            if (demand.Contains(key) || demand.IsChangedIdentity(key) || !meshes.TryPeek(key, out var candidate) ||
                !eligible(candidate))
            {
                continue;
            }
            var distance = demand.NearestDistanceSquared(key);
            if (victim is null || distance > farthest ||
                (distance.Equals(farthest) && StringComparer.OrdinalIgnoreCase.Compare(key, victim) < 0))
            {
                victim = key;
                farthest = distance;
            }
        }
        if (victim is null)
        {
            var stamp = new SelectionStamp(demand, demand.Generation, demand.CacheRevision);
            if (resident)
            {
                _noResident = stamp;
            }
            else
            {
                _noUnowned = stamp;
            }
        }
        return victim;
    }

}
