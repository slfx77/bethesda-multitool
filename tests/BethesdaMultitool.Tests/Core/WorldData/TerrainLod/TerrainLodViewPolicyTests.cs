using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The world view's distant terrain decisions (FO76-TERRLOD 4.13, T7, T9; BMT's own wiring, Assumed), which the
///     Windows-only control calls at its frame, capture, gate and census hooks. Every expected value is worked out by hand
///     in the comments; the float32 values were checked to be exact or to round as stated.
/// </summary>
public sealed class TerrainLodViewPolicyTests
{
    /// <summary>
    ///     The live frame draws the lane only in a perspective frame with terrain shown, the near terrain present and the
    ///     lane loaded; dropping any one condition turns it off. Near miss: a gate without the projection term would draw
    ///     the lane in an orthographic frame (the second assert), which T9 and R2-M2 exclude.
    /// </summary>
    [Fact]
    public void LiveFrame_DrawsTheLaneOnlyInAPerspectiveFrameWithEverythingPresent()
    {
        Assert.True(TerrainLodViewPolicy.LiveFrameDrawsLane(false, true, true, true));
        Assert.False(TerrainLodViewPolicy.LiveFrameDrawsLane(true, true, true, true));
        Assert.False(TerrainLodViewPolicy.LiveFrameDrawsLane(false, false, true, true));
        Assert.False(TerrainLodViewPolicy.LiveFrameDrawsLane(false, true, false, true));
        Assert.False(TerrainLodViewPolicy.LiveFrameDrawsLane(false, true, true, false));
    }

    /// <summary>
    ///     The capture draws the lane only when the last live frame drew it (its drawn set and reach are then current);
    ///     a lane that is merely loaded is not enough. Near miss: the design's gate without the live-frame term
    ///     (showTerrain, terrain, loaded) would draw a stale drawn set after a projection-mode frame (the second assert).
    /// </summary>
    [Fact]
    public void Capture_DrawsTheLaneOnlyWhenTheLastLiveFrameDrewIt()
    {
        Assert.True(TerrainLodViewPolicy.CaptureDrawsLane(true, true, true, true));
        Assert.False(TerrainLodViewPolicy.CaptureDrawsLane(true, true, true, false));
        Assert.False(TerrainLodViewPolicy.CaptureDrawsLane(false, true, true, true));
        Assert.False(TerrainLodViewPolicy.CaptureDrawsLane(true, false, true, true));
        Assert.False(TerrainLodViewPolicy.CaptureDrawsLane(true, true, false, true));
    }

    /// <summary>
    ///     With no reach (or a reach inside 2R) the far plane is the control's own value bit for bit, so a Fallout 76 frame
    ///     whose lane draws nothing yet sees no change. R = 128,000 (16 cells after three 1.25x steps, 65,536 x 1.953125),
    ///     z = -3,333.3333f (float32 3,333.33325195...), cell 4,096: 2R = 256,000; + |z| rounds to 259,333.328125 in
    ///     float32; + 8,192 = 267,525.328125, which rounds to 267,525.3125 (0x4882A0AA). Near misses: the sum taken in
    ///     another order, 256,000 + (3,333.33325 + 8,192), gives 267,525.34375; z without the absolute value gives
    ///     260,858.67; a reach of 100,000 (inside 2R = 131,072 at R = 65,536) used in place of 2R gives 109,192, not
    ///     140,264.
    /// </summary>
    [Fact]
    public void FarPlane_WithoutAFartherReach_IsTheControlsOwnValueBitForBit()
    {
        Assert.Equal(267_525.3125f, TerrainLodViewPolicy.PerspectiveFarPlane(128_000f, -3_333.3333f, 4_096f, 0f));
        Assert.Equal(140_264f, TerrainLodViewPolicy.PerspectiveFarPlane(65_536f, 1_000f, 4_096f, 100_000f));
    }

    /// <summary>
    ///     A reach past 2R replaces 2R (T7): R = 65,536 (2R = 131,072), reach 304,994 (the measured reach at camera cell
    ///     (0, 0), R16, FO76-TERRLOD 3.1), z = 1,000, cell 4,096: 304,994 + 1,000 + 8,192 = 314,186, exact in float32.
    ///     Near misses: the reach ignored gives 140,264; the reach added to 2R gives 445,258.
    /// </summary>
    [Fact]
    public void FarPlane_TakesTheReachWhenItIsFarther()
    {
        Assert.Equal(314_186f, TerrainLodViewPolicy.PerspectiveFarPlane(65_536f, 1_000f, 4_096f, 304_994f));
    }

    /// <summary>
    ///     The gate and the census read the lane's stats only while terrain is shown and the last live frame drew the lane.
    ///     A lane left with 3 pending patches by its last perspective frame, then a projection-mode frame: the gate gets
    ///     null and quiesces (the near layers are quiet); while the lane draws, the same stats hold the gate. Near miss:
    ///     gating on showTerrain alone (the design's wording, S1's open point) passes the stale counters and the capture
    ///     waits on patches nothing uploads (the third assert would be false).
    /// </summary>
    [Fact]
    public void GateStats_AreTheLaneStatsOnlyWhileTheLastLiveFrameDrewTheLane()
    {
        var stale = new WorldRenderStats { TerrainLodPatchesPending = 3 };

        Assert.Same(stale, TerrainLodViewPolicy.GateStats(true, true, stale));
        Assert.Null(TerrainLodViewPolicy.GateStats(true, false, stale));
        Assert.True(StreamingQuiescence.IsQuiesced(new WorldRenderStats(), new WorldRenderStats(), true,
            TerrainLodViewPolicy.GateStats(true, false, stale)));
        Assert.Null(TerrainLodViewPolicy.GateStats(false, true, stale));
        Assert.Null(TerrainLodViewPolicy.GateStats(true, true, null));
        Assert.False(StreamingQuiescence.IsQuiesced(new WorldRenderStats(), new WorldRenderStats(), true,
            TerrainLodViewPolicy.GateStats(true, true, stale)));
    }
}
