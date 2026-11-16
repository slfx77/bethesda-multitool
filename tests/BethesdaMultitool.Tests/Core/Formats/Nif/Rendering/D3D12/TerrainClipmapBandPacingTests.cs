using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The terrain grids' per-frame pacing of band reads and copies (review BEH-1 part b; design r2 3.1): the near
///     terrain's 2.0 ms, scaled as <c>TerrainLodRenderer12</c> scales it, stops only PROGRESSIVE levels' bands.
/// </summary>
public sealed class TerrainClipmapBandPacingTests
{
    private const long Band = 100_000;

    /// <summary>
    ///     A strip level's band is never stopped, not by the budget and not by the ring (its bytes were promised by
    ///     <c>Release</c> for this frame). Near miss: a strip level cut off by the budget (it would then be hidden at
    ///     its switch although the ring had room).
    /// </summary>
    [Fact]
    public void AStripBand_IsNeverStopped()
    {
        Assert.False(TerrainClipmapBandPacing.StopsBefore(false, Band, Band, budgetSpent: true, stripPending: true));
        Assert.False(TerrainClipmapBandPacing.StopsBefore(false, Band, 0, budgetSpent: true, stripPending: false));
    }

    /// <summary>
    ///     A progressive band stops the loop once the budget is spent, and before then only when the ring cannot take
    ///     it. Near misses: no time limit at all (the whole level read in one frame), or a progressive band copied past
    ///     the ring's reservable bytes.
    /// </summary>
    [Fact]
    public void AProgressiveBand_StopsWhenTheBudgetIsSpent_OrTheRingIsShort()
    {
        Assert.False(TerrainClipmapBandPacing.StopsBefore(true, Band, Band, budgetSpent: false, stripPending: false));
        Assert.True(TerrainClipmapBandPacing.StopsBefore(true, Band, Band, budgetSpent: true, stripPending: false));
        Assert.True(TerrainClipmapBandPacing.StopsBefore(true, Band, Band - 1, budgetSpent: false,
            stripPending: false));
    }

    /// <summary>
    ///     A progressive band in front of a released strip level (bands are served coarsest first) is copied even
    ///     past the budget, so the strip level behind it is completed this frame. Near miss: the budget applied to
    ///     the progressive band ahead of the strip, which leaves the strip's released bands uncopied.
    /// </summary>
    [Fact]
    public void AProgressiveBandAheadOfAReleasedStrip_IsCopiedPastTheBudget()
    {
        Assert.False(TerrainClipmapBandPacing.StopsBefore(true, Band, Band, budgetSpent: true, stripPending: true));
    }

    /// <summary>
    ///     The budget is 2.0 ms at 60 frames a second or faster, times the frame-time ratio past it, at most four times
    ///     (StreamingFrameBudgetScaler). Near misses: an unscaled 2.0 ms at 15 frames a second; an uncapped scale.
    /// </summary>
    [Fact]
    public void TheBudget_IsTheNearTerrainsTwoMillisecondsScaledByTheFrameTime()
    {
        Assert.Equal(2.0, TerrainClipmapBandPacing.ProgressiveMillisecondsPerFrame);
        Assert.Equal(2.0, TerrainClipmapBandPacing.BudgetMilliseconds(0.0));
        Assert.Equal(2.0, TerrainClipmapBandPacing.BudgetMilliseconds(1.0 / 120.0));
        Assert.Equal(4.0, TerrainClipmapBandPacing.BudgetMilliseconds(1.0 / 30.0), 9);
        Assert.Equal(8.0, TerrainClipmapBandPacing.BudgetMilliseconds(1.0 / 15.0), 9);
        Assert.Equal(8.0, TerrainClipmapBandPacing.BudgetMilliseconds(1.0));
    }
}
