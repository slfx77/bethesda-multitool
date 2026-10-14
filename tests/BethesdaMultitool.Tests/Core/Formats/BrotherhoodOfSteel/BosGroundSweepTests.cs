using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The engine's swept-circle wall test (<see cref="BosGroundSweep" />, SLUS_205.39 0x001A9F38) on the walk verifier's
///     synthetic bands (<see cref="BosGroundBandFixture" />: a band from x 40), swept from the origin by +60. The expected
///     contacts are the shipped code's own, run through the verifier's R5900 interpreter (its out/sweep_synth.txt): 24,
///     17.32 and 16 for radii 16, 22.68 and 24, the normal (-1, 0).
/// </summary>
public sealed class BosGroundSweepTests
{
    private static readonly Vector3 Move = new(60, 0, 0);

    /// <summary>
    ///     ⚑ A rise of 12 stops the circle at exactly 40 - r (24, 17.32, 16 for r = 16, 22.68, 24), at the band's corner on
    ///     the path (column 10, row 0), the normal pointing back along the path; 13 the same. ⛔ Control: a rise of 11 lets the
    ///     whole move through, so the limit is 12 (a sample at least 12 above the floor under the feet blocks).
    /// </summary>
    [Theory]
    [InlineData(16f, 24f)]
    [InlineData(BosGroundFloorSearch.PlayerRadius, 17.32f)]
    [InlineData(24f, 16f)]
    public void Sweep_ARiseOfTwelveStopsTheCircle_AnElevenPasses(float radius, float moved)
    {
        foreach (var rise in new[] { 12, 13 })
        {
            var contact = BosGroundSweep.Sweep(BosGroundBandFixture.Band(rise), radius, Vector3.Zero, Move);

            Assert.NotNull(contact);
            Assert.Equal(moved, 60 * contact.Value.Fraction, 1e-3f);
            Assert.Equal(-1f, contact.Value.Normal.X, 1e-6f);
            Assert.Equal(0f, contact.Value.Normal.Y, 1e-6f);
            Assert.Equal(0, contact.Value.Record);
            Assert.Equal(BosGroundBandFixture.BandColumn, contact.Value.Column);
            Assert.Equal(0, contact.Value.Row);
        }

        // ⛔ The rise one below the limit.
        Assert.Null(BosGroundSweep.Sweep(BosGroundBandFixture.Band(11), radius, Vector3.Zero, Move));
    }

    /// <summary>
    ///     ⚑ The rise is measured from the start's floor, not from zero: with the whole world raised 50 and the circle starting
    ///     at z 50, a rise of 11 still passes and 12 still stops at 17.32.
    /// </summary>
    [Fact]
    public void Sweep_MeasuresTheRiseFromTheStart()
    {
        var start = new Vector3(0, 0, 50);

        Assert.Null(BosGroundSweep.Sweep(BosGroundBandFixture.Band(11, 0, 50), BosGroundFloorSearch.PlayerRadius, start,
            Move));
        var contact = BosGroundSweep.Sweep(BosGroundBandFixture.Band(12, 0, 50), BosGroundFloorSearch.PlayerRadius,
            start, Move);
        Assert.NotNull(contact);
        Assert.Equal(17.32f, 60 * contact.Value.Fraction, 1e-3f);
    }

    /// <summary>
    ///     ⚑ An obstruction (bit 0) is a wall at any height, a band at 0 included; a skip sample (bit 1) is not, and neither is
    ///     a drop of 20 (every drop is a fall). Sweeping with no mask lets the obstruction band through: the mask is what
    ///     makes it a wall.
    /// </summary>
    [Fact]
    public void Sweep_AnObstructionIsAWallAtAnyHeight_ASkipSampleAndADropAreNot()
    {
        var obstruction = BosGroundBandFixture.Band(0, BosGroundQuery.ObstructionBit);

        var wall = BosGroundSweep.Sweep(obstruction, BosGroundFloorSearch.PlayerRadius, Vector3.Zero, Move);

        Assert.NotNull(wall);
        Assert.Equal(17.32f, 60 * wall.Value.Fraction, 1e-3f);
        Assert.Null(BosGroundSweep.Sweep(BosGroundBandFixture.Band(0, BosGroundQuery.FloorSearchSkipBit),
            BosGroundFloorSearch.PlayerRadius, Vector3.Zero, Move));
        Assert.Null(BosGroundSweep.Sweep(BosGroundBandFixture.Band(-20), BosGroundFloorSearch.PlayerRadius,
            Vector3.Zero, Move));
        Assert.Null(BosGroundSweep.Sweep(obstruction, BosGroundFloorSearch.PlayerRadius, Vector3.Zero, Move, 0));
    }

    /// <summary>
    ///     A move that does not reach the band is whole (from x 0 by +17 the circle's edge stops 0.32 short of the corner);
    ///     a zero move and a start that is not finite sweep nothing.
    /// </summary>
    [Fact]
    public void Sweep_AllowsWhatReachesNoCorner()
    {
        var world = BosGroundBandFixture.Band(12);

        Assert.Null(BosGroundSweep.Sweep(world, BosGroundFloorSearch.PlayerRadius, Vector3.Zero, new Vector3(17, 0, 0)));
        Assert.NotNull(BosGroundSweep.Sweep(world, BosGroundFloorSearch.PlayerRadius, Vector3.Zero,
            new Vector3(18, 0, 0)));
        Assert.Null(BosGroundSweep.Sweep(world, BosGroundFloorSearch.PlayerRadius, Vector3.Zero, Vector3.Zero));
        Assert.Null(BosGroundSweep.Sweep(world, BosGroundFloorSearch.PlayerRadius, new Vector3(float.NaN, 0, 0), Move));
    }
}
