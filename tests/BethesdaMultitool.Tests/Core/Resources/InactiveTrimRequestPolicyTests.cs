using BethesdaMultitool.Core.Resources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Resources;

/// <summary>
///     FO76-REFS-MOTION FB-2: when the radius policy's inactive trim is requested again after the reference demand
///     cancelled it. Arguments of Observe: shedding, held, census complete, overflow latched, cancellation count.
/// </summary>
public sealed class InactiveTrimRequestPolicyTests
{
    /// <summary>
    ///     Sustained Shed: the edge's trim passes on, coverage is lost and the trim cancelled (count 0 to 1), and
    ///     the first complete observation with no overflow requests it again, once. The edge-only policy of before
    ///     (requests on rising edges only) returns false at the third observation. (A hold cancelled by coverage
    ///     loss needs no replay: the view reads the hold false on the stand-in, so its return is a new edge.)
    /// </summary>
    [Fact]
    public void CancelledTrimIsRequestedAgainOnceACensusCovers()
    {
        var policy = new InactiveTrimRequestPolicy();

        Assert.True(policy.Observe(true, false, true, false, 0));
        Assert.False(policy.Observe(true, false, false, false, 1));
        Assert.True(policy.CancelledPending);

        Assert.True(policy.Observe(true, false, true, false, 1));
        Assert.False(policy.CancelledPending);
        Assert.False(policy.Observe(true, false, true, false, 1));
    }

    /// <summary>
    ///     A cancelled trim whose condition ended (Shed gone by the time a census covers) is forgotten, not replayed:
    ///     a policy that requests every cancelled trim again regardless of its condition returns true at the last
    ///     observation.
    /// </summary>
    [Fact]
    public void CancelledTrimWhoseConditionEndedIsForgotten()
    {
        var policy = new InactiveTrimRequestPolicy();
        Assert.True(policy.Observe(true, false, true, false, 0));
        Assert.False(policy.Observe(true, false, false, false, 1));
        Assert.False(policy.Observe(false, false, false, false, 1));

        Assert.False(policy.Observe(false, false, true, false, 1));
        Assert.False(policy.CancelledPending);
        Assert.False(policy.Observe(false, false, true, false, 1));
    }

    /// <summary>
    ///     C.8: an overflow authorizes no trim. An overflow latched while an older census still covers cancels the
    ///     trim (count 0 to 1); the trim waits while the latch holds and is requested once it is gone, Shed or the
    ///     hold still holding. A policy that ignores the latch returns true at the second observation; the
    ///     edge-only policy returns false at the third (no new edge: the census stayed complete).
    /// </summary>
    /// <param name="shedding">Shed holds throughout.</param>
    /// <param name="held">The growth hold holds throughout.</param>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CancelledTrimWaitsWhileAnOverflowIsLatched(bool shedding, bool held)
    {
        var policy = new InactiveTrimRequestPolicy();
        Assert.True(policy.Observe(shedding, held, true, false, 0));

        Assert.False(policy.Observe(shedding, held, true, true, 1));
        Assert.True(policy.CancelledPending);
        Assert.True(policy.Observe(shedding, held, true, false, 1));
        Assert.False(policy.Observe(shedding, held, true, false, 1));
    }

    /// <summary>
    ///     A trim that completed (the count does not move) is not requested again while Shed and a complete census
    ///     persist: a level-triggered policy (request whenever the condition holds) returns true every frame.
    /// </summary>
    [Fact]
    public void CompletedTrimIsNotRequestedTwice()
    {
        var policy = new InactiveTrimRequestPolicy();
        Assert.True(policy.Observe(true, false, true, false, 0));

        Assert.False(policy.Observe(true, false, true, false, 0));
        Assert.False(policy.Observe(true, false, true, false, 0));
        Assert.False(policy.Observe(true, false, true, false, null));
        Assert.False(policy.CancelledPending);
    }

    /// <summary>
    ///     The first count seen (5) is a baseline, not a cancellation: a policy starting from 0 reads one and holds
    ///     a cancelled trim at the first observation. A radius step's request passes once at a complete frame.
    /// </summary>
    [Fact]
    public void FirstCountIsABaselineAndAStepRequestsOneTrim()
    {
        var policy = new InactiveTrimRequestPolicy();
        Assert.False(policy.Observe(true, false, false, false, 5));
        Assert.False(policy.CancelledPending);
        Assert.True(policy.Requested);
        Assert.True(policy.Observe(true, false, true, false, 5));
        Assert.False(policy.Observe(true, false, true, false, 5));

        policy.Request();
        Assert.False(policy.Observe(true, false, false, false, 5));
        Assert.True(policy.Observe(true, false, true, false, 5));
        Assert.False(policy.Observe(true, false, true, false, 5));
    }
}
