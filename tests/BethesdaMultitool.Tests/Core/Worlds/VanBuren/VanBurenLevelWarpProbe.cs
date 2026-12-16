using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Worlds.VanBuren;
using Slfx77.Multitool.Core.Lifetime;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using ShaderResourceViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>One surface that the probe draws over its own pixel.</summary>
/// <param name="Material">The material.</param>
/// <param name="Shading">What the material's mark says.</param>
/// <param name="Texel">The texture's texel, stored red, green, blue and alpha.</param>
/// <param name="Light">The light map's texel, likewise.</param>
/// <param name="Color">The vertex color as a document holds it: linear light, the alpha as it is.</param>
/// <param name="Pass">What the draw is for.</param>
/// <param name="Clockwise">Whether the view's fronts are clockwise; the probe's triangle is.</param>
internal sealed record VanBurenProbeSurface(
    SceneMaterial Material,
    VanBurenLevelShading Shading,
    byte[] Texel,
    byte[] Light,
    Vector4 Color,
    VanBurenLevelPass Pass = VanBurenLevelPass.Whole,
    bool Clockwise = true);

/// <summary>
///     Draws Van Buren surfaces with the 3D view's own pipelines, shaders and constants on Windows' software device, a
///     pixel each, and reads them back. The view's window, its camera and its other draw routes take no part. Modeled
///     on <c>SkyPipelineGpuFixture</c>.
/// </summary>
internal sealed class VanBurenLevelWarpProbe : IDisposable
{
    private const int VertexBytes = 44;
    private static readonly ConcurrentBag<VanBurenLevelWarpProbe> Unretired = [];
    private readonly GpuDevice12 _gpu = null!;
    private readonly ShaderPipelineResources _pipelines = null!;
    private readonly GpuCommandRecorder12 _recorder = null!;
    private readonly RetiredResourceDisposal _resources = new();
    private bool _retired;

    /// <summary>Creates the device and every pipeline of the production table.</summary>
    internal VanBurenLevelWarpProbe()
    {
        try
        {
            _gpu = Own(GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly)
                       ?? throw new InvalidOperationException("WARP did not create the Van Buren test device."), 5);
            _recorder = Own(new GpuCommandRecorder12(_gpu), 0);
            _pipelines = Own(new ShaderPipelineResources(_gpu.Device, VanBurenLevelPipelines.Variants), 4);
            VanBurenLevelPipelines.Create(_pipelines, VanBurenLevelPipelines.Input(0, 12, 28, 36),
                [Format.D32_Float], 1);
            VerifyDevice("the pipelines");
        }
        catch (Exception failure)
        {
            DisposeAfterFailure(failure);
            throw;
        }
    }

    /// <summary>Retires the queue before it releases the pipelines and the device.</summary>
    public void Dispose()
    {
        if (!_retired)
        {
            try
            {
                _recorder?.AbortFrame();
                _recorder?.WaitForGpuIdle();
            }
            catch
            {
                if (_gpu is not null && !_gpu.TryForceDeviceRemoval("van-buren-level-probe"))
                {
                    Unretired.Add(this);
                    throw;
                }
            }

            _retired = true;
        }

        _resources.Dispose();
    }

    /// <summary>Draws the surfaces over a cleared row and returns what each pixel stores.</summary>
    /// <param name="surfaces">The surfaces, all of them for the color passes or all for the inspection pass.</param>
    /// <param name="background">What the row is cleared to; stored red, green and blue that are 0 or 255.</param>
    /// <returns>
    ///     Four words a surface: red, green, blue and alpha from 0 to 255, or the inspection pass's four words.
    /// </returns>
    internal uint[][] Draw(IReadOnlyList<VanBurenProbeSurface> surfaces, (byte Red, byte Green, byte Blue) background)
    {
        var inspection = surfaces[0].Pass == VanBurenLevelPass.Inspection;
        var format = inspection ? Format.R32G32B32A32_UInt : Format.B8G8R8A8_UNorm_SRgb;
        var texelBytes = inspection ? 16 : 4;
        var width = checked((uint)surfaces.Count);
        var clear = new Color4(background.Red / 255f, background.Green / 255f, background.Blue / 255f, 1);
        var target = Resource(ResourceDescription.Texture2D(format, width, 1, 1, 1, 1, 0,
            ResourceFlags.AllowRenderTarget), ResourceStates.RenderTarget, new ClearValue(format, clear));
        var depth = Resource(ResourceDescription.Texture2D(Format.D32_Float, width, 1, 1, 1, 1, 0,
            ResourceFlags.AllowDepthStencil), ResourceStates.DepthWrite, new ClearValue(Format.D32_Float, 1, 0));
        var targets = Own(_gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(
            new DescriptorHeapDescription(DescriptorHeapType.RenderTargetView, 1)));
        var depths = Own(_gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(
            new DescriptorHeapDescription(DescriptorHeapType.DepthStencilView, 1)));
        _gpu.Device.CreateRenderTargetView(target, null, targets.GetCPUDescriptorHandleForHeapStart());
        _gpu.Device.CreateDepthStencilView(depth, null, depths.GetCPUDescriptorHandleForHeapStart());
        var views = Own(_gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(new DescriptorHeapDescription(
            DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 2,
            DescriptorHeapFlags.ShaderVisible)));
        var samplers = Own(_gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(
            new DescriptorHeapDescription(DescriptorHeapType.Sampler, 1, DescriptorHeapFlags.ShaderVisible)));
        var nearest = new SamplerDescription(Filter.MinMagMipPoint, TextureAddressMode.Clamp,
            TextureAddressMode.Clamp, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.Never, 0, 0);
        _gpu.Device.CreateSampler(ref nearest, samplers.GetCPUDescriptorHandleForHeapStart());
        var vertices = Upload(Vertices(surfaces));
        var readback = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.ReadbackHeapProperties,
            HeapFlags.None, ResourceDescription.Buffer(width * (ulong)texelBytes), ResourceStates.CopyDest));
        var footprints = new PlacedSubresourceFootPrint[1];
        _gpu.Device.GetCopyableFootprints(target.Description, 0, 1, 0, footprints, new uint[1], new ulong[1], out _);

        _recorder.BeginFrame();
        var commands = _recorder.CommandList;
        var increment = _gpu.Device.GetDescriptorHandleIncrementSize(
            DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);
        Texture(commands, [.. surfaces.SelectMany(static surface => surface.Texel)],
            views.GetCPUDescriptorHandleForHeapStart());
        Texture(commands, [.. surfaces.SelectMany(static surface => surface.Light)],
            new CpuDescriptorHandle(views.GetCPUDescriptorHandleForHeapStart(), 1, increment));
        commands.OMSetRenderTargets(targets.GetCPUDescriptorHandleForHeapStart(),
            depths.GetCPUDescriptorHandleForHeapStart());
        commands.ClearRenderTargetView(targets.GetCPUDescriptorHandleForHeapStart(), clear);
        commands.ClearDepthStencilView(depths.GetCPUDescriptorHandleForHeapStart(), ClearFlags.Depth, 1, 0);
        commands.SetGraphicsRootSignature(_pipelines.RootSignature);
        commands.SetDescriptorHeaps(2, new[] { views, samplers });
        commands.SetGraphicsRootDescriptorTable(VanBurenLevelPipelines.TextureRoot,
            views.GetGPUDescriptorHandleForHeapStart());
        commands.SetGraphicsRootDescriptorTable(VanBurenLevelPipelines.LightMapRoot,
            new GpuDescriptorHandle(views.GetGPUDescriptorHandleForHeapStart(), 1, increment));
        commands.SetGraphicsRootDescriptorTable(VanBurenLevelPipelines.TextureSamplerRoot,
            samplers.GetGPUDescriptorHandleForHeapStart());
        commands.SetGraphicsRootDescriptorTable(VanBurenLevelPipelines.LightMapSamplerRoot,
            samplers.GetGPUDescriptorHandleForHeapStart());
        commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.IASetVertexBuffers(0, new VertexBufferView(vertices.GPUVirtualAddress, width * 3 * VertexBytes,
            VertexBytes));
        for (var index = 0; index < surfaces.Count; index++)
        {
            var surface = surfaces[index];
            commands.SetPipelineState(_pipelines.GetPipeline(VanBurenLevelPipelines.Variant(surface.Pass,
                surface.Material.AlphaMode == SceneAlphaMode.Blend, surface.Clockwise, surface.Material.DoubleSided,
                false)));
            var words = VanBurenLevelPipelines.Constants(Matrix4x4.Identity, surface.Material, surface.Shading,
                surface.Pass, 0, checked((uint)index + 1));
            for (var word = 0; word < words.Length; word++)
            {
                commands.SetGraphicsRoot32BitConstant(VanBurenLevelPipelines.ConstantsRoot, words[word], (uint)word);
            }

            commands.RSSetViewport(new Viewport(index, 0, 1, 1));
            commands.RSSetScissorRect(new RectI(index, 0, 1, 1));
            commands.DrawInstanced(3, 1, checked((uint)index * 3), 0);
        }

        commands.ResourceBarrierTransition(target, ResourceStates.RenderTarget, ResourceStates.CopySource);
        commands.CopyTextureRegion(new TextureCopyLocation(readback, footprints[0]), 0, 0, 0,
            new TextureCopyLocation(target));
        _recorder.EndFrame();
        _recorder.WaitForGpuIdle();
        VerifyDevice("the draws");
        var mapped = readback.Map<byte>(0, surfaces.Count * texelBytes);
        try
        {
            var result = new uint[surfaces.Count][];
            for (var index = 0; index < result.Length; index++)
            {
                var texel = mapped.Slice(index * texelBytes, texelBytes);
                result[index] = inspection
                    ? MemoryMarshal.Cast<byte, uint>(texel).ToArray()
                    : [texel[2], texel[1], texel[0], texel[3]];
            }

            return result;
        }
        finally
        {
            readback.Unmap(0, new Vortice.Direct3D12.Range(0, 0));
        }
    }

    /// <summary>Preserves the original failure when the cleanup also fails.</summary>
    /// <param name="failure">The failure that is already on its way.</param>
    internal void DisposeAfterFailure(Exception failure)
    {
        try
        {
            Dispose();
        }
        catch (Exception cleanupFailure)
        {
            throw new AggregateException("The Van Buren probe failed and could not be cleaned up.", failure,
                cleanupFailure);
        }
    }

    /// <summary>A clockwise triangle for each surface that covers its whole viewport, with its own texel.</summary>
    private static byte[] Vertices(IReadOnlyList<VanBurenProbeSurface> surfaces)
    {
        var bytes = new List<byte>();
        for (var index = 0; index < surfaces.Count; index++)
        {
            var color = surfaces[index].Color;
            var texel = (index + 0.5f) / surfaces.Count;
            foreach (var (x, y) in ((float, float)[])[(-1, -1), (-1, 3), (3, -1)])
            {
                bytes.AddRange(((float[])
                    [x, y, 0.5f, color.X, color.Y, color.Z, color.W, texel, 0.5f, texel, 0.5f])
                    .SelectMany(BitConverter.GetBytes));
            }
        }

        return [.. bytes];
    }

    /// <summary>Uploads a row of texels and views it as stored bytes, as the view binds the pictures.</summary>
    private void Texture(ID3D12GraphicsCommandList commands, byte[] texels, CpuDescriptorHandle view)
    {
        var texture = Resource(ResourceDescription.Texture2D(Format.R8G8B8A8_UNorm, (uint)(texels.Length / 4), 1, 1, 1),
            ResourceStates.CopyDest, null);
        var footprints = new PlacedSubresourceFootPrint[1];
        _gpu.Device.GetCopyableFootprints(texture.Description, 0, 1, 0, footprints, new uint[1], new ulong[1], out _);
        commands.CopyTextureRegion(new TextureCopyLocation(texture), 0, 0, 0,
            new TextureCopyLocation(Upload(texels), footprints[0]));
        commands.ResourceBarrierTransition(texture, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        _gpu.Device.CreateShaderResourceView(texture, new ShaderResourceViewDescription
        {
            Format = Format.R8G8B8A8_UNorm,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, view);
    }

    private ID3D12Resource Resource(ResourceDescription description, ResourceStates state, ClearValue? clear)
    {
        return Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.DefaultHeapProperties,
            HeapFlags.None, description, state, clear));
    }

    private ID3D12Resource Upload(byte[] bytes)
    {
        var resource = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.UploadHeapProperties,
            HeapFlags.None, ResourceDescription.Buffer((ulong)bytes.Length), ResourceStates.GenericRead));
        var mapped = resource.Map<byte>(0, bytes.Length);
        try
        {
            bytes.CopyTo(mapped);
        }
        finally
        {
            resource.Unmap(0);
        }

        return resource;
    }

    private void VerifyDevice(string operation)
    {
        var reason = _gpu.Device.DeviceRemovedReason;
        if (reason.Success)
        {
            return;
        }

        _gpu.PumpDebugMessages();
        _gpu.LogDeviceRemovedDiagnostics(operation);
        throw new InvalidOperationException($"The Van Buren probe's device was removed after {operation}: {reason}.");
    }

    private T Own<T>(T resource, int stage = 1) where T : IDisposable
    {
        _resources.Add(resource, "Van Buren level probe", stage);
        return resource;
    }
}
