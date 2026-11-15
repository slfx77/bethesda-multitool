using System.Globalization;
using System.Numerics;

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
internal readonly record struct ReferenceMemoryDemandSnapshot12(
    long Generation, float Radius, bool IsComplete, bool BudgetUnreachable, bool RetirementPending,
    bool AdmissionHeld = false);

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
    private Vector2 _origin;
    private Vector2 _establishedOrigin;
    private float _coverageSlack;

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
    /// <summary>Invalidates the public frame witness while preserving the reusable spatial census.</summary>
    internal void BeginFrame() => IsCurrent = false;
    /// <summary>Publishes only an already completed census after successful rendering.</summary>
    internal void ConfirmFrame() => IsCurrent = IsComplete;
    /// <summary>Gets whether any current decoded demand was rejected by a hard budget.</summary>
    internal bool BudgetUnreachable => IsComplete && _blocked.Count != 0;

    /// <summary>Starts a complete replacement census without discarding inactive cached position history.</summary>
    /// <param name="origin">World-space center used to establish coverage.</param>
    /// <param name="radius">Requested effective radius in world units.</param>
    /// <param name="coverageSlack">Conservative per-axis drift included during enumeration.</param>
    internal void Begin(Vector2 origin, float radius, float coverageSlack = 0)
    {
        Generation = checked(Generation + 1);
        _origin = origin;
        _establishedOrigin = origin;
        _coverageSlack = coverageSlack;
        Radius = radius;
        IsComplete = false;
        IsCurrent = false;
        _currentKeys.Clear();
        _blocked.Clear();
    }

    /// <summary>Reuses only the radius and center range covered by this census's original conservative envelope.</summary>
    /// <param name="origin">Current world-space center.</param>
    /// <param name="radius">Current effective radius.</param>
    /// <returns>Whether the original census covers the current spatial demand.</returns>
    internal bool CanReuseSpatial(Vector2 origin, float radius) => IsComplete && radius.Equals(Radius) &&
        MathF.Abs(origin.X - _establishedOrigin.X) <= _coverageSlack &&
        MathF.Abs(origin.Y - _establishedOrigin.Y) <= _coverageSlack;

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

    /// <summary>Publishes the complete census and bounds old position history to keys still in the cache.</summary>
    /// <param name="cachedKeys">Current cache membership whose old positions may be retained.</param>
    internal void Complete(IEnumerable<string> cachedKeys)
    {
        var retained = new HashSet<string>(cachedKeys, StringComparer.OrdinalIgnoreCase);
        foreach (var key in _demands.Keys.ToArray())
        {
            if (_demands[key].Generation != Generation && !retained.Contains(key))
            {
                _demands.Remove(key);
            }
        }
        IsComplete = true;
    }

    /// <summary>Tests exact active identity, including shared variants and shadow-only demand.</summary>
    /// <param name="key">Complete admission identity.</param>
    /// <returns>Whether the identity belongs to this complete census.</returns>
    internal bool Contains(string key) => IsComplete &&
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
    internal bool IsBudgetBlocked(string key) => IsComplete && _blocked.Contains(key);

    /// <summary>Clears one identity's failure when its admission succeeds.</summary>
    /// <param name="key">Identity successfully reserved.</param>
    internal void MarkAdmitted(string key) => _blocked.Remove(key);

    /// <summary>Invalidates world-specific identities while keeping revision monotonic.</summary>
    internal void Reset()
    {
        Begin(default, 0);
        _demands.Clear();
    }
}
