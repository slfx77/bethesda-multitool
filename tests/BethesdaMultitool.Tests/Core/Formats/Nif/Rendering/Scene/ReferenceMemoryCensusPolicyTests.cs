using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

/// <summary>The memory census's envelope, coverage, start, cancel and budget rules (FO76-REFS-MOTION C.3).</summary>
public sealed class ReferenceMemoryCensusPolicyTests
{
    private const float Cell = 4096f;
    private const float CullPositionSlack = 512f;
    private const float Slack = 4 * Cell; // S at 16 cells and above
    private const float Reach = Slack - (2 * CullPositionSlack); // C = 15,360
    private const float Radius = 16 * Cell;

    /// <summary>A quarter of the radius, clamped to 1 to 4 cells; 61 cells must not give 62,464 units.</summary>
    [Theory]
    [InlineData(4f, 1f)]
    [InlineData(8f, 2f)]
    [InlineData(16f, 4f)]
    [InlineData(61f, 4f)]
    public void EnvelopeSlackIsAQuarterOfTheRadiusClampedToOneToFourCells(float radiusCells, float slackCells)
    {
        Assert.Equal(slackCells * Cell, ReferenceMemoryCensusPolicy12.EnvelopeSlack(radiusCells * Cell));
    }

    [Fact]
    public void CoverageReachIsTheSlackLessTwoPoseWindows()
    {
        Assert.Equal(15_360f, ReferenceMemoryCensusPolicy12.CoverageReach(Slack, CullPositionSlack));
    }

    /// <summary>
    ///     Chebyshev, reach C: (C, C) is covered and (C + 1, 0) is not. A reach of S would accept C + 1; a
    ///     Euclidean test would reject (C, C). These replace the four CanReuseSpatial asserts.
    /// </summary>
    [Fact]
    public void CoversUsesTheChebyshevReachAndTheRadius()
    {
        Assert.True(Covers(0, 0, Radius));
        Assert.True(Covers(Reach, Reach, Radius));
        Assert.True(Covers(-Reach, Reach, Radius));
        Assert.False(Covers(Reach + 1, 0, Radius));
        Assert.False(Covers(0, Reach + 1, Radius));
        Assert.True(Covers(0, 0, Radius - 1));
        Assert.False(Covers(0, 0, Radius + 1));
    }

    /// <summary>Covered beats a latched overflow; a latched overflow beats NoCensus; then the stated order.</summary>
    [Theory]
    [InlineData(true, false, false, true, true, CensusCoverage.Covered)]
    [InlineData(false, false, false, false, true, CensusCoverage.Overflowed)]
    [InlineData(true, false, false, false, true, CensusCoverage.Overflowed)]
    [InlineData(false, true, true, false, false, CensusCoverage.NoCensus)]
    [InlineData(true, true, true, false, false, CensusCoverage.Superseded)]
    [InlineData(true, true, false, true, false, CensusCoverage.Superseded)]
    [InlineData(true, false, true, false, false, CensusCoverage.RadiusGrew)]
    [InlineData(true, false, true, true, false, CensusCoverage.RadiusGrew)]
    [InlineData(true, false, false, false, false, CensusCoverage.Escaped)]
    internal void ClassifyFollowsTheStatedOrder(bool hasPublished, bool superseded, bool radiusGrew, bool covers,
        bool latched, CensusCoverage expected)
    {
        Assert.Equal(expected,
            ReferenceMemoryCensusPolicy12.Classify(hasPublished, superseded, radiusGrew, covers, latched));
    }

    /// <summary>
    ///     C.4: grown resolved bounds make a covering census unusable (BoundsGrew); a grown radius still reports
    ///     RadiusGrew first. Today's rule in the staged package (queue a refresh, stay usable) returns Covered.
    /// </summary>
    [Fact]
    public void ClassifyReportsBoundsGrowthAsAStandIn()
    {
        Assert.Equal(CensusCoverage.BoundsGrew,
            ReferenceMemoryCensusPolicy12.Classify(true, false, false, true, false, boundsGrew: true));
        Assert.Equal(CensusCoverage.RadiusGrew,
            ReferenceMemoryCensusPolicy12.Classify(true, false, true, true, false, boundsGrew: true));
        Assert.Equal(CensusCoverage.Escaped,
            ReferenceMemoryCensusPolicy12.Classify(true, false, false, false, false, boundsGrew: true));
        Assert.Equal(CensusCoverage.Covered,
            ReferenceMemoryCensusPolicy12.Classify(true, false, false, true, false, boundsGrew: false));
    }

    /// <summary>Growth is covered while offset + growth stays in reach; any growth fails with distance LOD.</summary>
    [Theory]
    [InlineData(7_680f, 7_680f, false, true)]
    [InlineData(7_681f, 7_680f, false, false)]
    [InlineData(0f, 0f, true, true)]
    [InlineData(0f, 1f, true, false)]
    [InlineData(15_360f, 0f, false, true)]
    public void BoundsGrowthCoveredUsesTheSpareMargin(float offset, float growth, bool distanceLod, bool expected)
    {
        Assert.Equal(expected,
            ReferenceMemoryCensusPolicy12.BoundsGrowthCovered(offset, Reach, growth, distanceLod));
    }

    /// <summary>Starts at half the reach, not at every 512-unit pose miss; never while gathering or latched.</summary>
    [Theory]
    [InlineData(false, false, CensusCoverage.Covered, 7_679f, false, false, false)]
    [InlineData(false, false, CensusCoverage.Covered, 7_680f, false, false, true)]
    [InlineData(false, false, CensusCoverage.Covered, 600f, false, false, false)]
    [InlineData(false, false, CensusCoverage.Escaped, 0f, false, false, true)]
    [InlineData(false, false, CensusCoverage.NoCensus, 0f, false, false, true)]
    [InlineData(false, false, CensusCoverage.Covered, 0f, true, false, true)]
    [InlineData(false, false, CensusCoverage.Covered, 0f, false, true, true)]
    [InlineData(true, false, CensusCoverage.Escaped, 0f, true, true, false)]
    [InlineData(false, true, CensusCoverage.Overflowed, 0f, true, true, false)]
    internal void ShouldStartAtHalfTheReachOrWithoutAUsableCensus(bool gathering, bool latched,
        CensusCoverage coverage, float offset, bool radiusChanged, bool refreshQueued, bool expected)
    {
        Assert.Equal(expected, ReferenceMemoryCensusPolicy12.ShouldStart(
            gathering, latched, coverage, offset, Reach, radiusChanged, refreshQueued));
    }

    [Theory]
    [InlineData(true, true, true, true, CensusCancelReason.World)]
    [InlineData(false, true, true, true, CensusCancelReason.Visibility)]
    [InlineData(false, false, true, true, CensusCancelReason.Radius)]
    [InlineData(false, false, false, true, CensusCancelReason.Escaped)]
    [InlineData(false, false, false, false, CensusCancelReason.None)]
    internal void InFlightCancelReasonPutsWorldBeforeVisibilityBeforeRadiusBeforeEscape(bool world,
        bool visibility, bool radius, bool escaped, CensusCancelReason expected)
    {
        Assert.Equal(expected,
            ReferenceMemoryCensusPolicy12.InFlightCancelReason(world, visibility, radius, escaped));
    }

    /// <summary>Four times the base on a stand-in until three escapes in a row; the base while covered.</summary>
    [Theory]
    [InlineData(false, 0, 2.0)]
    [InlineData(false, 5, 2.0)]
    [InlineData(true, 0, 8.0)]
    [InlineData(true, 1, 8.0)]
    [InlineData(true, 2, 8.0)]
    [InlineData(true, 3, 2.0)]
    [InlineData(true, 4, 2.0)]
    public void SliceBudgetIsFourTimesTheBaseOnAStandInUntilThreeEscapes(bool standIn, int escapeStreak,
        double expected)
    {
        Assert.Equal(expected, ReferenceMemoryCensusPolicy12.SliceBudgetMilliseconds(2.0, standIn, escapeStreak));
    }

    private static bool Covers(float cameraX, float cameraY, float cameraRadius) =>
        ReferenceMemoryCensusPolicy12.Covers(
            Vector2.Zero, Radius, Slack, new Vector2(cameraX, cameraY), cameraRadius, CullPositionSlack);
}
