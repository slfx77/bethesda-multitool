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
}
