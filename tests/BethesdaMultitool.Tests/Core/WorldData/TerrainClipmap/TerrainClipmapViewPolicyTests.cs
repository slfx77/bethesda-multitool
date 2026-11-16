using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The world view's decisions about the terrain grids (design r2 4.1, 7.1; addendum A1, B8, B9; part B, C4), which
///     the Windows-only control calls at its frame, capture, gate and census hooks. Every expected value is worked out
///     by hand in the comments; the float32 values were checked to be exact or to round as stated (the far-plane cases
///     are the lane's, whose formula moved unchanged). The gate cases call
///     <see cref="StreamingQuiescence.IsQuiesced" /> with the clipmap's stats in its fourth argument and read
///     <c>TerrainClipmapLevelsPending</c>: they rely on the integrator hunks I17 and I19 (the renamed term and its
///     gate).
/// </summary>
public sealed class TerrainClipmapViewPolicyTests
{
    // A wider set whole for as many live frames in a row as the policy asks (fix pass BEH-6).
    private const int Settled = TerrainClipmapViewPolicy.WiderSetSettleFrames;

    /// <summary>
    ///     The live frame draws the grids only in a perspective frame with terrain shown and the grids loaded; dropping
    ///     any one condition turns it off and the near terrain draws. Near miss: a gate without the projection term
    ///     (the second assert), which design D11 excludes.
    /// </summary>
    [Fact]
    public void LiveFrame_DrawsTheGridsOnlyInAPerspectiveFrameWithThemLoaded()
    {
        Assert.True(TerrainClipmapViewPolicy.LiveFrameDrawsClipmap(false, true, true));
        Assert.False(TerrainClipmapViewPolicy.LiveFrameDrawsClipmap(true, true, true));
        Assert.False(TerrainClipmapViewPolicy.LiveFrameDrawsClipmap(false, false, true));
        Assert.False(TerrainClipmapViewPolicy.LiveFrameDrawsClipmap(false, true, false));
    }

    /// <summary>
    ///     Part B, C4: a failed bootstrap means the grids are not loaded, so neither the live frame nor the capture
    ///     draws them and the near ground draws. Near miss: "loaded" from the world alone (the grids drawn over a floor
    ///     that failed to be created).
    /// </summary>
    [Fact]
    public void FailedBootstrap_IsNotLoaded_SoTheNearGroundDraws()
    {
        var loaded = TerrainClipmapViewPolicy.ClipmapLoaded(worldLoaded: true, bootstrapFailed: true);

        Assert.False(loaded);
        Assert.False(TerrainClipmapViewPolicy.LiveFrameDrawsClipmap(false, true, loaded));
        Assert.False(TerrainClipmapViewPolicy.CaptureDrawsClipmap(true, loaded, true));
        Assert.True(TerrainClipmapViewPolicy.ClipmapLoaded(worldLoaded: true, bootstrapFailed: false));
        Assert.False(TerrainClipmapViewPolicy.ClipmapLoaded(worldLoaded: false, bootstrapFailed: false));
    }

    /// <summary>
    ///     The capture draws the grids only when the last live frame drew them (their textures are then the live
    ///     frames' and the gate waits for the capture camera's levels). Near miss: loaded alone (a projection-mode
    ///     frame before the capture leaves textures the gate does not wait for; the second assert).
    /// </summary>
    [Fact]
    public void Capture_DrawsTheGridsOnlyWhenTheLastLiveFrameDrewThem()
    {
        Assert.True(TerrainClipmapViewPolicy.CaptureDrawsClipmap(true, true, true));
        Assert.False(TerrainClipmapViewPolicy.CaptureDrawsClipmap(true, true, false));
        Assert.False(TerrainClipmapViewPolicy.CaptureDrawsClipmap(false, true, true));
        Assert.False(TerrainClipmapViewPolicy.CaptureDrawsClipmap(true, false, true));
    }

    /// <summary>
    ///     Addendum A1 and B9.2: in a frame where the grids drew, the near renderer did not run and its stats are
    ///     stale: <c>TerrainDemandIncomplete</c> true and 3 cells pending, as the world load left them. NearGateStats
    ///     passes null there and the gate quiesces on the grids' clean stats. Near miss: the near stats passed through
    ///     (the gate then never quiesces, the last assert). With the grids not drawn the near stats pass as today.
    /// </summary>
    [Fact]
    public void NearGateStats_AreNullWhileTheGridsDraw()
    {
        var stale = new WorldRenderStats
        {
            TerrainDemandIncomplete = true,
            TerrainCellsPending = 3
        };
        var clean = new WorldRenderStats();

        Assert.Null(TerrainClipmapViewPolicy.NearGateStats(true, true, stale));
        Assert.Same(stale, TerrainClipmapViewPolicy.NearGateStats(true, false, stale));
        Assert.Null(TerrainClipmapViewPolicy.NearGateStats(false, false, stale));
        Assert.True(StreamingQuiescence.IsQuiesced(new WorldRenderStats(),
            TerrainClipmapViewPolicy.NearGateStats(true, true, stale), true,
            TerrainClipmapViewPolicy.GateStats(true, true, clean)));
        Assert.False(StreamingQuiescence.IsQuiesced(new WorldRenderStats(), stale, true,
            TerrainClipmapViewPolicy.GateStats(true, true, clean)));
    }

    /// <summary>
    ///     The gate reads the grids' stats only while terrain is shown and the last live frame drew them: 3 levels
    ///     pending hold it then; after a projection-mode frame the stats are null and the gate quiesces. Near miss:
    ///     gating on showTerrain alone (the third assert would be false: a capture waiting on levels nothing refills).
    /// </summary>
    [Fact]
    public void GateStats_AreTheGridsStatsOnlyWhileTheLastLiveFrameDrewThem()
    {
        var pending = new WorldRenderStats { TerrainClipmapLevelsPending = 3 };

        Assert.Same(pending, TerrainClipmapViewPolicy.GateStats(true, true, pending));
        Assert.Null(TerrainClipmapViewPolicy.GateStats(true, false, pending));
        Assert.True(StreamingQuiescence.IsQuiesced(new WorldRenderStats(), new WorldRenderStats(), true,
            TerrainClipmapViewPolicy.GateStats(true, false, pending)));
        Assert.Null(TerrainClipmapViewPolicy.GateStats(false, true, pending));
        Assert.Null(TerrainClipmapViewPolicy.GateStats(true, true, null));
        Assert.False(StreamingQuiescence.IsQuiesced(new WorldRenderStats(), null, true,
            TerrainClipmapViewPolicy.GateStats(true, true, pending)));
    }

    /// <summary>
    ///     With no reach (or one inside 2R) the far plane is the control's own value bit for bit (the lane's case,
    ///     moved): R = 128,000, z = -3,333.3333f, cell 4,096: 2R = 256,000; + |z| rounds to 259,333.328125; + 8,192 =
    ///     267,525.328125, which rounds to 267,525.3125. Near misses: another summing order gives 267,525.34375; z
    ///     without the absolute value 260,858.67; a reach of 100,000 in place of 2R = 131,072 gives 109,192, not
    ///     140,264.
    /// </summary>
    [Fact]
    public void FarPlane_WithoutAFartherReach_IsTheControlsOwnValueBitForBit()
    {
        Assert.Equal(267_525.3125f, TerrainClipmapViewPolicy.PerspectiveFarPlane(128_000f, -3_333.3333f, 4_096f, 0f));
        Assert.Equal(140_264f, TerrainClipmapViewPolicy.PerspectiveFarPlane(65_536f, 1_000f, 4_096f, 100_000f));
    }

    /// <summary>
    ///     Design 9.2: the far plane at the center of cell (0, 0), z 128, R 16 cells is 379,058 within 1 unit: the
    ///     reach is the farthest DRAWN patch corner, 370,738.9 (level 4's column and row 63 excluded), + 128 + 8,192 =
    ///     379,058.9. Near misses: the reach with column and row 63 (about 382,324, far 390,644); 2R ignoring the
    ///     reach (139,392).
    /// </summary>
    [Fact]
    public void FarPlane_AtCellZero_TakesTheDrawnReach()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);

        var far = TerrainClipmapViewPolicy.PerspectiveFarPlane(65_536f, 128f, 4_096f, (float)frame.Reach);

        Assert.Equal(379_058.0, far, 1.0);
    }

    /// <summary>
    ///     Part C, R3: while a wider set is the drawn one, a frame draws it only when it is whole. A hidden level 0
    ///     (bit 0: the level under the camera, refilled progressively at 32 and 64 cells) or a hidden level 4 (bit 4)
    ///     gives the game-width set, as does a wider set that has never drawn (its first fill). Near miss: drawing the
    ///     wider set with a hidden level 0 (the coarsest level would then draw the ground under the camera; the second
    ///     assert).
    /// </summary>
    [Fact]
    public void WiderSet_WithAHiddenLevelOrNeverDrawn_GivesTheGameWidthSet()
    {
        Assert.True(TerrainClipmapViewPolicy.DrawsWiderSet(8_192, true, 0, Settled));
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(8_192, true, 1, Settled));
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(8_192, true, 1 << 4, Settled));
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(16_384, true, 0b10001, Settled));
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(8_192, false, 0, Settled));
    }

    /// <summary>
    ///     Part C, R3: a whole wider set that is the plan's drawn set is drawn, at every width above the game's. Near
    ///     miss: the game-width set drawn although the wider set is whole (the first three asserts). With the game's
    ///     width drawn (a wider set only filling as the candidate, or none) the game-width set is drawn whatever the
    ///     other set's state (the last two asserts; near miss: a candidate drawn before the plan switches to it).
    /// </summary>
    [Fact]
    public void WholeWiderSet_IsDrawn_OnlyWhileItIsThePlansDrawnSet()
    {
        Assert.True(TerrainClipmapViewPolicy.DrawsWiderSet(2_048, true, 0, Settled));
        Assert.True(TerrainClipmapViewPolicy.DrawsWiderSet(4_096, true, 0, Settled));
        Assert.True(TerrainClipmapViewPolicy.DrawsWiderSet(16_384, true, 0, Settled));
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(TerrainClipmapFrame.GameLevel0Width, true, 0, Settled));
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(TerrainClipmapFrame.GameLevel0Width, false, 0, Settled));
    }

    /// <summary>
    ///     Fix pass BEH-6: a wider set is drawn only once it has been whole for WiderSetSettleFrames live frames in a
    ///     row, the generations the staging ring holds (GpuTerrainStagingRing12.GenerationsHeld): in its first whole
    ///     frame, and up to the frame before, the game-width set is drawn; from that frame on the wider set. Near
    ///     miss: a wider set drawn in the first frame it is whole (at 32 and 64 cells, one frame per generation while
    ///     the camera moves: the ground blinks).
    /// </summary>
    [Fact]
    public void WholeWiderSet_IsDrawnOnlyAfterItsSettleFrames()
    {
        Assert.Equal(GpuTerrainStagingRing12.GenerationsHeld, TerrainClipmapViewPolicy.WiderSetSettleFrames);
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(16_384, true, 0, 1));
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(16_384, true, 0, Settled - 1));
        Assert.True(TerrainClipmapViewPolicy.DrawsWiderSet(16_384, true, 0, Settled));
        Assert.True(TerrainClipmapViewPolicy.DrawsWiderSet(16_384, true, 0, Settled + 1));
        Assert.False(TerrainClipmapViewPolicy.DrawsWiderSet(16_384, true, 1, Settled + 1));
    }
}
