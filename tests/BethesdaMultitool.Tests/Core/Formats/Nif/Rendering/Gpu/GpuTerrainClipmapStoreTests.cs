using System.Reflection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     The Fallout 76 terrain grids' GPU store (FO76-CLIPMAP-DRAW K2; addendum of November 15 B1 to B6, part B C1 to
///     C4) on real WARP allocations and the existing deletion queue: the floor with its ring, growth under the live
///     hold, the step down, a failed bootstrap, band staging from the ring's existing capacity, and charges kept until
///     each native release. T-B1 to T-B5 are part B's discriminators. Two pure facts (the patch's triangles and the
///     band placement) need no device.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuTerrainClipmapStoreTests
{
    private const int QuadrantsSide = 8;
    private const int CellsSide = QuadrantsSide / 2;
    private const int TextureSets = 3;
    private const int GameWidth = TerrainClipmapFrame.GameLevel0Width;

    /// <summary>The first quad's two triangles (south-west to north-east, counter-clockwise from +Z).</summary>
    private static readonly ushort[] FirstQuadIndices = [0, 1, 18, 0, 18, 17];

    /// <summary>Quad (8, 0)'s two triangles (mirrored: south-east to north-west).</summary>
    private static readonly ushort[] MirroredQuadIndices = [8, 9, 25, 25, 9, 26];

    private static readonly Format[] PlaneFormats = [Format.R16_UNorm, Format.R8G8_SNorm, Format.R16_UNorm];

    [Fact]
    public void PatchIndices_AreCounterClockwiseQuads_WithDiagonalsMirroredAboutTheCenterLines()
    {
        var indices = GpuTerrainClipmapStore12.BuildPatchIndices();

        Assert.Equal(1536, indices.Length);
        Assert.Equal(FirstQuadIndices, indices[..6]);
        Assert.Equal(MirroredQuadIndices, indices[48..54]);
        double area = 0;
        for (var t = 0; t < indices.Length; t += 3)
        {
            var (ax, ay) = (indices[t] % 17, indices[t] / 17);
            var (bx, by) = (indices[t + 1] % 17, indices[t + 1] / 17);
            var (cx, cy) = (indices[t + 2] % 17, indices[t + 2] / 17);
            var cross = ((bx - ax) * (cy - ay)) - ((by - ay) * (cx - ax));
            Assert.Equal(1, cross); // counter-clockwise from +Z, half a texel square each
            area += cross / 2.0;
            Assert.All(indices.AsSpan(t, 3).ToArray(), index => Assert.InRange(index, 0, 288));
        }

        Assert.Equal(256.0, area);
    }

    [Fact]
    public void PlacementOffset_RoundsARingRegionUpTo512Bytes()
    {
        Assert.Equal(0UL, GpuTerrainClipmapStore12.PlacementOffset(0));
        Assert.Equal(512UL, GpuTerrainClipmapStore12.PlacementOffset(16));
        Assert.Equal(512UL, GpuTerrainClipmapStore12.PlacementOffset(512));
        Assert.Equal(174_592UL, GpuTerrainClipmapStore12.PlacementOffset(174_096));
    }

    /// <summary>
    ///     T-B1 (C1): a hold published before the load; the floor is created anyway and the hold then covers it; a
    ///     game-width strip is reserved from the ring and copied. Near miss: a ring born by the first strip, which the
    ///     hold refuses for ever (no ring: <c>TryStageBand</c> false).
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void TB1_AfterTheBootstrapAHeldGameWidthStripIsReservedAndCopied()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        store.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);

        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        Assert.True(store.IsHeld);
        var backing = store.NativeBackingBytes;

        rig.Recorder.BeginFrame();
        var cmd = rig.Recorder.CommandList;
        Assert.True(store.StageWorldUploads(cmd));
        var band = GameBand(TerrainClipmapMemoryPlan.RowsPerBand(128));
        var (heights, normals, words) = BandPlanes(band);
        Assert.True(store.TryStageBand(cmd, store.GameWidthSet!, band, heights, normals, words));
        Assert.Equal(backing, store.NativeBackingBytes);
        Assert.True(store.MemoryRetirementPending);
        Assert.False(store.MemoryChargeRetirementPending);
        rig.Recorder.EndFrame();
        rig.Recorder.WaitForGpuIdle();
        rig.Queue.Tick();
        rig.Queue.Tick();
        Assert.False(store.MemoryRetirementPending);
        Assert.Equal(backing, store.NativeBackingBytes);
    }

    /// <summary>
    ///     A rejected copy ticket leaves no pending work or reserved ring bytes; restoring admission lets the same
    ///     band upload and retire normally. Fast-forwards the empty queue's clock as the queue's own wrap test does.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void RejectedCopyTicket_LeavesNoPendingWorkAndTheBandCanRetry()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        var ring = store.StagingRing;
        Assert.NotNull(ring);
        var backing = store.NativeBackingBytes;
        Assert.False(store.MemoryRetirementPending);
        Assert.Equal(0L, ring.LiveBytes);
        Assert.Equal(0, rig.Queue.GetStats().QueueDepth);

        rig.Recorder.BeginFrame();
        var cmd = rig.Recorder.CommandList;
        var band = GameBand(4);
        var (heights, normals, words) = BandPlanes(band);
        var clock = typeof(GpuDeletionQueue12).GetField("_frameOrdinal", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(clock);
        var originalOrdinal = (ulong)clock.GetValue(rig.Queue)!;
        try
        {
            clock.SetValue(rig.Queue, ulong.MaxValue - 1);
            Assert.Throws<OverflowException>(() =>
                store.TryStageBand(cmd, store.GameWidthSet!, band, heights, normals, words));
            Assert.False(store.MemoryRetirementPending);
            Assert.Equal(0L, ring.LiveBytes);
            Assert.Equal(backing, store.NativeBackingBytes);
            Assert.Equal(0, rig.Queue.GetStats().QueueDepth);
        }
        finally
        {
            clock.SetValue(rig.Queue, originalOrdinal);
        }

        Assert.True(store.TryStageBand(cmd, store.GameWidthSet!, band, heights, normals, words));
        Assert.True(store.MemoryRetirementPending);
        Assert.True(ring.LiveBytes > 0);
        rig.Recorder.EndFrame();
        rig.Recorder.WaitForGpuIdle();
        rig.Queue.Tick();
        rig.Queue.Tick();
        Assert.False(store.MemoryRetirementPending);
        Assert.Equal(0L, ring.LiveBytes);
        Assert.Equal(backing, store.NativeBackingBytes);
        Assert.Equal(0, rig.Queue.GetStats().QueueDepth);
    }

    /// <summary>
    ///     T-B2 (C1): the bootstrap's charge is the device-reported floor of the memory plan, the ring's capacity
    ///     included: the plan's FloorBytes counts logical bytes, the store the device's, so the charge is the exact
    ///     device sum of the plan's terms and at least FloorBytes. Near miss: a floor without the ring's term (the
    ///     charge then falls below FloorBytes by the ring).
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void TB2_TheBootstrapChargesThePlansFloorWithTheRing()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;

        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));

        var ring = BufferBytes(rig.Gpu, TerrainClipmapMemoryPlan.RingCapacityBytes);
        var expectedWithoutRing = SetBytes(rig.Gpu, GameWidth) +
                                  BufferBytes(rig.Gpu, GpuTerrainClipmapStore12.PatchIndexCount * sizeof(ushort)) +
                                  TextureBytes(rig.Gpu, Format.R32_Float, QuadrantsSide, QuadrantsSide) +
                                  TextureBytes(rig.Gpu, Format.R32_Float, TerrainClipmapTextureSets.EntriesPerSet,
                                      TextureSets);
        Assert.Equal(TerrainClipmapMemoryPlan.RingCapacityBytes, store.StagingRing!.CapacityBytes);
        Assert.Equal(GpuTerrainStagingRing12.MinCapacityBytes, store.StagingRing!.CapacityBytes);
        Assert.Equal(ring, store.StagingRing!.BackingBytes);
        Assert.Equal(expectedWithoutRing, store.ChargedBytes);
        Assert.Equal(expectedWithoutRing + ring, store.NativeBackingBytes);
        Assert.True(store.NativeBackingBytes >= TerrainClipmapMemoryPlan.FloorBytes(CellsSide, CellsSide, TextureSets));
        Assert.True(store.ChargedBytes < TerrainClipmapMemoryPlan.FloorBytes(CellsSide, CellsSide, TextureSets));
        Assert.Equal(0L, store.StagingRing!.LiveBytes);
    }

    /// <summary>
    ///     T-B3 (C2, C3): a wider set admitted with no hold, then a hold; the step down keeps the game-width set
    ///     created and usable, retires the wider set with its charges kept, and creates NO replacement while CanAdmit
    ///     refuses it. Near miss: a store that allocates the smaller set at once because it is smaller.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void TB3_AStepDownUnderTheHoldKeepsTheGameWidthSetAndCreatesNoReplacement()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        var heldBacking = WiderSetRetiredUnderTheHold(rig, out var wider);

        Assert.True(wider.IsRetired);
        Assert.True(store.MemoryRetirementPending);
        Assert.Equal(heldBacking, store.NativeBackingBytes);
        Assert.False(store.CanAdmitSet(2048));
        Assert.Equal(GpuTerrainClipmapGrowth.Held, store.TryCreateSet(2048, out var replacement));
        Assert.Null(replacement);
        Assert.Equal(GpuTerrainClipmapGrowth.Held, store.TryCreateSet(2048, out _));
        Assert.Equal(heldBacking, store.NativeBackingBytes);

        var game = store.GameWidthSet!;
        Assert.False(game.IsRetired);
        Assert.Throws<InvalidOperationException>(() => store.RetireSet(game));
        rig.Recorder.BeginFrame();
        var band = GameBand(4);
        var (heights, normals, words) = BandPlanes(band);
        Assert.True(store.TryStageBand(rig.Recorder.CommandList, game, band, heights, normals, words));
        rig.Recorder.EndFrame();
        Assert.Equal(heldBacking, store.NativeBackingBytes);
    }

    /// <summary>
    ///     T-B4 (C3): after the wider set's release succeeded the replacement fits within the held ceiling, and with
    ///     the hold lifted it is admitted and created. Near miss: a store that never retries a recorded denial.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void TB4_AfterTheReleaseTheReplacementIsAdmittedAndCreated()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        var heldBacking = WiderSetRetiredUnderTheHold(rig, out _);
        Assert.Equal(GpuTerrainClipmapGrowth.Held, store.TryCreateSet(2048, out _));

        rig.Recorder.WaitForGpuIdle();
        rig.Queue.Tick();
        rig.Queue.Tick();
        store.ReleaseRetiredGeometry();
        Assert.Equal(heldBacking - SetBytes(rig.Gpu, 4096), store.NativeBackingBytes);
        Assert.False(store.MemoryRetirementPending);
        Assert.True(store.CanAdmitSet(2048));

        store.SetLiveMemoryAdmission(enabled: true, growthBlocked: false);
        Assert.Equal(GpuTerrainClipmapGrowth.Created, store.TryCreateSet(2048, out var replacement));
        Assert.NotNull(replacement);
        Assert.Equal(2048, replacement.Level0Width);
        Assert.False(replacement.Holds(1));
        Assert.Equal(heldBacking - SetBytes(rig.Gpu, 4096) + SetBytes(rig.Gpu, 2048), store.NativeBackingBytes);
    }

    /// <summary>
    ///     T-B5 (C4): floor creation exhausts the existing descriptor budget after the game-width set is created.
    ///     This is a failure: reported, not held, not pending; what was created retires with its charges kept until the
    ///     releases; waiting never clears it; a new world load retries. Near miss: a store that reports the failure
    ///     as a hold or as pending work.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void TB5_AFailedBootstrapIsReportedAndItsPartsRetireWithTheirCharges()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        // Leave exactly 15 descriptors for the game-width set's five levels and three planes. The quadrant map's
        // next descriptor then fails deterministically; WARP may accept textures wider than a hardware limit.
        const int reservedCount = 49;
        Assert.Equal(64U, rig.Heap.PersistentCapacity);
        var reserved = new List<uint>(reservedCount);
        try
        {
            for (var index = 0; index < reservedCount; index++)
            {
                reserved.Add(rig.Heap.AllocatePersistent().BindlessIndex);
            }

            Assert.False(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
            Assert.True(store.HasFailedBootstrap);
            Assert.NotNull(store.BootstrapFailure);
            Assert.Contains("persistent region exhausted (64/64)", store.BootstrapFailure, StringComparison.Ordinal);
            Assert.False(store.IsWorldLoaded);
            Assert.False(store.IsHeld);
            Assert.False(store.WorldUploadsPending);
            Assert.Null(store.GameWidthSet);
            Assert.Equal(0L, store.ReservableBytes);
            Assert.Throws<InvalidOperationException>(() => store.TryCreateSet(2048, out _));
            Assert.True(store.MemoryRetirementPending);
            Assert.True(store.NativeBackingBytes >= SetBytes(rig.Gpu, GameWidth));

            rig.Queue.Tick();
            Assert.True(store.NativeBackingBytes >= SetBytes(rig.Gpu, GameWidth));
            rig.Queue.Tick();
            store.ReleaseRetiredGeometry();
            Assert.Equal(0L, store.NativeBackingBytes);
            Assert.False(store.MemoryRetirementPending);
            Assert.True(store.HasFailedBootstrap);
        }
        finally
        {
            // These fixture slots were never written or submitted to the GPU.
            foreach (var index in reserved)
            {
                rig.Heap.FreePersistent(index);
            }
        }

        store.UnloadWorld();
        Assert.False(store.HasFailedBootstrap);
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
    }

    /// <summary>
    ///     Growth with no hold is charged at the device-reported sizes (addendum F1). Near miss: logical bytes charged.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void GrowthWithoutAHold_IsChargedAtTheDeviceReportedSizes()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        var floor = store.NativeBackingBytes;

        Assert.Equal(GpuTerrainClipmapGrowth.Created, store.TryCreateSet(2048, out var set));

        Assert.NotNull(set);
        Assert.Equal(floor + SetBytes(rig.Gpu, 2048), store.NativeBackingBytes);
        Assert.Equal(TerrainClipmapMemoryPlan.InstanceListEntries(2048), set.ListCapacity);
        Assert.Equal(2048, set.TextureSide(0));
        Assert.Equal(TerrainClipmapLayout.WindowTexels, set.TextureSide(4));
    }

    /// <summary>
    ///     A retired set's charge returns only after its native release, two queue ticks later (B5.1). Near miss: a
    ///     charge returned at <c>EnqueueDispose</c>.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void ARetiredSetsCharge_ReturnsOnlyAfterItsRelease()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        var floor = store.NativeBackingBytes;
        Assert.Equal(GpuTerrainClipmapGrowth.Created, store.TryCreateSet(2048, out var set));
        var withSet = store.NativeBackingBytes;
        var generation = store.ReclamationGeneration;

        store.RetireSet(set!);
        Assert.Equal(withSet, store.NativeBackingBytes);
        rig.Queue.Tick();
        Assert.Equal(withSet, store.NativeBackingBytes);
        Assert.True(store.MemoryRetirementPending);
        rig.Queue.Tick();
        Assert.Equal(floor, store.NativeBackingBytes);
        Assert.False(store.MemoryRetirementPending);
        Assert.NotEqual(generation, store.ReclamationGeneration);
    }

    /// <summary>
    ///     The charge flag (review BEH-4): staged band copies alone hold <c>MemoryRetirementPending</c> but NOT
    ///     <c>MemoryChargeRetirementPending</c> (a ring region returns no charge); a retiring set holds both until its
    ///     release. Near misses: the charge flag true while only band copies are pending (the old single flag), or a
    ///     charge flag that leaves out the retiring textures and lists.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void BandCopiesAlone_HoldNoChargeRetirement_ARetiringSetDoes()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        Assert.Equal(GpuTerrainClipmapGrowth.Created, store.TryCreateSet(2048, out var set));
        Assert.False(store.MemoryChargeRetirementPending);

        rig.Recorder.BeginFrame();
        var cmd = rig.Recorder.CommandList;
        Assert.True(store.StageWorldUploads(cmd));
        var band = GameBand(4);
        var (heights, normals, words) = BandPlanes(band);
        Assert.True(store.TryStageBand(cmd, store.GameWidthSet!, band, heights, normals, words));
        Assert.True(store.MemoryRetirementPending);
        Assert.False(store.MemoryChargeRetirementPending);

        store.RetireSet(set!);
        Assert.True(store.MemoryChargeRetirementPending);
        rig.Recorder.EndFrame();
        rig.Recorder.WaitForGpuIdle();
        rig.Queue.Tick();
        Assert.True(store.MemoryChargeRetirementPending);
        rig.Queue.Tick();
        store.ReleaseRetiredGeometry();
        Assert.False(store.MemoryChargeRetirementPending);
        Assert.False(store.MemoryRetirementPending);
    }

    /// <summary>
    ///     A band whose staging exceeds any reservation is refused by the store before the ring is touched: the
    ///     planner's bands must fit (addendum F1). Near miss: the device or a transient buffer left to refuse it.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void ABandLargerThanAnyReservation_IsRefusedBeforeTheRing()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        var rows = TerrainClipmapMemoryPlan.RowsPerBand(GameWidth) + 1;
        var band = new TerrainClipmapBand(0, 12_288, 12_416, GameWidth, rows, 0, 128);
        Assert.True(band.StagingBytes > TerrainClipmapMemoryPlan.RingPlanningRequestBytes);
        var (heights, normals, words) = BandPlanes(band);

        rig.Recorder.BeginFrame();
        var live = store.StagingRing!.LiveBytes;
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            store.TryStageBand(rig.Recorder.CommandList, store.GameWidthSet!, band, heights, normals, words));
        Assert.Equal(live, store.StagingRing!.LiveBytes);
        rig.Recorder.EndFrame();
    }

    /// <summary>
    ///     <c>ReservableBytes</c> is never more than the ring serves: bands whose staging sums to it are all
    ///     staged; once the ring is full a band is pending (false), with no transient buffer and no new charge.
    ///     Near miss: the ring's free bytes promised without its contiguity, or a full ring answered by growth.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void ReservableBytes_AreServed_AndAFullRingIsPending()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        rig.Recorder.BeginFrame();
        var cmd = rig.Recorder.CommandList;
        Assert.True(store.StageWorldUploads(cmd));
        var band = GameBand(TerrainClipmapMemoryPlan.RowsPerBand(128));
        var (heights, normals, words) = BandPlanes(band);
        var backing = store.NativeBackingBytes;

        var promised = store.ReservableBytes;
        Assert.True(promised >= band.StagingBytes);
        Assert.True(store.StagingRing!.CanReserveExisting(promised));
        // One promise covers a whole run of bands.
        var staged = 0L;
        var bands = 0;
        while (staged + band.StagingBytes <= promised)
        {
            Assert.True(store.TryStageBand(cmd, store.GameWidthSet!, band, heights, normals, words));
            staged += band.StagingBytes;
            bands++;
        }

        // Every later promise is kept too, until the ring is full; then the band is pending.
        var served = true;
        for (var attempt = 0; served && attempt < 64; attempt++)
        {
            var promise = store.ReservableBytes;
            served = store.TryStageBand(cmd, store.GameWidthSet!, band, heights, normals, words);
            Assert.True(served || promise < band.StagingBytes);
            bands += served ? 1 : 0;
        }

        Assert.False(served);
        Assert.InRange(bands, 20, 24);
        Assert.False(store.StagingRing!.CanReserveExisting(band.StagingBytes));
        Assert.Equal(backing, store.NativeBackingBytes);
        rig.Recorder.EndFrame();
    }

    /// <summary>
    ///     A band lands at its texture position with every plane's texels, staged at a 512-byte placement inside a
    ///     ring region that is only 16-aligned (addendum B3.3). Near misses: the region offset used unaligned, the
    ///     planes swapped or pitched by the texel width.
    /// </summary>
    [Trait("Category", GpuTestGuard.Category)]
    [Fact]
    public void ABandIsCopiedAtItsTexturePosition_FromA512BytePlacement()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var rig = new Rig();
        var store = rig.Store;
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        rig.Recorder.BeginFrame();
        var cmd = rig.Recorder.CommandList;
        Assert.True(store.StageWorldUploads(cmd));

        // Move the ring's head off the 512-byte grid: the band's region then starts 16-aligned only.
        Assert.True(store.StagingRing!.TryReserve(16, out var shim));
        rig.Queue.EnqueueDispose(shim.Release);
        Assert.NotEqual(0UL, (shim.Offset + 16) % 512);
        var band = GameBand(5);
        var (heights, normals, words) = BandPlanes(band);
        Assert.True(store.TryStageBand(cmd, store.GameWidthSet!, band, heights, normals, words));

        var set = store.GameWidthSet!;
        using var heightBack = RecordReadback(rig, cmd, set.Texture(0, GpuTerrainClipmapPlane.Height),
            Format.R16_UNorm, out var heightPitch);
        using var normalBack = RecordReadback(rig, cmd, set.Texture(0, GpuTerrainClipmapPlane.Normal),
            Format.R8G8_SNorm, out var normalPitch);
        using var wordBack = RecordReadback(rig, cmd, set.Texture(0, GpuTerrainClipmapPlane.LandTexture),
            Format.R16_UNorm, out var wordPitch);
        rig.Recorder.EndFrame();
        rig.Recorder.WaitForGpuIdle();

        var heightBytes = ReadAll(heightBack, heightPitch);
        var normalBytes = ReadAll(normalBack, normalPitch);
        var wordBytes = ReadAll(wordBack, wordPitch);
        for (var j = 0; j < band.Height; j++)
        {
            for (var i = 0; i < band.Width; i++)
            {
                var texel = (j * band.Width) + i;
                var x = band.TextureX + i;
                var y = band.TextureY + j;
                Assert.Equal(heights[texel], BitConverter.ToUInt16(heightBytes, (int)((y * heightPitch) + (x * 2))));
                Assert.Equal(words[texel], BitConverter.ToUInt16(wordBytes, (int)((y * wordPitch) + (x * 2))));
                Assert.Equal(normals[2 * texel], normalBytes[(int)((y * normalPitch) + (x * 2))]);
                Assert.Equal(normals[(2 * texel) + 1], normalBytes[(int)((y * normalPitch) + (x * 2) + 1)]);
            }
        }
    }

    /// <summary>The floor at the game's width, a 4,096-texel set, then a hold, then the wider set retired.</summary>
    private static long WiderSetRetiredUnderTheHold(Rig rig, out GpuTerrainClipmapStore12.ClipmapSet wider)
    {
        var store = rig.Store;
        Assert.True(store.Bootstrap(QuadrantsSide, QuadrantsSide, MapTexels(), TableTexels()));
        var floor = store.NativeBackingBytes;
        Assert.Equal(GpuTerrainClipmapGrowth.Created, store.TryCreateSet(4096, out var created));
        Assert.NotNull(created);
        Assert.Equal(floor + SetBytes(rig.Gpu, 4096), store.NativeBackingBytes);
        store.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
        var heldBacking = store.NativeBackingBytes;
        store.RetireSet(created);
        wider = created;
        return heldBacking;
    }

    /// <summary>A level-0 band of the game-width set at cell (0, 0)'s window (texture position (128, 128)).</summary>
    private static TerrainClipmapBand GameBand(int rows)
    {
        return new TerrainClipmapBand(0, 12_416, 12_416, 128, rows, 128, 128);
    }

    private static (ushort[] Heights, byte[] Normals, ushort[] Words) BandPlanes(TerrainClipmapBand band)
    {
        var texels = band.Width * band.Height;
        var heights = new ushort[texels];
        var normals = new byte[2 * texels];
        var words = new ushort[texels];
        for (var i = 0; i < texels; i++)
        {
            heights[i] = (ushort)(1_000 + (i * 7));
            words[i] = (ushort)(0x7000 ^ i);
            normals[2 * i] = (byte)(i * 3);
            normals[(2 * i) + 1] = (byte)(255 - i);
        }

        return (heights, normals, words);
    }

    private static float[] MapTexels()
    {
        var texels = new float[QuadrantsSide * QuadrantsSide];
        for (var i = 0; i < texels.Length; i++)
        {
            texels[i] = i % TextureSets;
        }

        return texels;
    }

    private static float[] TableTexels()
    {
        var texels = new float[TextureSets * TerrainClipmapTextureSets.EntriesPerSet];
        Array.Fill(texels, TerrainClipmapTextureSets.NoTexture);
        for (var set = 0; set < TextureSets; set++)
        {
            texels[set * TerrainClipmapTextureSets.EntriesPerSet] = set;
        }

        return texels;
    }

    /// <summary>The device-reported bytes of one set: its held levels' three planes and its lists.</summary>
    private static long SetBytes(GpuDevice12 gpu, int level0Width)
    {
        long total = 0;
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            var held = level == 0 || level == TerrainClipmapLayout.CoarsestLevel ||
                       (1 << level) > level0Width / GameWidth;
            if (!held)
            {
                continue;
            }

            var side = level == 0 ? level0Width : TerrainClipmapLayout.WindowTexels;
            foreach (var format in PlaneFormats)
            {
                total += TextureBytes(gpu, format, side, side);
            }
        }

        return total + (TerrainClipmapMemoryPlan.ListsPerFrameSet *
                        BufferBytes(gpu, TerrainClipmapMemoryPlan.InstanceListBytes(level0Width)));
    }

    private static long TextureBytes(GpuDevice12 gpu, Format format, int width, int height) =>
        checked((long)gpu.Device.GetResourceAllocationInfo(0,
            ResourceDescription.Texture2D(format, (uint)width, (uint)height, 1, 1)).SizeInBytes);

    private static long BufferBytes(GpuDevice12 gpu, long bytes) =>
        checked((long)gpu.Device.GetResourceAllocationInfo(0, ResourceDescription.Buffer((ulong)bytes)).SizeInBytes);

    private static ID3D12Resource RecordReadback(Rig rig, ID3D12GraphicsCommandList cmd, ID3D12Resource texture,
        Format format, out long pitch)
    {
        var description = ResourceDescription.Texture2D(format, (uint)GameWidth, (uint)GameWidth, 1, 1);
        var footprints = new PlacedSubresourceFootPrint[1];
        rig.Gpu.Device.GetCopyableFootprints(description, 0, 1, 0, footprints, new uint[1], new ulong[1],
            out var totalBytes);
        var readback = rig.Gpu.Device.CreateCommittedResource<ID3D12Resource>(
            HeapProperties.ReadbackHeapProperties, HeapFlags.None, ResourceDescription.Buffer(totalBytes),
            ResourceStates.CopyDest);
        const ResourceStates shaderRead = ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource;
        cmd.ResourceBarrierTransition(texture, shaderRead, ResourceStates.CopySource);
        cmd.CopyTextureRegion(new TextureCopyLocation(readback, footprints[0]), 0, 0, 0,
            new TextureCopyLocation(texture, 0));
        cmd.ResourceBarrierTransition(texture, ResourceStates.CopySource, shaderRead);
        pitch = footprints[0].Footprint.RowPitch;
        return readback;
    }

    private static byte[] ReadAll(ID3D12Resource readback, long pitch)
    {
        var length = checked((int)(pitch * GameWidth));
        var mapped = readback.Map<byte>(0, length);
        try
        {
            return mapped.ToArray();
        }
        finally
        {
            readback.Unmap(0);
        }
    }

    /// <summary>
    ///     One WARP device, world heap, deletion queue, recorder and store; released in dependency order.
    /// </summary>
    private sealed class Rig : IDisposable
    {
        public Rig()
        {
            var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
            Assert.NotNull(gpu);
            Gpu = gpu;
            Heap = new GpuDescriptorHeapAllocator12(
                gpu, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 72, 2, 64);
            Queue = new GpuDeletionQueue12(2);
            Recorder = new GpuCommandRecorder12(gpu);
            Store = new GpuTerrainClipmapStore12(gpu, Heap, Queue);
        }

        public GpuDevice12 Gpu { get; }

        public GpuDescriptorHeapAllocator12 Heap { get; }

        public GpuDeletionQueue12 Queue { get; }

        public GpuCommandRecorder12 Recorder { get; }

        public GpuTerrainClipmapStore12 Store { get; }

        public void Dispose()
        {
            // The recorder waits for its submissions; the queue then releases what it holds (into the live heap),
            // the store its living children, and the heap and device last.
            Recorder.Dispose();
            Queue.Dispose();
            Store.Dispose();
            Heap.Dispose();
            Gpu.Dispose();
        }
    }
}
