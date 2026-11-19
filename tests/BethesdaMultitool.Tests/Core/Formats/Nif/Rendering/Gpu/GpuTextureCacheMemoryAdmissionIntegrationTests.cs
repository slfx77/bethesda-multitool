using System.Buffers.Binary;
using System.Diagnostics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Exercises live admission and actual allocation retirement through the WARP texture cache.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuTextureCacheMemoryAdmissionIntegrationTests
{
    private static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Pressure defers real work, exact capture resumes it, and queue transfer does not refund a live resource.</summary>
    [Fact]
    public void WatchDefersWithoutFailureAndExactBypassPreservesChargesUntilActualRetirement()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var heap = new GpuDescriptorHeapAllocator12(
            gpu, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 16, 2, 8);
        using var queue = new GpuDeletionQueue12(2);
        using var recorder = new GpuCommandRecorder12(gpu);
        var payload = DdsGpuTexturePayloadParser.ParseOwned(OneBlockDds());
        Assert.NotNull(payload);
        using var resolver = new NifGpuTextureResolver(_ => payload);
        using var cache = new GpuTextureCache12(gpu, recorder, heap, resolver, queue);
        var cancellationToken = TestContext.Current.CancellationToken;
        try
        {
            cache.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
            var entry = cache.GetOrUpload("textures/admission.dds");
            PumpUntil(recorder, cache,
                () => cache.PendingUploadCount == 1 && cache.PendingResolveCount == 0 &&
                      cache.FrameActiveResolves == 0,
                "The synthetic DDS did not reach the resolved upload queue.", cancellationToken);
            PumpFrame(recorder, cache);
            Assert.True(cache.LiveUploadAdmissionBlocked);
            Assert.False(entry.IsReady);
            Assert.False(entry.IsResident);
            Assert.False(cache.HasUploadFailure);
            Assert.Equal(0, cache.ResolveFailureCount);
            Assert.Equal(1, cache.PendingUploadCount);
            Assert.Equal(0, cache.StreamedDefaultAllocationBytes);
            Assert.Equal(0, cache.StreamedUploadAllocationBytes);
            Assert.True(cache.IsLiveAdmissionHeld(entry));
            Assert.False(cache.IsLiveAdmissionHeld(cache.WhitePixel));
            Assert.False(cache.LiveUploadProgressPending);

            // Exact callers bypass the live hold even when its pressure input remains asserted.
            cache.SetLiveMemoryAdmission(enabled: false, growthBlocked: true);
            Assert.False(cache.IsLiveAdmissionHeld(entry));
            PumpFrame(recorder, cache);
            // Without another frame pump, no maintenance action can refund this one job's staging yet.
            PumpUntil(recorder, cache, () => cache.StreamedUploadAllocationBytes > 0,
                "The upload never acquired a staging allocation charge.", cancellationToken, pumpFrames: false);
            Assert.True(cache.LiveUploadProgressPending);
            var description = ResourceDescription.Texture2D(
                GpuTextureFormatHelpers12.ToDxgiFormat(payload.Format), (uint)payload.Width, (uint)payload.Height);
            gpu.Device.GetCopyableFootprints(description, 0, 1, 0,
                new PlacedSubresourceFootPrint[1], new uint[1], new ulong[1], out var stagingBytes);
            var stagingAllocationBytes = checked((long)gpu.Device
                .GetResourceAllocationInfo(0, ResourceDescription.Buffer(stagingBytes)).SizeInBytes);
            Assert.Equal(stagingAllocationBytes, cache.StreamedUploadAllocationBytes);
            PumpUntil(recorder, cache,
                () => entry.IsResident && cache.PendingUploadCount == 0 &&
                      cache.StreamedUploadAllocationBytes == 0 && !cache.LiveUploadProgressPending,
                "Exact admission did not finish the upload and retire copy staging.", cancellationToken);
            Assert.True(entry.IsReady);
            Assert.False(cache.HasUploadFailure);
            Assert.False(cache.LiveUploadAdmissionBlocked);
            AssertUploadedBlock(gpu, recorder, entry.Texture, payload.MipLevels[0].Bytes);
            var allocationBytes = checked((long)gpu.Device.GetResourceAllocationInfo(0, entry.Texture.Description)
                .SizeInBytes);
            Assert.True(allocationBytes > payload.ByteSize);
            Assert.Equal(allocationBytes, cache.StreamedDefaultAllocationBytes);
            Assert.False(cache.StreamedRetirementPending);
            Assert.False(cache.IsLiveAdmissionHeld(entry));
            Assert.False(cache.LiveUploadProgressPending);

            // The direct barrier was submitted by PumpFrame; prove it complete before advancing deletion ticks.
            recorder.WaitForGpuIdle();
            cache.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
            cache.Release(entry);
            Assert.Equal(0, cache.GetStats().EntryCount);
            Assert.True(entry.Retirement!.IsTransferred);
            Assert.Equal(allocationBytes, cache.StreamedDefaultAllocationBytes);
            Assert.True(cache.StreamedRetirementPending);
            Assert.NotEqual(IntPtr.Zero, entry.Texture.NativePointer);
            queue.Tick();
            Assert.Equal(allocationBytes, cache.StreamedDefaultAllocationBytes);
            Assert.True(cache.StreamedRetirementPending);
            queue.Tick();
            Assert.Equal(IntPtr.Zero, entry.Texture.NativePointer);
            Assert.Equal(0, cache.StreamedDefaultAllocationBytes);
            Assert.Equal(0, cache.StreamedUploadAllocationBytes);
            Assert.False(cache.StreamedRetirementPending);

            cache.SetLiveMemoryAdmission(enabled: true, growthBlocked: false);
            var recovered = cache.GetOrUpload("textures/admission.dds");
            Assert.NotSame(entry, recovered);
            PumpUntil(recorder, cache,
                () => recovered.IsResident && cache.PendingUploadCount == 0 &&
                      cache.StreamedUploadAllocationBytes == 0,
                "Live uploads did not recover after pressure cleared.", cancellationToken);
            Assert.Equal(allocationBytes, cache.StreamedDefaultAllocationBytes);
            Assert.False(cache.HasUploadFailure);
        }
        finally
        {
            recorder.AbortFrame();
            recorder.WaitForGpuIdle();
        }
    }

    /// <summary>A released resolved node cannot upload into a replacement that reuses its path.</summary>
    [Fact]
    public void ReleasedResolvedNodeCannotSatisfyItsReplacement()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var heap = new GpuDescriptorHeapAllocator12(
            gpu, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 16, 2, 8);
        using var queue = new GpuDeletionQueue12(2);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var cache = new GpuTextureCache12(gpu, recorder, heap, resolver: null, deletionQueue: queue);
        try
        {
            cache.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
            var oldEntry = cache.GetOrUpload("textures/reused.dds",
                generatedTexture: DecodedTexture.FromBaseLevel([1, 2, 3, 255], 1, 1));
            Assert.Equal(1, cache.PendingUploadCount);
            Assert.True(cache.IsLiveAdmissionHeld(oldEntry));
            Assert.False(cache.LiveUploadProgressPending);
            cache.Release(oldEntry);
            Assert.Equal(0, cache.PendingUploadCount);
            Assert.False(cache.IsLiveAdmissionHeld(oldEntry));
            var replacement = cache.GetOrUpload("textures/reused.dds",
                generatedTexture: DecodedTexture.FromBaseLevel([4, 5, 6, 255, 7, 8, 9, 255], 2, 1));
            Assert.NotSame(oldEntry, replacement);
            Assert.Equal(1, cache.PendingUploadCount);
            Assert.False(cache.IsLiveAdmissionHeld(oldEntry));
            Assert.True(cache.IsLiveAdmissionHeld(replacement));

            // Both nodes have already reached the dispatch queue; no background timing controls their order.
            cache.SetLiveMemoryAdmission(enabled: false, growthBlocked: false);
            Assert.False(cache.IsLiveAdmissionHeld(replacement));
            PumpUntil(recorder, cache,
                () => replacement.IsResident && cache.PendingUploadCount == 0 &&
                      cache.StreamedUploadAllocationBytes == 0,
                "The replacement upload did not settle independently of its released predecessor.",
                TestContext.Current.CancellationToken);
            Assert.Equal(2UL, replacement.Texture.Description.Width);
            Assert.False(oldEntry.IsResident);
            Assert.Equal(1, replacement.RefCount);
            Assert.Equal(1, cache.GetStats().EntryCount);
            Assert.False(cache.HasUploadFailure);
            var allocationBytes = checked((long)gpu.Device.GetResourceAllocationInfo(0, replacement.Texture.Description)
                .SizeInBytes);
            Assert.Equal(allocationBytes, cache.StreamedDefaultAllocationBytes);
        }
        finally
        {
            recorder.AbortFrame();
            recorder.WaitForGpuIdle();
        }
    }

    /// <summary>Reads the uploaded BC1 bytes back, including the nonzero offset of an owned DDS slice.</summary>
    private static void AssertUploadedBlock(GpuDevice12 gpu, GpuCommandRecorder12 recorder,
        ID3D12Resource texture, ReadOnlyMemory<byte> expected)
    {
        var footprints = new PlacedSubresourceFootPrint[1];
        gpu.Device.GetCopyableFootprints(texture.Description, 0, 1, 0, footprints,
            new uint[1], new ulong[1], out var length);
        using var readback = gpu.Device.CreateCommittedResource<ID3D12Resource>(
            HeapProperties.ReadbackHeapProperties, HeapFlags.None, ResourceDescription.Buffer(length),
            ResourceStates.CopyDest);
        try
        {
            recorder.BeginFrame();
            var commands = recorder.CommandList;
            const ResourceStates shaderRead = ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource;
            commands.ResourceBarrierTransition(texture, shaderRead, ResourceStates.CopySource);
            commands.CopyTextureRegion(new TextureCopyLocation(readback, footprints[0]), 0, 0, 0,
                new TextureCopyLocation(texture, 0));
            commands.ResourceBarrierTransition(texture, ResourceStates.CopySource, shaderRead);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            var actual = readback.Map<byte>(0, expected.Length);
            try
            {
                Assert.True(actual.SequenceEqual(expected.Span));
            }
            finally
            {
                readback.Unmap(0);
            }
        }
        finally
        {
            recorder.AbortFrame();
            recorder.WaitForGpuIdle();
        }
    }

    /// <summary>Pumps on the creating thread so native recording and deletion ownership never migrate.</summary>
    /// <param name="recorder">Borrowed recorder, owned by the test.</param>
    /// <param name="cache">Borrowed cache whose async work is being observed.</param>
    /// <param name="complete">Required completion state.</param>
    /// <param name="failure">Failure reported if bounded progress does not reach that state.</param>
    /// <param name="cancellationToken">Framework cancellation while waiting for background work.</param>
    /// <param name="pumpFrames">False to observe the worker before another frame can schedule copy retirement.</param>
    private static void PumpUntil(GpuCommandRecorder12 recorder, GpuTextureCache12 cache,
        Func<bool> complete, string failure, CancellationToken cancellationToken, bool pumpFrames = true)
    {
        var started = Stopwatch.GetTimestamp();
        while (!complete())
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.True(Stopwatch.GetElapsedTime(started) < PollTimeout, failure);
            if (pumpFrames)
            {
                PumpFrame(recorder, cache);
            }
            if (!complete() && cancellationToken.WaitHandle.WaitOne(5))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>Records and submits texture promotion barriers without drawing or advancing deletion ticks.</summary>
    /// <param name="recorder">Borrowed recorder on its owning thread.</param>
    /// <param name="cache">Borrowed texture cache.</param>
    private static void PumpFrame(GpuCommandRecorder12 recorder, GpuTextureCache12 cache)
    {
        recorder.BeginFrame();
        try
        {
            cache.ResetFrameStats();
            recorder.EndFrame();
        }
        finally
        {
            recorder.AbortFrame();
        }
    }

    /// <summary>Builds a complete 4 by 4 BC1 DDS in memory with one solid red block.</summary>
    /// <returns>A complete synthetic DDS file; the resolver needs no filesystem source.</returns>
    private static byte[] OneBlockDds()
    {
        var bytes = new byte[136];
        "DDS "u8.CopyTo(bytes);
        Word(4, 124);
        Word(8, 0x81007);
        Word(12, 4);
        Word(16, 4);
        Word(20, 8);
        Word(28, 1);
        Word(76, 32);
        Word(80, 4);
        "DXT1"u8.CopyTo(bytes.AsSpan(84));
        Word(108, 0x1000);
        bytes[129] = 0xF8;
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}
