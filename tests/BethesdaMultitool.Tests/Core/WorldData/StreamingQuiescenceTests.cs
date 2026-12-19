using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Locks the shared streaming-quiescence predicate (<see cref="StreamingQuiescence" />) that all
///     capture/export gates delegate to: which counters gate loose vs strict mode, which are
///     deliberately ignored (permanently-missing assets must never deadlock a gate), and the null =
///     layer-not-rendered convention.
/// </summary>
public sealed class StreamingQuiescenceTests
{
    private static WorldRenderStats Quiet()
    {
        return new WorldRenderStats();
    }

    [Fact]
    public void AbandonedPass_SurvivesTheSnapshotAndClearsOnReset()
    {
        var stats = new WorldRenderStats { ReferencePassAbandoned = true };

        Assert.True(stats.Snapshot().ReferencePassAbandoned);
        stats.Reset();
        Assert.False(stats.ReferencePassAbandoned);
    }

    [Fact]
    public void QuietStats_AreQuiescedInBothModes()
    {
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), false));
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), true));
    }

    [Theory]
    [InlineData("batchBuild")]
    [InlineData("cullRefresh")]
    [InlineData("uploads")]
    [InlineData("materializationFailures")]
    [InlineData("materializationPending")]
    [InlineData("queuedDecodes")]
    [InlineData("activeDecodes")]
    [InlineData("pendingResolves")]
    [InlineData("pendingUploads")]
    [InlineData("textureLevels")]
    [InlineData("passAbandoned")]
    public void AnyActiveReferenceWork_BreaksBothModes(string counter)
    {
        var r = Quiet();
        switch (counter)
        {
            case "batchBuild": r.ReferenceBatchBuildInProgress = true; break;
            case "cullRefresh": r.ReferenceCullRefreshPending = true; break;
            case "uploads": r.ReferenceGpuUploads = 1; break;
            case "materializationFailures": r.ReferenceMeshMaterializationFailures = 1; break;
            case "materializationPending": r.ReferenceMeshMaterializationRetriesPending = 1; break;
            case "queuedDecodes": r.ReferenceQueuedDecodes = 1; break;
            case "activeDecodes": r.ReferenceActiveDecodes = 1; break;
            case "pendingResolves": r.ReferenceTexturePendingResolves = 1; break;
            case "pendingUploads": r.ReferenceTexturePendingUploads = 1; break;
            case "textureLevels": r.ReferenceTextureLevelsPending = true; break;
            // A pass that drew no reference (its ring slot full, or a batch build lost to eviction) shows nothing.
            case "passAbandoned": r.ReferencePassAbandoned = true; break;
        }

        Assert.False(StreamingQuiescence.IsQuiesced(r, null, false));
        Assert.False(StreamingQuiescence.IsQuiesced(r, null, true));
    }

    [Fact]
    public void TexturePending_BreaksOnlyStrictMode()
    {
        // The texture-withheld window (resolved texture's async copy-queue upload hasn't flipped
        // TexturesReady): exports must wait it out, live convergence loops must NOT (it never
        // reaches zero in regions with permanently-missing textures).
        var r = Quiet();
        r.ReferenceTexturePending = 3;
        Assert.True(StreamingQuiescence.IsQuiesced(r, null, false));
        Assert.False(StreamingQuiescence.IsQuiesced(r, null, true));
    }

    [Fact]
    public void MeshMissing_NeverGates()
    {
        // 10-28k permanently-unresolvable meshes at dense spots — any gate on this deadlocks.
        var r = Quiet();
        r.ReferenceMeshMissing = 28_000;
        Assert.True(StreamingQuiescence.IsQuiesced(r, null, false));
        Assert.True(StreamingQuiescence.IsQuiesced(r, null, true));
    }

    [Fact]
    public void TerrainUploads_GateWhenProvided_SkippedWhenNull()
    {
        var t = Quiet();
        t.NewUploads = 2;
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), t, false));
        // Null = the layer wasn't rendered this frame (stale stats) — imposes no requirement.
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), null, false));
    }

    [Fact]
    public void NullReferences_ImposeNoRequirement()
    {
        // Layer-not-rendered convention: a terrain-only export must be able to settle.
        var t = Quiet();
        Assert.True(StreamingQuiescence.IsQuiesced(null, t, true));
        Assert.True(StreamingQuiescence.IsQuiesced(null, null, true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TerrainDemand_WithoutUploads_BlocksUntilResolvedOrLayerDisabled(bool strict)
    {
        var terrain = Quiet();
        terrain.TerrainCellsPending = 3;
        Assert.False(StreamingQuiescence.IsQuiesced(null, terrain, strict));
        Assert.True(StreamingQuiescence.IsQuiesced(null, null, strict));

        terrain.TerrainCellsPending = 0;
        terrain.TerrainDemandIncomplete = true;
        Assert.False(StreamingQuiescence.IsQuiesced(null, terrain, strict));

        terrain.TerrainDemandIncomplete = false;
        Assert.True(StreamingQuiescence.IsQuiesced(null, terrain, strict));
    }

    [Fact]
    public void TerrainClipmapPendingLevels_BreakBothModes_DisabledGridsImposeNothing()
    {
        // The Fallout 76 ground grids: a level not yet switched to the camera's targets keeps a capture
        // waiting, exactly as a near terrain upload does, in loose and strict mode alike.
        var grids = Quiet();
        grids.TerrainClipmapLevelsPending = 1;
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), false, grids));
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), true, grids));
        Assert.False(StreamingQuiescence.IsQuiesced(null, null, true, terrainClipmap: grids));

        // Near miss: null = the grids did not draw this frame (every other game, a projection mode,
        // terrain hidden); their retained stats are stale and impose nothing, as before.
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), false, null));
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), true, terrainClipmap: null));

        // A pending grid level is not near-terrain demand.
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), grids, true));
    }

    [Fact]
    public void TerrainClipmapUploads_BreakBothModes_QuietGridsQuiesce()
    {
        var grids = Quiet();
        grids.NewUploads = 2;
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), false, grids));
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), true, grids));

        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), false, Quiet()));
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), true, Quiet()));
    }

    [Fact]
    public void TerrainClipmapTruncatedDraws_BreakBothModes_NearSlotKeepsItsRule()
    {
        // A grids frame that skipped patches (a full instance list) is missing ground on screen: the
        // gate must not settle on it (near miss: the grids' truncation ignored).
        var grids = Quiet();
        grids.TerrainDrawsTruncated = 1;
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), false, grids));
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), Quiet(), true, grids));

        // The near terrain slot keeps today's rule (its truncation is a census term, not a gate term).
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), grids, true));
    }

    /// <summary>
    ///     Addendum A1: a frame that draws the grids never runs the near renderer, whose stats keep
    ///     TerrainDemandIncomplete from the world load and its last pending cells. Through NearGateStats
    ///     they are null and the clean grids settle the gate. Near miss: the near stats passed through
    ///     (every Fallout 76 capture held for ever).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StaleNearStats_WithTheGridsDrawn_DoNotHoldTheGate(bool strict)
    {
        var stale = Quiet();
        stale.TerrainDemandIncomplete = true;
        stale.TerrainCellsPending = 3;
        var near = TerrainClipmapViewPolicy.NearGateStats(true, true, stale);
        var grids = TerrainClipmapViewPolicy.GateStats(true, true, Quiet());

        Assert.Null(near);
        Assert.NotNull(grids);
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), near, strict, grids));
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), stale, strict, grids));
    }

    /// <summary>
    ///     Addendum B9.3: with the near stats null, each pending term of the grids holds the gate in
    ///     both modes. Near miss: the lane's three terms only (uploads, pending, truncated), which lets
    ///     a capture settle on a world still loading or on grids whose land textures are still uploading.
    /// </summary>
    [Theory]
    [InlineData("levels")]
    [InlineData("demand")]
    [InlineData("activeResolves")]
    [InlineData("pendingResolves")]
    [InlineData("pendingUploads")]
    public void AnyPendingGridWork_HoldsTheGate_WithTheNearStatsNull(string term)
    {
        var grids = Quiet();
        switch (term)
        {
            case "levels": grids.TerrainClipmapLevelsPending = 1; break;
            case "demand": grids.TerrainDemandIncomplete = true; break;
            case "activeResolves": grids.TextureActiveResolves = 1; break;
            case "pendingResolves": grids.TexturePendingResolves = 1; break;
            case "pendingUploads": grids.TexturePendingUploads = 1; break;
        }

        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), null, false, grids));
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), null, true, grids));
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), null, true, Quiet()));
    }

    /// <summary>
    ///     With the grids not loaded (a failed bootstrap, a world without the file, every other game) the
    ///     live frame does not draw them: the near stats reach the gate as today and hold it until their
    ///     cells are in, and the grids' retained stats impose nothing. Near miss: the near stats dropped
    ///     whenever the grids exist.
    /// </summary>
    [Fact]
    public void GridsNotDrawn_TheNearStatsHoldTheGateAsToday()
    {
        var pending = Quiet();
        pending.TerrainCellsPending = 3;
        var retained = Quiet();
        retained.TerrainClipmapLevelsPending = 5;
        var near = TerrainClipmapViewPolicy.NearGateStats(true, false, pending);
        var grids = TerrainClipmapViewPolicy.GateStats(true, false, retained);

        Assert.Same(pending, near);
        Assert.Null(grids);
        Assert.False(StreamingQuiescence.IsQuiesced(Quiet(), near, true, grids));
        pending.TerrainCellsPending = 0;
        Assert.True(StreamingQuiescence.IsQuiesced(Quiet(), near, true, grids));
    }

    [Fact]
    public async Task PollAsync_ImmediatelyQuiesced_ReturnsTrueWithoutDelay()
    {
        var calls = 0;
        var settled = await StreamingQuiescence.PollAsync(
            () =>
            {
                calls++;
                return true;
            },
            TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10),
            ct: TestContext.Current.CancellationToken);
        Assert.True(settled);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task PollAsync_NeverQuiesced_TimesOutFalse()
    {
        var settled = await StreamingQuiescence.PollAsync(
            () => false,
            TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(10),
            ct: TestContext.Current.CancellationToken);
        Assert.False(settled);
    }

    [Fact]
    public async Task PollAsync_QuiescesMidway_ReturnsTrue()
    {
        var calls = 0;
        var settled = await StreamingQuiescence.PollAsync(
            () => ++calls >= 3,
            TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10),
            ct: TestContext.Current.CancellationToken);
        Assert.True(settled);
    }

    /// <summary>
    ///     A single-frame quiescent gap (e.g. between terrain LOD refinements) must NOT satisfy a
    ///     consecutive-poll requirement — captures taken on such gaps shipped half-streamed terrain.
    /// </summary>
    [Fact]
    public async Task PollAsync_TransientGap_DoesNotSatisfyConsecutiveRequirement()
    {
        // Quiesced on poll 2 only (a one-poll gap), then busy again until poll 6+: the streak must
        // reset and settle only after three CONSECUTIVE quiesced polls (6,7,8).
        var calls = 0;
        var settled = await StreamingQuiescence.PollAsync(
            () =>
            {
                calls++;
                return calls == 2 || calls >= 6;
            },
            TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10),
            ct: TestContext.Current.CancellationToken,
            consecutive: 3);
        Assert.True(settled);
        Assert.Equal(8, calls);
    }

    [Fact]
    public async Task PollAsync_ConsecutiveRequirement_TimesOutWhenStreakNeverForms()
    {
        // Alternating quiesced/busy can never build a 2-streak.
        var calls = 0;
        var settled = await StreamingQuiescence.PollAsync(
            () => ++calls % 2 == 0,
            TimeSpan.FromMilliseconds(80), TimeSpan.FromMilliseconds(10),
            ct: TestContext.Current.CancellationToken,
            consecutive: 2);
        Assert.False(settled);
    }
}
