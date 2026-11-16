using BethesdaMultitool.Core.Resources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Resources;

/// <summary>Exercises requested/effective radius ownership independently of the native renderer.</summary>
public sealed class FullDetailMemoryPolicyTests
{
    /// <summary>Unknown or non-shedding DXGI readings do not invent a lower radius.</summary>
    /// <param name="zone">A non-shedding signal state.</param>
    [Theory]
    [InlineData(VramPressureZone.Inert)]
    [InlineData(VramPressureZone.Relaxed)]
    [InlineData(VramPressureZone.Watch)]
    internal void SignalWithoutPressurePreservesRequestedCoverage(VramPressureZone zone)
    {
        var policy = new FullDetailMemoryPolicy(61.03515625f, 4f, 1.25f);
        Assert.False(policy.Observe(zone, zone, policy.DemandRevision, true, false, false));
        Assert.Equal(61.03515625f, policy.RequestedCells);
        Assert.Equal(61.03515625f, policy.EffectiveCells);
        Assert.False(policy.IsLimited);
    }

    /// <summary>Watch holds a larger request but always allows the user's explicit lower radius.</summary>
    [Fact]
    public void WatchRetainsHigherRequestAndHonorsLowerRequest()
    {
        var policy = new FullDetailMemoryPolicy(16f, 4f, 1.25f);
        policy.Observe(VramPressureZone.Watch, VramPressureZone.Inert,
            policy.DemandRevision, true, false, false);
        policy.Request(20f);
        Assert.Equal(20f, policy.RequestedCells);
        Assert.Equal(16f, policy.EffectiveCells);
        Assert.True(policy.IsLimited);
        policy.Request(12.8f);
        Assert.Equal(12.8f, policy.RequestedCells);
        Assert.Equal(12.8f, policy.EffectiveCells);
        Assert.False(policy.IsLimited);
    }

    /// <summary>Resolved current demand held at Watch eventually makes progress without waiting for Shed.</summary>
    /// <param name="nonLocal">Whether the hold comes from non-local rather than local memory.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SustainedWatchHoldReducesOnlyAfterCompleteDwell(bool nonLocal)
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        var local = nonLocal ? VramPressureZone.Inert : VramPressureZone.Watch;
        var upload = nonLocal ? VramPressureZone.Watch : VramPressureZone.Inert;
        var originalRevision = policy.DemandRevision;
        for (var sample = 1; sample < VramBudgetSignal.MinimumSamplesInZone; sample++)
        {
            Assert.False(policy.Observe(local, upload, originalRevision, true, false, false, true));
        }
        Assert.Equal(20f, policy.EffectiveCells);
        Assert.True(policy.Observe(local, upload, originalRevision, true, false, false, true));
        Assert.Equal(20f, policy.RequestedCells);
        Assert.Equal(16f, policy.EffectiveCells);
        Assert.True(policy.DemandRevision > originalRevision);

        Assert.False(policy.Observe(local, upload, originalRevision, true, false, false, true));
        for (var sample = 1; sample < VramBudgetSignal.MinimumSamplesInZone; sample++)
        {
            Assert.False(policy.Observe(local, upload, policy.DemandRevision, true, false, false, true));
        }
        Assert.Equal(16f, policy.EffectiveCells);
        Assert.True(policy.Observe(local, upload, policy.DemandRevision, true, false, false, true));
        Assert.Equal(12.8f, policy.EffectiveCells);
        Assert.Equal(20f, policy.RequestedCells);
    }

    /// <summary>Fixed allocations or unrelated queue activity cannot lower coverage at Watch.</summary>
    [Fact]
    public void WatchWithoutHeldCurrentDemandDoesNotReduceCoverage()
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        for (var sample = 0; sample < VramBudgetSignal.MinimumSamplesInZone * 4; sample++)
        {
            Assert.False(policy.Observe(VramPressureZone.Watch, VramPressureZone.Watch,
                policy.DemandRevision, true, false, false, admissionHeld: false));
        }
        Assert.Equal(20f, policy.RequestedCells);
        Assert.Equal(20f, policy.EffectiveCells);
    }

    /// <summary>Only consecutive current, complete, settled hold observations authorize a Watch step.</summary>
    /// <param name="interruption">The reason the previous hold evidence is no longer usable.</param>
    [Theory]
    [InlineData("stale")]
    [InlineData("incomplete")]
    [InlineData("retiring")]
    [InlineData("unheld")]
    [InlineData("relaxed")]
    public void InterruptedWatchHoldMustEstablishFreshDwell(string interruption)
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        for (var sample = 1; sample < VramBudgetSignal.MinimumSamplesInZone; sample++)
        {
            Assert.False(policy.Observe(VramPressureZone.Watch, VramPressureZone.Inert,
                policy.DemandRevision, true, false, false, true));
        }
        Assert.False(policy.Observe(
            interruption == "relaxed" ? VramPressureZone.Relaxed : VramPressureZone.Watch,
            VramPressureZone.Inert,
            interruption == "stale" ? policy.DemandRevision - 1 : policy.DemandRevision,
            demandComplete: interruption != "incomplete", budgetUnreachable: false,
            retirementPending: interruption == "retiring", admissionHeld: interruption != "unheld"));
        for (var sample = 1; sample < VramBudgetSignal.MinimumSamplesInZone; sample++)
        {
            Assert.False(policy.Observe(VramPressureZone.Watch, VramPressureZone.Inert,
                policy.DemandRevision, true, false, false, true));
        }
        Assert.Equal(20f, policy.EffectiveCells);
        Assert.True(policy.Observe(VramPressureZone.Watch, VramPressureZone.Inert,
            policy.DemandRevision, true, false, false, true));
        Assert.Equal(16f, policy.EffectiveCells);
    }

    /// <summary>A newly published Watch signal holds requests before the next scheduled policy observation.</summary>
    /// <param name="previousZone">The previously observed nonblocking state.</param>
    [Theory]
    [InlineData(VramPressureZone.Inert)]
    [InlineData(VramPressureZone.Relaxed)]
    internal void FreshGrowthHoldAppliesBeforeNextPolicyObservation(VramPressureZone previousZone)
    {
        var policy = new FullDetailMemoryPolicy(16f, 4f, 1.25f);
        policy.Observe(previousZone, previousZone, policy.DemandRevision, true, false, false);
        policy.Request(20f, blockGrowth: true);
        Assert.Equal(20f, policy.RequestedCells);
        Assert.Equal(16f, policy.EffectiveCells);
        Assert.True(policy.IsLimited);
        policy.Request(12.8f, blockGrowth: true);
        Assert.Equal(12.8f, policy.RequestedCells);
        Assert.Equal(12.8f, policy.EffectiveCells);
        Assert.False(policy.IsLimited);
    }

    /// <summary>Either segment can require a reduction without changing the stored request.</summary>
    /// <param name="local">Device-local pressure.</param>
    /// <param name="nonLocal">Upload-heap pressure.</param>
    [Theory]
    [InlineData(VramPressureZone.Shed, VramPressureZone.Inert)]
    [InlineData(VramPressureZone.Inert, VramPressureZone.Shed)]
    [InlineData(VramPressureZone.Emergency, VramPressureZone.Relaxed)]
    internal void PressureReducesEffectiveRadiusOnly(VramPressureZone local, VramPressureZone nonLocal)
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        Assert.True(policy.Observe(local, nonLocal, policy.DemandRevision, true, false, false));
        Assert.Equal(20f, policy.RequestedCells);
        Assert.Equal(16f, policy.EffectiveCells);
    }

    /// <summary>A known cache limit remains actionable when DXGI cannot supply a usable budget.</summary>
    [Fact]
    public void KnownCacheLimitDoesNotDependOnDxgiAvailability()
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        Assert.True(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            policy.DemandRevision, true, true, false));
        Assert.Equal(16f, policy.EffectiveCells);
    }

    /// <summary>The same impossible demand cannot staircase reductions before its replacement is established.</summary>
    [Fact]
    public void OldCensusAndPendingRetirementCannotAuthorizeRepeatedSteps()
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        var oldRevision = policy.DemandRevision;
        Assert.True(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            oldRevision, true, true, false));
        Assert.False(policy.Observe(VramPressureZone.Emergency, VramPressureZone.Emergency,
            oldRevision, true, true, false));
        Assert.False(policy.Observe(VramPressureZone.Emergency, VramPressureZone.Emergency,
            policy.DemandRevision, false, true, false));
        Assert.False(policy.Observe(VramPressureZone.Emergency, VramPressureZone.Emergency,
            policy.DemandRevision, true, true, true));
        Assert.Equal(16f, policy.EffectiveCells);
        Assert.True(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            policy.DemandRevision, true, true, false));
        Assert.Equal(12.8f, policy.EffectiveCells);
    }

    /// <summary>Persistent peak-held DXGI pressure does not reduce on every newly presented frame.</summary>
    [Fact]
    public void DxgiOnlyPressureWaitsExistingSampleDwell()
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        Assert.True(policy.Observe(VramPressureZone.Shed, VramPressureZone.Inert,
            policy.DemandRevision, true, false, false));
        for (var i = 1; i < VramBudgetSignal.MinimumSamplesInZone; i++)
        {
            Assert.False(policy.Observe(VramPressureZone.Shed, VramPressureZone.Inert,
                policy.DemandRevision, true, false, false));
        }
        Assert.Equal(16f, policy.EffectiveCells);
        Assert.True(policy.Observe(VramPressureZone.Shed, VramPressureZone.Inert,
            policy.DemandRevision, true, false, false));
        Assert.Equal(12.8f, policy.EffectiveCells);
    }

    /// <summary>Pressure release never regrows the view; a new same-cell-size world restores the request.</summary>
    [Fact]
    public void WorldResetRestoresRequestAndRejectsPriorWorldCensus()
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        policy.Observe(VramPressureZone.Shed, VramPressureZone.Inert,
            policy.DemandRevision, true, false, false);
        policy.Observe(VramPressureZone.Relaxed, VramPressureZone.Relaxed,
            policy.DemandRevision, true, false, false);
        Assert.Equal(16f, policy.EffectiveCells);
        var priorWorld = policy.DemandRevision;
        policy.ResetForWorld();
        Assert.Equal(20f, policy.RequestedCells);
        Assert.Equal(20f, policy.EffectiveCells);
        Assert.False(policy.IsLimited);
        Assert.False(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            priorWorld, true, true, false));
        Assert.True(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            policy.DemandRevision, true, true, false));
    }

    /// <summary>A user request that changes the effective radius invalidates an older complete demand.</summary>
    [Fact]
    public void ExplicitRadiusChangeRequiresNewDemand()
    {
        var policy = new FullDetailMemoryPolicy(20f, 4f, 1.25f);
        var previous = policy.DemandRevision;
        policy.Request(12.8f);
        Assert.False(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            previous, true, true, false));
        Assert.Equal(12.8f, policy.EffectiveCells);
    }

    /// <summary>Even an impossible single asset cannot drive the view below its established interactive floor.</summary>
    [Fact]
    public void FloorStopsFurtherReductionWithoutFalsifyingTheRequest()
    {
        var policy = new FullDetailMemoryPolicy(5f, 4f, 1.25f);
        Assert.True(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            policy.DemandRevision, true, true, false));
        Assert.False(policy.Observe(VramPressureZone.Emergency, VramPressureZone.Emergency,
            policy.DemandRevision, true, true, false));
        Assert.Equal(4f, policy.EffectiveCells);
        Assert.Equal(5f, policy.RequestedCells);
        Assert.True(policy.IsLimited);
    }

    /// <summary>
    ///     A census overflow (FO76-REFS-MOTION C.8) steps once with demandComplete false, never while retirement is
    ///     pending, never on a stale observation, and not at the floor. Treated like an incomplete census (the
    ///     rule before the overflow reason), it would never step.
    /// </summary>
    [Fact]
    public void CensusOverflowStepsOnceAfterRetirementClears()
    {
        var policy = new FullDetailMemoryPolicy(16f, 4f, 1.25f);
        var observed = policy.DemandRevision;
        Assert.False(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            observed, false, false, true, censusOverflowed: true));
        Assert.Equal(16f, policy.EffectiveCells);
        Assert.True(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            observed, false, false, false, censusOverflowed: true));
        Assert.Equal(12.8f, policy.EffectiveCells);
        Assert.False(policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            observed, false, false, false, censusOverflowed: true));
        Assert.Equal(12.8f, policy.EffectiveCells);

        var floor = new FullDetailMemoryPolicy(4f, 4f, 1.25f);
        Assert.False(floor.Observe(VramPressureZone.Inert, VramPressureZone.Inert,
            floor.DemandRevision, false, false, false, censusOverflowed: true));
        Assert.Equal(4f, floor.EffectiveCells);
    }

    /// <summary>Without the overflow reason an incomplete census still never steps.</summary>
    [Fact]
    public void WithoutOverflowAnIncompleteCensusStillNeverSteps()
    {
        var policy = new FullDetailMemoryPolicy(16f, 4f, 1.25f);
        Assert.False(policy.Observe(VramPressureZone.Emergency, VramPressureZone.Emergency,
            policy.DemandRevision, false, true, false));
        Assert.Equal(16f, policy.EffectiveCells);
    }
}
