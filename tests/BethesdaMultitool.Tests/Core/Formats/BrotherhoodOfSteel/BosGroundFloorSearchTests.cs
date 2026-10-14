using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The engine's radius floor search (<see cref="BosGroundFloorSearch" />, SLUS_205.39 0x001A98A0) on synthetic worlds
///     (<see cref="BosGroundBandFixture" />), each rule against the near miss the walk verifier scored on the same points:
///     the sample's corner against its centre, the flagged samples against the point query that stands on them, the
///     patch-maximum early-out against a full scan, and the 63-record gather against an unlimited one.
/// </summary>
public sealed class BosGroundFloorSearchTests
{
    private const float Radius = BosGroundFloorSearch.PlayerRadius;

    /// <summary>
    ///     ⚑ A sample counts when its CORNER lies strictly within r of the column: from x 17.5 the band's first corner (x 40)
    ///     is 22.5 away, within 22.68, so the floor is the band's 11; from x 17 it is 23 away and the floor is 0.
    ///     ⛔ Near miss: measured to the sample's centre (x 42) the band is 24.5 away from x 17.5, outside the radius, so that
    ///     reading would answer 0 there (the verifier: 2,020 of 2,160 retail points against the corner's 2,160).
    /// </summary>
    [Fact]
    public void Floor_CountsASampleByItsCorner_NotItsCentre()
    {
        var world = BosGroundBandFixture.Band(11);

        Assert.Equal(11, BosGroundFloorSearch.Floor(world, 17.5f, 0, Radius));
        Assert.Equal(0, BosGroundFloorSearch.Floor(world, 17f, 0, Radius));

        // ⛔ The centre reading's distance at 17.5, computed here from the fixture's layout.
        Assert.True(BosGroundBandFixture.BandX + 2 - 17.5f > Radius);
        Assert.True(BosGroundBandFixture.BandX - 17.5f < Radius);
    }

    /// <summary>
    ///     ⚑ Obstruction (bit 0) and skip (bit 1) samples are never a floor: on a bit-0 band at 30 and a bit-1 band at 40 the
    ///     floor at x 42 is the walkable 0 behind the band, and at x 80, with no walkable corner within the radius, there is
    ///     none (the engine's -1,000,000). ⛔ Control: the point query (0x001A92A8) stands on the flagged sample, 30 and 40.
    /// </summary>
    [Fact]
    public void Floor_SkipsObstructionAndSkipSamples_WhichThePointQueryStandsOn()
    {
        var obstruction = BosGroundBandFixture.Band(30, BosGroundQuery.ObstructionBit);
        var skip = BosGroundBandFixture.Band(40, BosGroundQuery.FloorSearchSkipBit);

        Assert.Equal(0, BosGroundFloorSearch.Floor(obstruction, 42, 0, Radius));
        Assert.Null(BosGroundFloorSearch.Floor(obstruction, 80, 0, Radius));
        Assert.Equal(0, BosGroundFloorSearch.Floor(skip, 42, 0, Radius));
        Assert.Null(BosGroundFloorSearch.Floor(skip, 80, 0, Radius));

        // ⛔ The point query on the same samples.
        Assert.Equal(30, BosGroundQuery.Highest(obstruction, 42, 0));
        Assert.Equal(40, BosGroundQuery.Highest(skip, 80, 0));
    }

    /// <summary>
    ///     ⚑ The stored patch maximum (<c>+0x12</c>) gates the scan as the engine's does: record 0's patch holds 5 then 9 but
    ///     stores 5, so its scan leaves at the 5; record 1 (one sample, 8) stores 3, which cannot beat the 5, so it is not
    ///     scanned at all: the floor is 5. ⛔ Control: the same samples with truthful maxima (9 and 8) answer 9, which a full
    ///     scan would answer here too (CRB_1A record 169 on retail: the engine's -2,000 against a full scan's -1,880).
    /// </summary>
    [Fact]
    public void Floor_KeepsThePatchMaximumEarlyOut()
    {
        Assert.Equal(5, BosGroundFloorSearch.Floor(BosGroundBandFixture.EarlyOut(5, 3), 2, 0, Radius));
        Assert.Equal(9, BosGroundFloorSearch.Floor(BosGroundBandFixture.EarlyOut(9, 8), 2, 0, Radius));
    }

    /// <summary>
    ///     ⚑ The gather keeps at most 63 records (its cap of 64 minus one): of 64 stacked records with bases 0 to 63 the
    ///     search sees bases 0 to 62, so the floor is 62. ⛔ Without the limit the 64th record's 63 would win.
    /// </summary>
    [Fact]
    public void Floor_GathersAtMostSixtyThreeRecords()
    {
        var world = BosGroundBandFixture.Stack();

        var gathered = BosGroundFloorSearch.Gather(world, 1 - Radius, 1 - Radius, 1 + Radius, 1 + Radius,
            BosGroundFloorSearch.RecordLimit);

        Assert.Equal(62, BosGroundFloorSearch.Floor(world, 1, 1, Radius));
        Assert.Equal(63, gathered.Count);
        Assert.Equal(Enumerable.Range(0, 63), gathered.Select(static record => record.Index));
        Assert.Equal(64, world.Ground.Records.Count);
    }

    /// <summary>
    ///     On the S7 ground fixture (<see cref="BosLevelSceneGroundFixture" />) at (106, 41) the floor is record 1's 25, a
    ///     corner within the radius of a record whose rectangle does not hold the point, while the point query answers
    ///     record 0's 13 there; the disabled record 4 (flag bit 1, base 500) is never gathered, so nothing answers 520.
    /// </summary>
    [Fact]
    public void Floor_ReachesNeighbouringRecords_AndNeverGathersADisabledOne()
    {
        var world = BosLevelSceneGroundFixture.ParsedWorld();

        Assert.Equal(25, BosGroundFloorSearch.Floor(world, 106, 41, Radius));
        Assert.Equal(13, BosGroundQuery.Highest(world, 106, 41));
        Assert.DoesNotContain(BosGroundFloorSearch.Gather(world, 100, 40, 112, 48, BosGroundFloorSearch.RecordLimit),
            static record => record.Index == 4);
    }

    /// <summary>
    ///     No ground outside the grid or for a coordinate that is not finite; the radius must be finite, positive and at
    ///     most 256; the player's radius is the float the engine forms, bits 0x41B570A4.
    /// </summary>
    [Fact]
    public void Floor_RefusesWhatItCannotSearch()
    {
        var world = BosGroundBandFixture.Band(11);

        Assert.Null(BosGroundFloorSearch.Floor(world, 5_000, 0, Radius));
        Assert.Null(BosGroundFloorSearch.Floor(world, float.NaN, 0, Radius));
        Assert.Null(BosGroundFloorSearch.Floor(world, 0, float.PositiveInfinity, Radius));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosGroundFloorSearch.Floor(world, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosGroundFloorSearch.Floor(world, 0, 0, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosGroundFloorSearch.Floor(world, 0, 0, 257));
        Assert.Equal(0x41B570A4, BitConverter.SingleToInt32Bits(BosGroundFloorSearch.PlayerRadius));
    }
}
