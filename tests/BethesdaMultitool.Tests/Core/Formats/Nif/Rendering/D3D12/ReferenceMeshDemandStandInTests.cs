using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Resources;
using Slfx77.Multitool.Core.Lifetime;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The stand-in (FO76-REFS-MOTION C.2): without a covering census the last census and every key requested since
///     coverage was lost are protected, and everything else goes by recency.
/// </summary>
public sealed class ReferenceMeshDemandStandInTests
{
    /// <summary>
    ///     Residents, least recent first: m (a census member), q (requested since), u (unprotected), d (demanded).
    ///     Only u goes. "Protect everything" evicts nothing; "census only" evicts q; plain recency evicts m.
    /// </summary>
    [Fact]
    public void StandInEvictsTheLeastRecentUnprotectedResident()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = ReferenceGeometryPressurePolicyTests.CreateLru(cache);
        var member = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "member");
        var requested = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "requested");
        var unprotected = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "unprotected");
        var demanded = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "demanded");
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        demand.Include(member.Key, new Vector2(1, 0));
        demand.Complete(lru.SnapshotKeys());
        demand.SetCoverage(false);
        demand.NoteRequest(requested.Key);
        var policy = new ReferenceGeometryPressurePolicy12();

        Assert.True(demand.IsStandIn);
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));

        Assert.False(lru.ContainsKey(unprotected.Key));
        Assert.Equal(ResourceResidencyState.Retiring, unprotected.State);
        Assert.True(lru.ContainsKey(member.Key));
        Assert.True(lru.ContainsKey(requested.Key));
        Assert.True(lru.ContainsKey(demanded.Key));
    }

    /// <summary>Control: an incomplete census that is not a stand-in still evicts nothing.</summary>
    [Fact]
    public void IncompleteCensusThatIsNotAStandInEvictsNothing()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = ReferenceGeometryPressurePolicyTests.CreateLru(cache);
        var first = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "first");
        var demanded = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "demanded");
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        var policy = new ReferenceGeometryPressurePolicy12();

        Assert.False(demand.IsStandIn);
        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.True(lru.ContainsKey(first.Key));
    }

    /// <summary>
    ///     A full mesh LRU on the stand-in, before any census: the least recent unprotected node without residency
    ///     goes. The covered path answers null here (no complete census), and ignoring the requests answers the
    ///     requested node.
    /// </summary>
    [Fact]
    public void StandInFindsTheLeastRecentUnprotectedNonResidentNode()
    {
        using var lru = new LruCache<string, Node>("stand-in-test", ResourceCategory.CpuCache);
        lru.Set("requested", new Node(Resident: false));
        lru.Set("resident", new Node(Resident: true));
        lru.Set("free", new Node(Resident: false));
        lru.Set("newest", new Node(Resident: false));
        var demand = new ReferenceMeshDemand12();
        demand.SetCoverage(false);
        demand.NoteRequest("requested");
        var policy = new ReferenceGeometryPressurePolicy12();

        Assert.Equal("free", policy.FindInactiveVictim(lru, demand, static node => !node.Resident, resident: false));
    }

    /// <summary>Requests are recorded only on the stand-in, bounded, and released by coverage or a reset.</summary>
    [Fact]
    public void RequestSetIsBoundedAndClearedByCoverageOrReset()
    {
        var demand = new ReferenceMeshDemand12(maxStandInRequests: 2);
        demand.NoteRequest("covered");
        Assert.Equal(0, demand.StandInRequestedCount);

        demand.SetCoverage(false);
        demand.NoteRequest("a");
        demand.NoteRequest("b");
        demand.NoteRequest("c");
        Assert.Equal(2, demand.StandInRequestedCount);
        Assert.True(demand.StandInRequestedOverflow);
        Assert.True(demand.ProtectionOverflow);
        Assert.True(demand.IsStandInProtected("a"));
        Assert.False(demand.IsStandInProtected("c"));

        demand.SetCoverage(true); // no complete census yet: coverage cannot be back on one
        Assert.Equal(2, demand.StandInRequestedCount);
        demand.Begin(default, 100f);
        demand.Complete([]);
        demand.SetCoverage(true);
        Assert.Equal(0, demand.StandInRequestedCount);
        Assert.False(demand.StandInRequestedOverflow);
        Assert.False(demand.ProtectionOverflow);

        demand.SetCoverage(false);
        demand.NoteRequest("d");
        Assert.Equal(1, demand.StandInRequestedCount);
        demand.Reset();
        Assert.Equal(0, demand.StandInRequestedCount);
        Assert.False(demand.IsStandIn);
    }

    /// <summary>
    ///     Off coverage the census authorizes nothing (no refusal, no witness, no unreachable budget) yet keeps its
    ///     blocked set: coverage regained brings the same blocked key back within the same generation.
    /// </summary>
    [Fact]
    public void NotCoveringSuspendsTheCensusReadersWithoutClearingThem()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        demand.Include("k", Vector2.Zero);
        demand.Complete([]);
        demand.MarkBudgetBlocked("k");
        Assert.True(demand.IsBudgetBlocked("k"));
        var generation = demand.Generation;

        demand.SetCoverage(false);
        Assert.False(demand.IsBudgetBlocked("k"));
        Assert.False(demand.BudgetUnreachable);
        Assert.False(demand.Contains("k"));
        Assert.True(demand.IsStandInProtected("k"));
        demand.ConfirmFrame();
        Assert.False(demand.IsCurrent);
        Assert.False(demand.AnyCurrent(static _ => true));

        demand.SetCoverage(true);
        Assert.True(demand.IsBudgetBlocked("k"));
        Assert.Equal(generation, demand.Generation);
        demand.ConfirmFrame();
        Assert.True(demand.IsCurrent);
    }

    /// <summary>
    ///     BEH-1 (1): a requested inactive trim that cannot drain on the stand-in must not hold RetirementPending.
    ///     Losing coverage cancels it; before the fix the flag stayed set until a covering census drained it.
    ///     FB-2: the cancellation is counted once, for the memory policy; losing coverage again with no trim
    ///     pending, and a trim that completes, count nothing.
    /// </summary>
    [Fact]
    public void LosingCoverageCancelsARequestedTrim()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        demand.Include("k", Vector2.Zero);
        demand.Complete([]);
        demand.ConfirmFrame();
        demand.RequestInactiveTrim();
        Assert.True(demand.Snapshot(true, false, false).RetirementPending);
        Assert.Equal(0, demand.Snapshot(true, false, false).TrimCancellations);

        demand.SetCoverage(false);
        demand.BeginFrame();
        demand.ConfirmFrame();

        Assert.False(demand.InactiveTrimRequested);
        Assert.False(demand.Snapshot(true, false, false).RetirementPending);
        Assert.True(demand.Snapshot(true, true, false).RetirementPending); // the cache's own retirements stay
        Assert.Equal(1, demand.Snapshot(true, false, false).TrimCancellations);

        demand.SetCoverage(false);
        demand.SetCoverage(true);
        demand.RequestInactiveTrim();
        demand.CancelInactiveTrim(); // drained: completed
        Assert.Equal(1, demand.InactiveTrimCancellations);
    }

    /// <summary>The stated side effect: on the stand-in a member's mutation bumps the cache revision.</summary>
    [Fact]
    public void StandInMutationOfAMemberBumpsTheCacheRevision()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        demand.Include("member", Vector2.Zero);
        demand.Complete([]);
        var revision = demand.CacheRevision;

        demand.NotifyCacheMutation("member");
        Assert.Equal(revision, demand.CacheRevision);
        demand.SetCoverage(false);
        demand.NotifyCacheMutation("member");
        Assert.Equal(revision + 1, demand.CacheRevision);
    }

    /// <summary>A mesh-cache node stand-in: only its residency matters to victim selection.</summary>
    /// <param name="Resident">Whether the node owns resident geometry.</param>
    private sealed record Node(bool Resident);
}
