using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Resources;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;
using Slfx77.Multitool.Core.Lifetime;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Exercises physical-pressure selection against the production LRU, exact residency entries and mesh cleanup.</summary>
public sealed class ReferenceGeometryPressurePolicyTests
{
    /// <summary>Physical fragmentation requests one eligible resident even when attributed bytes are far below the limit.</summary>
    [Fact]
    public void FragmentedBackingEvictsOldestResidentAndProtectsDemandAndPreparation()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var demanded = AddResident(cache, lru, "demanded");
        var prepared = AddResident(cache, lru, "prepared", publish: false);
        var oldest = AddResident(cache, lru, "oldest");
        var newest = AddResident(cache, lru, "newest");
        var policy = new ReferenceGeometryPressurePolicy12();

        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));

        Assert.True(lru.ContainsKey(demanded.Key));
        Assert.True(lru.ContainsKey(prepared.Key));
        Assert.False(lru.ContainsKey(oldest.Key));
        Assert.True(lru.ContainsKey(newest.Key));
        Assert.Equal(ResourceResidencyState.Retiring, oldest.State);
        Assert.Equal(256, cache.TotalBytes);
        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
    }

    /// <summary>Pending CPU pins and failed release keep the exact victim gate closed without evicting every other mesh.</summary>
    [Fact]
    public void PinsAndFailedCleanupDelayFurtherEvictionUntilActualRelease()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var probe = new GpuSubmissionProbe12 { RemainingReleaseFailures = 1 };
        var first = AddResident(cache, lru, "first", probe);
        var second = AddResident(cache, lru, "second");
        var demanded = AddResident(cache, lru, "demanded");
        var policy = new ReferenceGeometryPressurePolicy12();
        Assert.True(cache.TryAcquire(first.Key, out var pin));
        using var retained = pin!;

        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        Assert.Throws<InvalidOperationException>(first.ReleaseAfterRetirement);
        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        retained.Dispose();
        Assert.Throws<AggregateException>(first.ReleaseAfterRetirement);
        Assert.Equal(1, probe.ReleaseAttempts);
        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        Assert.True(lru.ContainsKey(second.Key));
        first.ReleaseAfterRetirement();

        Assert.Equal(2, probe.ReleaseAttempts);
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        Assert.Equal(ResourceResidencyState.Retiring, second.State);
    }

    /// <summary>Reusing and releasing the victim's key cannot complete retirement of the earlier exact entry.</summary>
    [Fact]
    public void SameKeyReplacementCannotUnlockAnEarlierVictim()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var original = AddResident(cache, lru, "reused");
        var next = AddResident(cache, lru, "next");
        var demanded = AddResident(cache, lru, "demanded");
        var policy = new ReferenceGeometryPressurePolicy12();
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        var replacement = AddResident(cache, lru, "reused");
        lru.Evict(replacement.Key);
        replacement.ReleaseAfterRetirement();

        Assert.NotEqual(original.Generation, replacement.Generation);
        Assert.Equal(ResourceResidencyState.Retiring, original.State);
        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        Assert.True(lru.ContainsKey(next.Key));
        original.ReleaseAfterRetirement();
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        Assert.Equal(ResourceResidencyState.Retiring, next.State);
    }

    /// <summary>A denied candidate already retiring does not prevent the first real resident from relieving physical pressure.</summary>
    [Fact]
    public void UnrelatedCandidateRetirementNeitherBlocksNorCompletesVictimRetirement()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var victim = AddResident(cache, lru, "victim");
        var demanded = AddResident(cache, lru, "demanded");
        var failedCandidate = cache.Reserve("denied", 64);
        cache.Remove(failedCandidate.Key);
        var policy = new ReferenceGeometryPressurePolicy12();

        Assert.Equal(64, cache.RetiringBytes);
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        failedCandidate.ReleaseAfterRetirement();
        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry));
        Assert.Equal(ResourceResidencyState.Retiring, victim.State);
        Assert.True(lru.ContainsKey(demanded.Key));
    }

    /// <summary>A block larger than the entire physical budget never evicts meshes that cannot make it fit.</summary>
    [Fact]
    public void ImpossibleRequestLeavesResidentsAndFuturePressureRecoveryIntact()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var victim = AddResident(cache, lru, "victim");
        var demanded = AddResident(cache, lru, "demanded");
        var policy = new ReferenceGeometryPressurePolicy12();

        Assert.False(policy.TryRequestEviction(4097, 4096, lru, demanded, static entry => entry));
        Assert.True(lru.ContainsKey(victim.Key));
        Assert.Equal(ResourceResidencyState.Resident, victim.State);
        Assert.True(policy.TryRequestEviction(4096, 4096, lru, demanded, static entry => entry));
        victim.ReleaseAfterRetirement();
        Assert.False(policy.TryRequestEviction(4096, 4096, lru, demanded, static entry => entry));
        Assert.True(lru.ContainsKey(demanded.Key));
    }

    /// <summary>A later main or shadow instance must be protected before the first mesh starts admission.</summary>
    [Fact]
    public void CompleteDemandProtectsLaterSharedVariantsAndShadowCasters()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var later = AddResident(cache, lru, "source/house#blue");
        var shadow = AddResident(cache, lru, "source/tree#flames-off");
        var inactiveVariant = AddResident(cache, lru, "source/house#red");
        var demanded = AddResident(cache, lru, "source/new");
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100);
        demand.Include(later.Key, new(90, 0));
        demand.Include(shadow.Key, new(95, 0));
        demand.Include(demanded.Key, new(1, 0));
        demand.Complete(lru.SnapshotKeys());
        var policy = new ReferenceGeometryPressurePolicy12();

        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.True(lru.ContainsKey(later.Key));
        Assert.True(lru.ContainsKey(shadow.Key));
        Assert.False(lru.ContainsKey(inactiveVariant.Key));
        Assert.Equal(ResourceResidencyState.Retiring, inactiveVariant.State);
        Assert.Equal(256, cache.TotalBytes);
    }

    /// <summary>Shared geometry's nearby placement beats a far duplicate, irrespective of LRU touch order.</summary>
    [Fact]
    public void InactiveVictimUsesNearestInstanceAndCurrentCensusOrigin()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var shared = AddResident(cache, lru, "shared");
        var far = AddResident(cache, lru, "far");
        var demanded = AddResident(cache, lru, "demanded");
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 1000);
        demand.Include(shared.Key, new(1000, 0));
        demand.Include(shared.Key, new(12, 0));
        demand.Include(far.Key, new(70, 0));
        demand.Complete(lru.SnapshotKeys());
        demand.Begin(new(10, 0), 30);
        demand.Include(demanded.Key, new(10, 0));
        demand.Complete(lru.SnapshotKeys());
        lru.TryGet(far.Key, out _); // MRU is deliberately the correct farthest victim.
        var policy = new ReferenceGeometryPressurePolicy12();

        Assert.Equal(4f, demand.NearestDistanceSquared(shared.Key));
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.True(lru.ContainsKey(shared.Key));
        Assert.False(lru.ContainsKey(far.Key));
    }

    /// <summary>A partial census and a complete but oversized demand never authorize eviction of desired geometry.</summary>
    [Fact]
    public void IncompleteAndAllActiveDemandCannotEvictToHideBudgetFailure()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var first = AddResident(cache, lru, "first");
        var demanded = AddResident(cache, lru, "demanded");
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100);
        demand.Include(demanded.Key, new(1, 0));
        var policy = new ReferenceGeometryPressurePolicy12();
        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        demand.MarkBudgetBlocked(demanded.Key);
        Assert.False(demand.BudgetUnreachable);
        demand.Include(first.Key, new(2, 0));
        demand.Complete(lru.SnapshotKeys());

        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.Equal(2, lru.Count);
        demand.MarkBudgetBlocked(demanded.Key);
        Assert.True(demand.BudgetUnreachable);
        var generation = demand.Generation;
        demand.Begin(default, 80);
        demand.Include(demanded.Key, new(1, 0));
        demand.Complete(lru.SnapshotKeys());
        Assert.True(demand.Generation > generation);
        Assert.Equal(80f, demand.Radius);
        Assert.False(demand.BudgetUnreachable);
    }

    /// <summary>A new census cannot make an earlier victim's pin or failed cleanup count as physical release.</summary>
    [Fact]
    public void LiveCensusRevisionWaitsForExactVictimRelease()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var first = AddResident(cache, lru, "first");
        var second = AddResident(cache, lru, "second");
        var demanded = AddResident(cache, lru, "demanded");
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100);
        demand.Include(demanded.Key, new(1, 0));
        demand.Complete(lru.SnapshotKeys());
        var policy = new ReferenceGeometryPressurePolicy12();
        Assert.True(cache.TryAcquire(first.Key, out var pin));
        using var retained = pin!;
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        demand.Begin(default, 80);
        demand.Include(demanded.Key, new(1, 0));
        demand.Complete(lru.SnapshotKeys());

        Assert.True(policy.RetirementPending);
        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.Throws<InvalidOperationException>(first.ReleaseAfterRetirement);
        Assert.Equal(192, cache.TotalBytes);
        retained.Dispose();
        first.ReleaseAfterRetirement();
        Assert.False(policy.RetirementPending);
        Assert.Equal(128, cache.TotalBytes);
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.Equal(ResourceResidencyState.Retiring, second.State);
    }

    /// <summary>Combined origins and source revisions remain distinct even when the old draw hash is identical.</summary>
    [Fact]
    public void CensusMemoUsesFullAdmissionIdentityInsteadOfCompactDrawHash()
    {
        var first = new ReferenceMeshDemandIdentity12("archive:revision1/path.nif", true, "blue", false, new(1, 2, 3));
        var second = first with { CombinedOrigin = new(4, 5, 6) };
        var replacedSource = first with { SourceKey = "archive:revision2/path.nif" };
        var detachedFlames = first with { FlamesOff = true };
        var memo = new Dictionary<ReferenceMeshDemandIdentity12, string>
        {
            [first] = first.ToCacheKey(),
            [second] = second.ToCacheKey(),
            [replacedSource] = replacedSource.ToCacheKey(),
            [detachedFlames] = detachedFlames.ToCacheKey()
        };
        Assert.Equal(4, memo.Count);
        Assert.Equal(4, memo.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.EndsWith("#combined-origin:1,2,3", memo[first]);
        Assert.EndsWith("#combined-origin:4,5,6", memo[second]);
        var generated = new ReferenceMeshDemandIdentity12("generated:spline:42", false, null, false, null);
        Assert.Equal("generated:spline:42", generated.ToCacheKey());
        var noAlternate = generated with { SourceKey = "source", HasAlternateTextures = false };
        Assert.NotEqual(noAlternate.ToCacheKey(), (noAlternate with { HasAlternateTextures = true }).ToCacheKey());
    }

    /// <summary>Origins equal under structural identity must also have equal formatted admission identities.</summary>
    [Fact]
    public void SignedZeroOriginsUseOneAdmissionIdentity()
    {
        var negativeZero = BitConverter.Int32BitsToSingle(int.MinValue);
        var positive = new ReferenceMeshDemandIdentity12("source", false, null, false, new(0, 0, 0));
        var negative = positive with { CombinedOrigin = new(negativeZero, negativeZero, negativeZero) };
        Assert.Equal(positive, negative);
        Assert.Equal(positive.ToCacheKey(), negative.ToCacheKey());
        Assert.Equal("source#combined-origin:0,0,0", negative.ToCacheKey());
    }

    /// <summary>An early-return frame cannot publish a previous witness or justify trimming against its old spatial set.</summary>
    [Fact]
    public void FrameFreshnessIsSeparateFromReusableSpatialCensus()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100, coverageSlack: 10);
        demand.Include("old", default);
        demand.Complete(["old"]);
        demand.MarkBudgetBlocked("old");
        demand.ConfirmFrame();
        Assert.True(demand.IsCurrent);
        var generation = demand.Generation;
        demand.BeginFrame(); // Ring failure or an early exit never calls ConfirmFrame.
        Assert.False(demand.IsCurrent);
        Assert.True(demand.IsComplete);
        Assert.True(demand.CanReuseSpatial(default, 100));
        Assert.True(demand.BudgetUnreachable);
        Assert.Equal(generation, demand.Generation);
        demand.ConfirmFrame(); // A later successful render may reuse the exact same census.
        Assert.True(demand.IsCurrent);
        demand.Begin(new(200, 0), 100);
        Assert.False(demand.IsCurrent);
        demand.ConfirmFrame();
        Assert.False(demand.IsCurrent); // An incomplete replacement cannot be published.
    }

    /// <summary>Held-work queries visit each current identity once and exclude inactive or unpublished demand.</summary>
    [Fact]
    public void CurrentHoldWitnessExcludesInactiveAndUnpublishedDemand()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100);
        demand.Include("old-held", default);
        demand.Complete(["old-held"]);
        demand.ConfirmFrame();
        Assert.True(demand.AnyCurrent(key => key == "old-held"));

        demand.Begin(default, 80);
        demand.Include("active", default);
        demand.Include("ACTIVE", new(1, 2)); // A second placement shares the same complete identity.
        demand.ConfirmFrame();
        Assert.False(demand.AnyCurrent(static _ => throw new InvalidOperationException("Incomplete census visited.")));
        demand.Complete(["old-held", "active"]);
        Assert.False(demand.AnyCurrent(static _ => throw new InvalidOperationException("Unpublished frame visited.")));
        demand.ConfirmFrame();
        var visited = new List<string>();
        Assert.False(demand.AnyCurrent(key =>
        {
            visited.Add(key);
            return key == "old-held";
        }));
        Assert.Equal(["active"], visited);
        Assert.True(demand.AnyCurrent(key => key == "active"));

        demand.BeginFrame();
        Assert.False(demand.AnyCurrent(static _ => throw new InvalidOperationException("Stale frame visited.")));
        demand.UpdateOrigin(new(1, 1)); // Reuse must preserve the current key list without rebuilding it.
        demand.ConfirmFrame();
        Assert.True(demand.AnyCurrent(key => key == "active"));
        visited.Clear();
        Assert.False(demand.AnyCurrent(key =>
        {
            visited.Add(key);
            return false;
        }));
        Assert.Equal(["active"], visited);
        demand.Reset();
        Assert.False(demand.AnyCurrent(static _ => throw new InvalidOperationException("Previous world visited.")));
    }

    /// <summary>Repeated blocked demands and Watch holds scan once until inactive eligibility actually changes.</summary>
    [Fact]
    public void NoEligibleVictimMemoSurvivesActiveFailuresAndInvalidatesOnInactivePublication()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = CreateLru(cache);
        var prepared = AddResident(cache, lru, "inactive", publish: false);
        var active = AddResident(cache, lru, "active");
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100);
        demand.Include(active.Key, default);
        demand.Complete(lru.SnapshotKeys());
        var policy = new ReferenceGeometryPressurePolicy12();
        var visits = 0;
        bool Eligible(ResourceResidencyEntry<string, GpuMeshResources12> entry)
        {
            visits++;
            return entry.State == ResourceResidencyState.Resident;
        }
        for (var attempt = 0; attempt < 100; attempt++)
        {
            Assert.Null(policy.FindInactiveVictim(lru, demand, Eligible));
            demand.NotifyCacheMutation(active.Key);
        }
        Assert.Equal(1, visits);
        prepared.PublishPrepared();
        demand.NotifyCacheMutation(prepared.Key);
        Assert.Equal(prepared.Key, policy.FindInactiveVictim(lru, demand, Eligible));
        Assert.Equal(2, visits);
    }

    /// <summary>Reuse cannot expand beyond the original slack, even when the next view would permit more drift.</summary>
    [Fact]
    public void SpatialReuseProtectsEnteringEdgesOnlyInsideEstablishedEnvelope()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100, coverageSlack: 10);
        demand.Include("entering-edge", new(109, 0));
        demand.Complete([]);
        var generation = demand.Generation;
        Assert.True(demand.CanReuseSpatial(new(10, 10), 100));
        Assert.True(demand.Contains("entering-edge"));
        demand.UpdateOrigin(new(10, 0));
        Assert.Equal(9801f, demand.NearestDistanceSquared("entering-edge"));
        Assert.Equal(generation, demand.Generation);
        Assert.False(demand.CanReuseSpatial(new(11, 0), 100));
        Assert.False(demand.CanReuseSpatial(default, 101));
        demand.Begin(default, 100); // Exact establishment has no inherited live slack.
        demand.Complete([]);
        Assert.False(demand.CanReuseSpatial(new(1, 0), 100));
    }

    /// <summary>World replacement discards every old position and failure without reusing a census revision.</summary>
    [Fact]
    public void WorldResetInvalidatesDemandAndHistory()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100);
        demand.Include("old", new(5, 0));
        demand.Complete(["old"]);
        demand.MarkBudgetBlocked("old");
        var generation = demand.Generation;
        demand.Reset();
        Assert.True(demand.Generation > generation);
        Assert.False(demand.IsComplete);
        Assert.False(demand.BudgetUnreachable);
        Assert.False(demand.Contains("old"));
        Assert.Equal(float.PositiveInfinity, demand.NearestDistanceSquared("old"));
    }

    /// <summary>Creates recency storage whose eviction retires entries without pretending that their resources have released.</summary>
    /// <param name="cache">Exact residency owner retained for later proven retirement.</param>
    /// <returns>An LRU charging only resident meshes, as the production cache does after publication.</returns>
    private static LruCache<string, ResourceResidencyEntry<string, GpuMeshResources12>> CreateLru(
        ResourceResidencyCache<string, GpuMeshResources12> cache) =>
        new("physical-pressure-test", ResourceCategory.GpuAttributed,
            sizeOf: static (_, entry) => entry.State == ResourceResidencyState.Resident ? entry.AllocationBytes : 0,
            onEvicted: (key, _) => cache.Remove(key));

    /// <summary>Creates production geometry ownership without native allocation and adds its exact entry to recency storage.</summary>
    /// <param name="cache">Residency owner for the test.</param>
    /// <param name="lru">Recency storage under test.</param>
    /// <param name="key">Source-local resource identity.</param>
    /// <param name="probe">Optional release failure and observation probe.</param>
    /// <param name="publish">Whether to publish; false leaves a prepared candidate that must be skipped.</param>
    /// <returns>The exact prepared or resident entry.</returns>
    private static ResourceResidencyEntry<string, GpuMeshResources12> AddResident(
        ResourceResidencyCache<string, GpuMeshResources12> cache,
        LruCache<string, ResourceResidencyEntry<string, GpuMeshResources12>> lru,
        string key, GpuSubmissionProbe12? probe = null, bool publish = true)
    {
        var resources = GpuMeshResources12.CreateForResidency(_ => probe?.Dispose(), _ => { });
        resources.AcquireGeometry(() => default);
        resources.Commit();
        var entry = cache.Reserve(key, 64);
        entry.Attach(resources);
        entry.MarkPrepared();
        if (publish) entry.PublishPrepared();
        lru.Set(key, entry);
        return entry;
    }
}
