using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using ShaderResourceViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Owns one bounded WARP draw of the Fallout 76 grids' REAL pixel program (FO76-GROUND-SEAMS D5): the production
///     color pipeline state (<c>TerrainPipelineFactory12.BuildColorPair</c>: the grids' rasterizer, reversed-Z depth,
///     opaque blend and the scene's sample count) with a test vertex program that emits the pixel program's input from
///     <c>SV_VertexID</c> alone, from a table of screen quads. Level 0 owns the file-sample window [64, 96) on both
///     axes; level 1 draws after it in the same draw. The color target is resolved to one sample and read back as
///     floats: a pixel's resolved alpha is its covered fraction (the clear is (0, 0, 0, 0)). Modeled on
///     <see cref="TerrainPipelineGpuFixture" /> (device, world root, family, bindings, readback) and the Fallout 4
///     lighting WARP probe (ownership, device checks, retirement before release).
/// </summary>
internal sealed class TerrainClipmapCoverageWarpProbe : IDisposable
{
    /// <summary>The target's side in pixels.</summary>
    internal const int Size = 64;

    /// <summary>File sample = target pixel coordinate + this, on both axes (y down the target).</summary>
    internal const float FileSampleOffset = 47.5625f;

    /// <summary>Level 0's window in file samples: its first texel (64) and patches a side (2: 32 texels).</summary>
    internal const int WindowFirstSample = 64;

    /// <summary>Level 0's patches a side: 2, so its window ends at file sample 96.</summary>
    internal const int WindowPatches = 2;

    private const string VertexSourceName = "clipmap-coverage-test.vert.hlsl";

    private static readonly ConcurrentBag<TerrainClipmapCoverageWarpProbe> Unretired = new();

    // Every owned object is a field released by a direct call in Dispose (views and resources before the family, the
    // root and the device); the pipeline is the family's and is fetched from it, never held.
    private readonly GpuDevice12 _gpu = null!;
    private readonly GpuCommandRecorder12 _recorder = null!;
    private readonly GpuRootSignature12 _root = null!;
    private readonly ShaderPipelineResources _family = null!;
    private readonly ID3D12Resource _color = null!;
    private readonly ID3D12Resource _depth = null!;
    private readonly ID3D12Resource? _resolved;
    private readonly ID3D12Resource _readback = null!;
    private readonly ID3D12Resource _frame = null!;
    private readonly ID3D12Resource _block = null!;
    private readonly ID3D12Resource _atmosphere = null!;
    private readonly ID3D12Resource _zeros = null!;
    private readonly ID3D12DescriptorHeap _textures = null!;
    private readonly ID3D12DescriptorHeap _renderTargets = null!;
    private readonly ID3D12DescriptorHeap _depthViews = null!;
    private readonly Format _colorFormat;
    private readonly PlacedSubresourceFootPrint _footprint;
    private readonly ulong _readbackBytes;
    private readonly uint _vertexCount;
    private bool _retired;
    private bool _released;
    private bool _captured;

    /// <summary>Creates the WARP device, the production pipeline pair, the targets and the per-draw block.</summary>
    /// <param name="requestedSampleCount">The scene sample count to request: 1 or 4.</param>
    /// <param name="quads">
    ///     Screen quads in target pixels (y down), drawn in order, each counter-clockwise on screen, with its level
    ///     (0 or 1).
    /// </param>
    /// <param name="levelOneFinerLink">The link written as level 1's <c>uLevelLinks.x</c>: 0, or -1 for none.</param>
    internal TerrainClipmapCoverageWarpProbe(int requestedSampleCount,
        (float X0, float Y0, float X1, float Y1, int Level)[] quads, int levelOneFinerLink)
    {
        ArgumentNullException.ThrowIfNull(quads);
        if (quads.Length is < 1 or > 16)
        {
            throw new ArgumentOutOfRangeException(nameof(quads));
        }

        _vertexCount = checked((uint)quads.Length * 6);
        try
        {
            _gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly,
                    requestedSceneSampleCount: requestedSampleCount)
                ?? throw new InvalidOperationException("WARP did not create the grid coverage test device.");
            _recorder = new GpuCommandRecorder12(_gpu);
            _root = GpuRootSignature12.Create(_gpu);
            _family = _root.CreatePipelineResources(2);
            var vertexProgram = ShaderProbeCompiler.Compile(VertexSource(quads), VertexSourceName, "main",
                "vs_5_1");

            // The color pipeline lands in slot 0 of the family (the mirror twin in slot 1); Capture fetches it there.
            _ = TerrainPipelineFactory12.BuildColorPair(_gpu, _family, 0, vertexProgram,
                TerrainPipelineFactory12.GetClipmapPixelShader(),
                new InputLayoutDescription(Array.Empty<InputElementDescription>()));
            VerifyDevice("pipeline creation");

            _colorFormat = GpuSceneFormats.SceneColor;
            var samples = (uint)_gpu.SceneSampleCount;
            _color = _gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.DefaultHeapProperties,
                HeapFlags.None, ResourceDescription.Texture2D(_colorFormat, Size, Size, 1, 1, samples, 0,
                    ResourceFlags.AllowRenderTarget), ResourceStates.RenderTarget,
                new ClearValue(_colorFormat, new Color4(0f, 0f, 0f, 0f)));
            _depth = _gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.DefaultHeapProperties,
                HeapFlags.None, ResourceDescription.Texture2D(Format.D32_Float, Size, Size, 1, 1, samples, 0,
                    ResourceFlags.AllowDepthStencil), ResourceStates.DepthWrite,
                new ClearValue(Format.D32_Float, new DepthStencilValue(0f)));
            if (samples > 1)
            {
                _resolved = _gpu.Device.CreateCommittedResource<ID3D12Resource>(
                    HeapProperties.DefaultHeapProperties, HeapFlags.None,
                    ResourceDescription.Texture2D(_colorFormat, Size, Size, 1, 1), ResourceStates.ResolveDest);
            }

            var footprints = new PlacedSubresourceFootPrint[1];
            _gpu.Device.GetCopyableFootprints(ResourceDescription.Texture2D(_colorFormat, Size, Size, 1, 1), 0, 1, 0,
                footprints, new uint[1], new ulong[1], out _readbackBytes);
            _footprint = footprints[0];
            _readback = _gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.ReadbackHeapProperties,
                HeapFlags.None, ResourceDescription.Buffer(_readbackBytes), ResourceStates.CopyDest);

            _renderTargets = _gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(
                new DescriptorHeapDescription(DescriptorHeapType.RenderTargetView, 1));
            _gpu.Device.CreateRenderTargetView(_color, null, _renderTargets.GetCPUDescriptorHandleForHeapStart());
            _depthViews = _gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(
                new DescriptorHeapDescription(DescriptorHeapType.DepthStencilView, 1));
            _gpu.Device.CreateDepthStencilView(_depth, new DepthStencilViewDescription
            {
                Format = Format.D32_Float,
                ViewDimension = samples > 1
                    ? DepthStencilViewDimension.Texture2DMultisampled
                    : DepthStencilViewDimension.Texture2D
            }, _depthViews.GetCPUDescriptorHandleForHeapStart());
            _textures = _gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(new DescriptorHeapDescription(
                DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 1,
                DescriptorHeapFlags.ShaderVisible));
            _gpu.Device.CreateShaderResourceView(null, new ShaderResourceViewDescription
            {
                Format = Format.R8G8B8A8_UNorm,
                ViewDimension = ShaderResourceViewDimension.Texture2D,
                Shader4ComponentMapping = ShaderComponentMapping.Default,
                Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
            }, _textures.GetCPUDescriptorHandleForHeapStart());
            VerifyDevice("targets and descriptors");

            _frame = Upload<Matrix4x4>([Matrix4x4.Identity], 256);
            _block = Upload<byte>(DrawBlock(levelOneFinerLink), 1536);
            _atmosphere = Upload<Vector4>(new Vector4[AtmosphereConstantBufferLayout.Float4Count], 1024);
            _zeros = Upload<byte>(new byte[256]);
        }
        catch (Exception failure)
        {
            DisposeAfterFailure(failure);
            throw;
        }
    }

    /// <summary>Gets the device's scene sample count (the targets' and the pipeline's).</summary>
    internal int SampleCount => _gpu.SceneSampleCount;

    /// <summary>Gets whether the device is the WARP software adapter.</summary>
    internal bool IsSoftwareAdapter => _gpu.IsSoftwareAdapter;

    /// <summary>
    ///     Draws every quad in ONE draw (levels in table order, as the real draw orders levels 0 to 4), resolves, and
    ///     reads back the 64 x 64 pixels as RGBA floats, row 0 first.
    /// </summary>
    /// <returns>Four floats a pixel: red, green, blue and the resolved coverage alpha.</returns>
    internal float[] Capture()
    {
        if (_captured)
        {
            throw new InvalidOperationException("Each probe owns exactly one draw.");
        }

        _captured = true;
        _recorder.BeginFrame();
        var commands = _recorder.CommandList;
        var renderTarget = _renderTargets.GetCPUDescriptorHandleForHeapStart();
        var depthView = _depthViews.GetCPUDescriptorHandleForHeapStart();
        commands.OMSetRenderTargets(renderTarget, depthView);
        commands.ClearRenderTargetView(renderTarget, new Color4(0f, 0f, 0f, 0f));
        commands.ClearDepthStencilView(depthView, ClearFlags.Depth, 0f, 0);
        commands.RSSetViewport(new Viewport(0, 0, Size, Size, 0f, 1f));
        commands.RSSetScissorRect(Size, Size);

        // The bindings DrawPass makes (TerrainClipmapRenderer12), plus the pixel program's b3, t9 and t10.
        commands.SetGraphicsRootSignature(_root.RootSignature);
        commands.SetDescriptorHeaps(1, new[] { _textures });
        commands.SetPipelineState(_family.GetPipeline(0));
        commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, _frame.GPUVirtualAddress);
        commands.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, _block.GPUVirtualAddress);
        commands.SetGraphicsRootShaderResourceView((uint)GpuRootSignature12.Slots.ReferenceInstanceSrv,
            _zeros.GPUVirtualAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(commands, _textures.GetGPUDescriptorHandleForHeapStart());
        commands.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.AtmosphereCbv,
            _atmosphere.GPUVirtualAddress);
        commands.SetGraphicsRootShaderResourceView(GpuRootSignature12.Slots.PointLightsSrv, _zeros.GPUVirtualAddress);
        commands.SetGraphicsRootShaderResourceView(GpuRootSignature12.Slots.PointLightTilesSrv,
            _zeros.GPUVirtualAddress);
        commands.DrawInstanced(_vertexCount, 1, 0, 0);

        if (_resolved is not null)
        {
            commands.ResourceBarrierTransition(_color, ResourceStates.RenderTarget, ResourceStates.ResolveSource);
            commands.ResolveSubresource(_resolved, 0, _color, 0, _colorFormat);
            commands.ResourceBarrierTransition(_resolved, ResourceStates.ResolveDest, ResourceStates.CopySource);
            commands.CopyTextureRegion(new TextureCopyLocation(_readback, _footprint), 0, 0, 0,
                new TextureCopyLocation(_resolved));
        }
        else
        {
            commands.ResourceBarrierTransition(_color, ResourceStates.RenderTarget, ResourceStates.CopySource);
            commands.CopyTextureRegion(new TextureCopyLocation(_readback, _footprint), 0, 0, 0,
                new TextureCopyLocation(_color));
        }

        _recorder.EndFrame();
        _recorder.WaitForGpuIdle();
        VerifyDevice("completed grid coverage draw");
        return ReadPixels();
    }

    /// <summary>
    ///     Retires or establishes device removal, then releases each owned field once, by a direct call: the descriptor
    ///     heaps, the buffers and textures, the recorder, the pipeline family, the root and last the device. A field
    ///     a failed constructor never assigned is null and skipped. A second call does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_released)
        {
            return;
        }

        if (!_retired)
        {
            try
            {
                _recorder?.AbortFrame();
                _recorder?.WaitForGpuIdle();
            }
            catch
            {
                if (_gpu is not null && !_gpu.TryForceDeviceRemoval("grid-coverage-probe"))
                {
                    Unretired.Add(this);
                    throw;
                }
            }

            _retired = true;
        }

        _released = true;
        _textures?.Dispose();
        _renderTargets?.Dispose();
        _depthViews?.Dispose();
        _zeros?.Dispose();
        _atmosphere?.Dispose();
        _block?.Dispose();
        _frame?.Dispose();
        _readback?.Dispose();
        _resolved?.Dispose();
        _depth?.Dispose();
        _color?.Dispose();
        _recorder?.Dispose();
        _family?.Dispose();
        _root?.Dispose();
        _gpu?.Dispose();
    }

    /// <summary>Preserves the original failure if retirement or release also fails.</summary>
    /// <param name="failure">The failure already being propagated.</param>
    internal void DisposeAfterFailure(Exception failure)
    {
        try
        {
            Dispose();
        }
        catch (Exception cleanupFailure)
        {
            throw new AggregateException("Grid coverage probe failed and cleanup could not complete.", failure,
                cleanupFailure);
        }
    }

    /// <summary>
    ///     The per-draw block through the production writer: level 0's window at texel (64, 64), two patches a side;
    ///     level 1 drawn with the given finer link; levels 2 to 4 not drawn; no land textures (the color is white), no
    ///     texture slots.
    /// </summary>
    /// <param name="levelOneFinerLink">Level 1's <c>uLevelLinks.x</c>.</param>
    /// <returns>The block's bytes.</returns>
    private static byte[] DrawBlock(int levelOneFinerLink)
    {
        var levels = new TerrainClipmapLevelConstants[TerrainClipmapLayout.LevelCount];
        levels[0] = new TerrainClipmapLevelConstants(0f, 0f, 32f, WindowFirstSample, WindowFirstSample,
            WindowPatches, 1, -1, true, 0, 0, 0, 0);
        levels[1] = new TerrainClipmapLevelConstants(0f, 0f, 64f, 0, 0, TerrainClipmapLayout.PatchesPerSide, -1,
            levelOneFinerLink, true, 0, 0, 0, 0);
        for (var level = 2; level < levels.Length; level++)
        {
            levels[level] = new TerrainClipmapLevelConstants(0f, 0f, 0f, 0, 0, 0, -1, -1, false, 0, 0, 0, 0);
        }

        var world = new TerrainClipmapDrawWorld(0f, 1f, 1f / 512f, false, 0, 0, 1, 1, 0, 0, 0, 0);
        var block = new byte[TerrainPipelineFactory12.ClipmapDrawConstantsBytes];
        TerrainPipelineFactory12.WriteClipmapDrawConstants(block, levels, world, ReadOnlySpan<uint>.Empty);
        return block;
    }

    /// <summary>
    ///     A vertex program that emits the grids' pixel input exactly (SV_Position, TEXCOORD0 normal, TEXCOORD1 texel,
    ///     TEXCOORD2 position, TEXCOORD3 level without interpolation) from SV_VertexID: six vertices a quad, two
    ///     triangles counter-clockwise on screen, z 0.5 and w 1 (orthographic: vTexel is affine on screen). Level 0
    ///     faces up (shade 0.4 + 0.6 x 0.816), level 1 down (shade 0.4).
    /// </summary>
    /// <param name="quads">The quads, in draw order.</param>
    /// <returns>The HLSL source.</returns>
    private static string VertexSource((float X0, float Y0, float X1, float Y1, int Level)[] quads)
    {
        var table = new StringBuilder();
        var levels = new StringBuilder();
        for (var i = 0; i < quads.Length; i++)
        {
            var (x0, y0, x1, y1, level) = quads[i];
            var separator = i + 1 < quads.Length ? "," : string.Empty;
            table.Append(CultureInfo.InvariantCulture,
                $"    float4({Hlsl(x0)}, {Hlsl(y0)}, {Hlsl(x1)}, {Hlsl(y1)}){separator}\n");
            levels.Append(CultureInfo.InvariantCulture, $"    {level}u{separator}\n");
        }

        return string.Create(CultureInfo.InvariantCulture, $$"""
            struct VSOutput
            {
                float4 Position : SV_Position;
                float3 vWorldNormal : TEXCOORD0;
                float2 vTexel : TEXCOORD1;
                float3 vWorldPos : TEXCOORD2;
                nointerpolation uint vLevel : TEXCOORD3;
            };

            // x0, y0, x1, y1 in target pixels, y down.
            static const float4 kQuads[{{quads.Length}}] =
            {
            {{table}}
            };

            static const uint kQuadLevels[{{quads.Length}}] =
            {
            {{levels}}
            };

            // Corner (0: x0 or y0, 1: x1 or y1) of each of a quad's six vertices: bottom-left, bottom-right, top-left;
            // top-left, bottom-right, top-right (counter-clockwise on screen).
            static const uint2 kCorners[6] =
            {
                uint2(0u, 1u),
                uint2(1u, 1u),
                uint2(0u, 0u),
                uint2(0u, 0u),
                uint2(1u, 1u),
                uint2(1u, 0u)
            };

            VSOutput main(uint vertexId : SV_VertexID)
            {
                uint quadIndex = vertexId / 6u;
                uint2 corner = kCorners[vertexId % 6u];
                float4 quad = kQuads[quadIndex];
                uint level = kQuadLevels[quadIndex];
                float2 pixel = float2(corner.x == 0u ? quad.x : quad.z, corner.y == 0u ? quad.y : quad.w);
                float2 fileSamples = pixel + {{Hlsl(FileSampleOffset)}};

                VSOutput o;
                o.Position = float4(pixel.x * (2.0 / {{Size}}.0) - 1.0, 1.0 - pixel.y * (2.0 / {{Size}}.0), 0.5, 1.0);
                o.vWorldNormal = level == 0u ? float3(0.0, 0.0, 1.0) : float3(0.0, 0.0, -1.0);
                o.vTexel = fileSamples / (float)(1u << level);
                o.vWorldPos = float3(fileSamples, 0.0);
                o.vLevel = level;
                return o;
            }
            """);
    }

    private static string Hlsl(float value)
    {
        return value.ToString("0.0###", CultureInfo.InvariantCulture);
    }

    /// <summary>Maps the fenced readback and converts each texel to four floats.</summary>
    /// <returns>Four floats a pixel, row 0 first.</returns>
    private float[] ReadPixels()
    {
        var pixels = new float[Size * Size * 4];
        var halfFloat = _colorFormat == Format.R16G16B16A16_Float;
        if (!halfFloat && _colorFormat != Format.B8G8R8A8_UNorm)
        {
            throw new InvalidOperationException($"Unexpected scene color format {_colorFormat}.");
        }

        var rowPitch = (int)_footprint.Footprint.RowPitch;
        var offset = checked((int)_footprint.Offset);
        var mapped = _readback.Map<byte>(0, checked((int)_readbackBytes));
        try
        {
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    var at = (y * Size + x) * 4;
                    if (halfFloat)
                    {
                        var texel = mapped.Slice(offset + y * rowPitch + x * 8, 8);
                        for (var channel = 0; channel < 4; channel++)
                        {
                            pixels[at + channel] = (float)BinaryPrimitives.ReadHalfLittleEndian(texel[(channel * 2)..]);
                        }
                    }
                    else
                    {
                        var texel = mapped.Slice(offset + y * rowPitch + x * 4, 4);
                        pixels[at] = texel[2] / 255f;
                        pixels[at + 1] = texel[1] / 255f;
                        pixels[at + 2] = texel[0] / 255f;
                        pixels[at + 3] = texel[3] / 255f;
                    }
                }
            }
        }
        finally
        {
            _readback.Unmap(0, new Vortice.Direct3D12.Range(0, 0));
        }

        return pixels;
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
        throw new InvalidOperationException($"Grid coverage probe device removed after {operation}: {reason}.");
    }

    private ID3D12Resource Upload<T>(ReadOnlySpan<T> data, int minimumBytes = 0) where T : unmanaged
    {
        var bytes = MemoryMarshal.AsBytes(data);
        var size = Math.Max(bytes.Length, minimumBytes);
        var resource = _gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.UploadHeapProperties,
            HeapFlags.None, ResourceDescription.Buffer(checked((ulong)size)), ResourceStates.GenericRead);
        try
        {
            var mapped = resource.Map<byte>(0, size);
            try
            {
                mapped.Clear();
                bytes.CopyTo(mapped);
            }
            finally
            {
                resource.Unmap(0);
            }
        }
        catch
        {
            // Not yet a field: released here, so a failed upload leaks nothing.
            resource.Dispose();
            throw;
        }

        return resource;
    }
}
