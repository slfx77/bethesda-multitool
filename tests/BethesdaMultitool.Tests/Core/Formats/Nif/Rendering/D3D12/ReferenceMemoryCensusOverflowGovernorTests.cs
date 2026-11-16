using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Resources;
using Slfx77.Multitool.Core.Lifetime;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Discriminator (d) (FO76-REFS-MOTION C.6, C.8): an overflow is a separate governor reason worth one radius
///     reduction once retirement clears, never a complete census or an unreachable budget; a full protection set
///     stops live eviction instead of dropping requests to recency.
/// </summary>
public sealed class ReferenceMemoryCensusOverflowGovernorTests
{
    /// <summary>
    ///     On the stand-in, a latched overflow reads CensusOverflowed at its radius and nothing else. The policy
    ///     steps once after retirement clears and not again for the same observation. Reported as complete (the
    ///     revision 2 package), it would let the memory policy trim; dropped, Observe would never step.
    /// </summary>
    [Fact]
    public void OverflowIsASeparateReasonWorthOneReductionAfterRetirementClears()
    {
        var demand = new ReferenceMeshDemand12();
        demand.SetCoverage(false);
        demand.MarkOverflowed(100f);
        demand.ConfirmFrame();

        var snapshot = demand.Snapshot(true, false, false);
        Assert.False(snapshot.IsComplete);
        Assert.False(snapshot.BudgetUnreachable);
        Assert.True(snapshot.CensusOverflowed);
        Assert.Equal(100f, snapshot.OverflowRadius);

        var policy = new FullDetailMemoryPolicy(16f, 4f, 1.25f);
        var observed = policy.DemandRevision;
        Assert.False(Observe(policy, observed, retirementPending: true, snapshot));
        Assert.Equal(16f, policy.EffectiveCells);
        Assert.True(Observe(policy, observed, retirementPending: false, snapshot));
        Assert.Equal(12.8f, policy.EffectiveCells);
        Assert.False(Observe(policy, observed, retirementPending: false, snapshot));
        Assert.Equal(12.8f, policy.EffectiveCells);
    }

    /// <summary>At the 4-cell floor the overflow cannot step: the state ends there, with no loop.</summary>
    [Fact]
    public void AtTheFloorTheOverflowEndsWithoutAStep()
    {
        var demand = new ReferenceMeshDemand12();
        demand.SetCoverage(false);
        demand.MarkOverflowed(4f * 4_096f);
        demand.ConfirmFrame();
        var snapshot = demand.Snapshot(true, false, false);

        var policy = new FullDetailMemoryPolicy(4f, 4f, 1.25f);
        Assert.False(Observe(policy, policy.DemandRevision, retirementPending: false, snapshot));
        Assert.Equal(4f, policy.EffectiveCells);
    }

    /// <summary>
    ///     FB-3: a protection overflow that recovers before retirement clears gives no reduction; the same reason
    ///     again is a new overflow and gives one. The renderer's recovery step (ReleaseRecoveredProtectionOverflow:
    ///     the set no longer full, so the latch and the cache's overflow are withdrawn) is ClearOverflow here.
    ///     Without it the latched reason survives recovery and the policy steps 16 to 12.8 at the first
    ///     observation after retirement clears.
    /// </summary>
    [Fact]
    public void ProtectionOverflowThatRecoversBeforeRetirementClearsGivesNoReduction()
    {
        var demand = new ReferenceMeshDemand12(maxStandInRequests: 1);
        demand.SetCoverage(false);
        demand.NoteRequest("a");
        demand.NoteRequest("b");
        Assert.True(demand.ProtectionOverflow);
        demand.MarkOverflowed(100f);
        demand.ConfirmFrame();
        var policy = new FullDetailMemoryPolicy(16f, 4f, 1.25f);
        var observed = policy.DemandRevision;
        Assert.False(Observe(policy, observed, retirementPending: true, demand.Snapshot(true, false, false)));

        // Recovery: a complete census covers, which clears the request set; the renderer withdraws the overflow.
        demand.Begin(default, 100f);
        demand.Complete([]);
        demand.SetCoverage(true);
        Assert.False(demand.ProtectionOverflow);
        demand.ClearOverflow();
        demand.BeginFrame();
        demand.ConfirmFrame();
        var recovered = demand.Snapshot(true, false, false);
        Assert.False(recovered.CensusOverflowed);
        Assert.False(Observe(policy, observed, retirementPending: false, recovered));
        Assert.Equal(16f, policy.EffectiveCells);

        // The same reason again: a new overflow, reported once, and one reduction.
        demand.SetCoverage(false);
        demand.NoteRequest("c");
        demand.NoteRequest("d");
        Assert.True(demand.ProtectionOverflow);
        demand.MarkOverflowed(100f);
        demand.BeginFrame();
        demand.ConfirmFrame();
        Assert.True(Observe(policy, observed, retirementPending: false, demand.Snapshot(true, false, false)));
        Assert.Equal(12.8f, policy.EffectiveCells);
    }

    /// <summary>A cleared latch, an exact pass and an unconfirmed frame all read the overflow as absent.</summary>
    [Fact]
    public void ClearedOrUnconfirmedOverflowIsNotReported()
    {
        var demand = new ReferenceMeshDemand12();
        demand.MarkOverflowed(100f);
        demand.ConfirmFrame();
        Assert.False(demand.Snapshot(false, false, false).CensusOverflowed);
        demand.BeginFrame();
        Assert.False(demand.Snapshot(true, false, false).CensusOverflowed);

        demand.ConfirmFrame();
        Assert.True(demand.Snapshot(true, false, false).CensusOverflowed);
        demand.ClearOverflow();
        demand.BeginFrame();
        demand.ConfirmFrame();
        Assert.False(demand.Snapshot(true, false, false).CensusOverflowed);
    }

    /// <summary>
    ///     BEH-1 (2): a trim requested while covered, then coverage lost and an overflow at the same radius. One
    ///     Observe steps the radius. In the staged package the trim stayed set, RetirementPending stayed true and
    ///     the radius never stepped.
    /// </summary>
    [Fact]
    public void ATrimRequestedBeforeTheStandInCannotHoldTheOverflowStep()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        demand.Include("k", Vector2.Zero);
        demand.Complete([]);
        demand.ConfirmFrame();
        demand.RequestInactiveTrim();
        demand.SetCoverage(false);
        demand.MarkOverflowed(100f);
        demand.BeginFrame();
        demand.ConfirmFrame();
        var snapshot = demand.Snapshot(true, false, false);
        Assert.False(snapshot.RetirementPending);

        var policy = new FullDetailMemoryPolicy(16f, 4f, 1.25f);
        Assert.True(Observe(policy, policy.DemandRevision, snapshot.RetirementPending, snapshot));
        Assert.Equal(12.8f, policy.EffectiveCells);
    }

    /// <summary>
    ///     BEH-5: while an older census still covers, an overflow adds its reason and cancels a pending trim; it
    ///     makes nothing complete that the census did not, and its unreachable flag stays the census's own (false
    ///     here), so the overflow authorizes no census-based trim.
    /// </summary>
    [Fact]
    public void OverflowWhileAnOlderCensusCoversAuthorizesNoTrim()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        demand.Include("k", Vector2.Zero);
        demand.Complete([]);
        demand.ConfirmFrame();
        demand.RequestInactiveTrim();

        demand.MarkOverflowed(100f);
        demand.BeginFrame();
        demand.ConfirmFrame();

        Assert.False(demand.InactiveTrimRequested);
        var snapshot = demand.Snapshot(true, false, false);
        Assert.True(snapshot.CensusOverflowed);
        Assert.False(snapshot.BudgetUnreachable);
        Assert.False(snapshot.RetirementPending);
        Assert.True(demand.IsUsable); // the older census still protects its members
    }

    /// <summary>
    ///     A full request set (bound 2: a, b, c) raises ProtectionOverflow. A victim selected before the overflow
    ///     still drains (its retirement completes, and the policy is no longer pending); after that an unprotected
    ///     resident u is not evicted and no non-resident victim is chosen (a stand-in that keeps recency on overflow
    ///     evicts u). Once the set recovers (a covering complete census clears it), ordinary stand-in eviction
    ///     resumes and u goes (a stop that never lifts keeps it).
    /// </summary>
    [Fact]
    public void FullProtectionSetStopsLiveEvictionUntilItRecovers()
    {
        using var cache = new ResourceResidencyCache<string, GpuMeshResources12>(4096, 16);
        using var lru = ReferenceGeometryPressurePolicyTests.CreateLru(cache);
        var selected = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "selected");
        var unprotected = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "u");
        var demanded = ReferenceGeometryPressurePolicyTests.AddResident(cache, lru, "demanded");
        var demand = new ReferenceMeshDemand12(maxStandInRequests: 2);
        demand.SetCoverage(false);
        var policy = new ReferenceGeometryPressurePolicy12();
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.Equal(ResourceResidencyState.Retiring, selected.State);

        demand.NoteRequest("a");
        demand.NoteRequest("b");
        demand.NoteRequest("c");
        Assert.True(demand.ProtectionOverflow);

        // The victim selected before the overflow still drains.
        selected.ReleaseAfterRetirement();
        Assert.Equal(ResourceResidencyState.Released, selected.State);
        Assert.False(policy.RetirementPending);

        Assert.False(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.True(lru.ContainsKey(unprotected.Key));
        Assert.Equal(ResourceResidencyState.Resident, unprotected.State);
        Assert.Null(policy.FindInactiveVictim(lru, demand, static _ => true, resident: false));

        // Recovery: coverage returns on a complete census, which clears the request set; on the next stand-in
        // ordinary eviction resumes.
        demand.Begin(default, 100f);
        demand.Complete([]);
        demand.SetCoverage(true);
        Assert.False(demand.ProtectionOverflow);
        demand.SetCoverage(false);
        Assert.True(policy.TryRequestEviction(1024, 4096, lru, demanded, static entry => entry, demand));
        Assert.False(lru.ContainsKey(unprotected.Key));
    }

    private static bool Observe(FullDetailMemoryPolicy policy, long observedRevision, bool retirementPending,
        ReferenceMemoryDemandSnapshot12 snapshot) =>
        policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert, observedRevision, snapshot.IsComplete,
            snapshot.BudgetUnreachable, retirementPending, snapshot.AdmissionHeld, snapshot.CensusOverflowed);
}
