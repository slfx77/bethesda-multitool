using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D map holds back an unfinished overlay pass while its ground streams in (owner report of December 18: objects
///     blinked on and off), and stops waiting once the ground stops arriving.
/// </summary>
public sealed class TopDownGroundWaitTests
{
    [Fact]
    public void APassWithAllItsGroundIsShown()
    {
        var wait = new TopDownGroundWait();

        Assert.False(wait.ShouldHold(0));
    }

    [Fact]
    public void PassesAreHeldWhileTheGroundKeepsArriving()
    {
        // WastelandNV's whole-map overlay: 256 ground cells arriving fifteen a pass.
        var wait = new TopDownGroundWait();

        for (var pending = 256; pending > 0; pending -= 15)
        {
            Assert.True(wait.ShouldHold(pending));
        }
        Assert.False(wait.ShouldHold(0));
    }

    [Fact]
    public void TheWaitEndsAfterTwoPassesWithoutGround()
    {
        var wait = new TopDownGroundWait();

        Assert.True(wait.ShouldHold(40));
        Assert.True(wait.ShouldHold(12));
        Assert.True(wait.ShouldHold(12));
        Assert.False(wait.ShouldHold(12));
    }

    [Fact]
    public void ANewViewStartsTheCountAgain()
    {
        var wait = new TopDownGroundWait();

        Assert.True(wait.ShouldHold(12));
        Assert.True(wait.ShouldHold(12));
        // A pan or zoom brings more cells pending than before: not a stall.
        Assert.True(wait.ShouldHold(90));
        Assert.True(wait.ShouldHold(90));
        Assert.False(wait.ShouldHold(90));
    }

    [Fact]
    public void ResetForgetsTheStall()
    {
        var wait = new TopDownGroundWait();
        Assert.True(wait.ShouldHold(12));
        Assert.True(wait.ShouldHold(12));

        wait.Reset();

        Assert.True(wait.ShouldHold(12));
        Assert.True(wait.ShouldHold(12));
        Assert.False(wait.ShouldHold(12));
    }
}
