using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Checks on an actual device that the readable copy of the scene depth holds the scene's depth.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuSceneDepthCopyTests
{
    /// <summary>Depth written into parts of the target comes back from the copy, with and without multisampling.</summary>
    /// <param name="sampleCount">Samples of the scene target.</param>
    /// <param name="software">Runs on the software adapter instead of the graphics card.</param>
    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public void CopyHoldsTheDepthOfTheScene(int sampleCount, bool software)
    {
        GpuTestGuard.SkipUnlessEnabled();
        const int width = 64;
        const int height = 48;
        using var gpu = GpuDevice12.Create(
            adapterPolicy: software ? GpuAdapterPolicy.WarpOnly : GpuAdapterPolicy.PreferHardwareThenWarp,
            requestedSceneSampleCount: sampleCount);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var target = new GpuOffscreenSceneTarget12(gpu, width, height);
        Assert.Equal(sampleCount, target.SampleCount);
        using var views = gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(
            new DescriptorHeapDescription(DescriptorHeapType.DepthStencilView, 1));
        var view = views.GetCPUDescriptorHandleForHeapStart();
        gpu.Device.CreateDepthStencilView(target.DepthResource, new DepthStencilViewDescription
        {
            Format = Format.D32_Float,
            ViewDimension = target.IsMsaa
                ? DepthStencilViewDimension.Texture2DMultisampled
                : DepthStencilViewDimension.Texture2D
        }, view);
        Assert.True(target.TryEnsureResolvedDepthResource());
        var copy = target.ResolvedDepthResource!;
        var footprints = new PlacedSubresourceFootPrint[1];
        gpu.Device.GetCopyableFootprints(copy.Description, 0, 1, 0, footprints, new uint[1], new ulong[1],
            out var byteCount);
        using var readback = gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.ReadbackHeapProperties,
            HeapFlags.None, ResourceDescription.Buffer(byteCount), ResourceStates.CopyDest);

        recorder.BeginFrame();
        var commands = recorder.CommandList;
        target.Bind(commands);
        commands.ClearDepthStencilView(view, ClearFlags.Depth, 0.25f, 0, [new RectI(0, 0, width / 2, height)]);
        commands.ClearDepthStencilView(view, ClearFlags.Depth, 0.75f, 0,
            [new RectI(width / 2, 0, width / 2, height / 2)]);
        Assert.True(target.TryRecordDepthMaxResolve(commands));
        commands.ResourceBarrierTransition(copy, ResourceStates.PixelShaderResource, ResourceStates.CopySource);
        commands.CopyTextureRegion(new TextureCopyLocation(readback, footprints[0]), 0, 0, 0,
            new TextureCopyLocation(copy));
        commands.ResourceBarrierTransition(copy, ResourceStates.CopySource, ResourceStates.PixelShaderResource);
        target.RestoreResolvedDepth(commands);
        recorder.EndFrame();
        recorder.WaitForGpuIdle();

        var bytes = readback.Map<byte>(0, checked((int)byteCount)).ToArray();
        readback.Unmap(0, new Vortice.Direct3D12.Range(0, 0));
        float DepthAt(int x, int y) => MemoryMarshal.Read<float>(bytes.AsSpan(
            checked((int)footprints[0].Offset + y * (int)footprints[0].Footprint.RowPitch + x * sizeof(float))));
        Assert.Equal(0.25f, DepthAt(2, 2));
        Assert.Equal(0.25f, DepthAt(width / 2 - 1, height - 1));
        Assert.Equal(0.75f, DepthAt(width / 2, 0));
        Assert.Equal(0f, DepthAt(width - 1, height - 1));
    }
}
