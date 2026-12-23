// SPDX-License-Identifier: 0BSD

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Lifetime;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Owns one bounded native WARP BC6H typed-load dispatch without a renderer, decoder or display conversion.</summary>
internal sealed class Bc6hWarpProbe : IDisposable
{
    private static readonly ConcurrentBag<Bc6hWarpProbe> Unretired = new();
    private readonly RetiredResourceDisposal _resources = new();
    private readonly GpuDevice12 _gpu = null!;
    private readonly GpuCommandRecorder12 _recorder = null!;
    private readonly ShaderPipelineResources _pipelines = null!;
    private readonly ID3D12DescriptorHeap _descriptors = null!;
    private readonly ID3D12Resource _input = null!;
    private readonly ID3D12Resource _upload = null!;
    private readonly ID3D12Resource _output = null!;
    private readonly ID3D12Resource _readback = null!;
    private readonly PlacedSubresourceFootPrint _footprint;
    private readonly int _blockCount;
    private readonly int _outputBytes;
    private readonly uint _descriptorIncrement;
    private bool _retired;
    private bool _captured;

    /// <summary>Builds exactly one or two adjacent blocks and a two-descriptor compute pipeline.</summary>
    /// <param name="blocks">Complete little-endian 16-byte BC6H blocks; no DDS/BA2 reader is involved.</param>
    /// <param name="signed">Selects the typed BC6H SF16 SRV; false selects UF16.</param>
    /// <param name="control">One deliberate shader mutation, or None for pristine native samples.</param>
    internal Bc6hWarpProbe(ReadOnlySpan<byte> blocks, bool signed, Bc6hProbeControl control = Bc6hProbeControl.None)
    {
        if (blocks.Length is not (16 or 32))
        {
            throw new ArgumentException("The native oracle accepts exactly one or two complete blocks.", nameof(blocks));
        }

        _blockCount = blocks.Length / 16;
        _outputBytes = _blockCount * 16 * 16;
        try
        {
            _gpu = Own(GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly)
                ?? throw new InvalidOperationException("WARP did not create the BC6H oracle device."), 5);
            if (!_gpu.IsSoftwareAdapter)
            {
                throw new InvalidOperationException("The oracle did not select WARP.");
            }

            _recorder = Own(new GpuCommandRecorder12(_gpu), 0);
            _pipelines = Own(new ShaderPipelineResources(_gpu.Device, 1), 4);
            _pipelines.Initialize(new VersionedRootSignatureDescription(new RootSignatureDescription1(
                RootSignatureFlags.None,
                new[] { Table(DescriptorRangeType.ShaderResourceView), Table(DescriptorRangeType.UnorderedAccessView) },
                Array.Empty<StaticSamplerDescription>())));
            ShaderSource = MakeShader(_blockCount * 4, control);
            var shader = ShaderProbeCompiler.Compile(ShaderSource, "bc6h-oracle.comp.hlsl", "main", "cs_5_1");
            _pipelines.CreateCompute(0, new ComputePipelineStateDescription
            {
                RootSignature = _pipelines.RootSignature,
                ComputeShader = shader
            });
            _input = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.DefaultHeapProperties,
                HeapFlags.None, ResourceDescription.Texture2D(Format.BC6H_Typeless, checked((uint)(_blockCount * 4)), 4, 1, 1),
                ResourceStates.CopyDest));
            var footprints = new PlacedSubresourceFootPrint[1];
            _gpu.Device.GetCopyableFootprints(_input.Description, 0, 1, 0, footprints, new uint[1], new ulong[1],
                out var uploadBytes);
            _footprint = footprints[0];
            if (uploadBytes > 4096 || _footprint.Offset > uploadBytes || (ulong)blocks.Length > uploadBytes - _footprint.Offset)
            {
                throw new InvalidOperationException("Unexpected upload extent for the bounded BC6H texture.");
            }

            _upload = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.UploadHeapProperties,
                HeapFlags.None, ResourceDescription.Buffer(uploadBytes), ResourceStates.GenericRead));
            var uploaded = _upload.Map<byte>(0, checked((int)uploadBytes));
            try
            {
                uploaded.Clear();
                blocks.CopyTo(uploaded[checked((int)_footprint.Offset)..]); // One block row; padding remains zero.
            }
            finally
            {
                _upload.Unmap(0);
            }

            _output = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.DefaultHeapProperties,
                HeapFlags.None, ResourceDescription.Buffer(checked((ulong)_outputBytes), ResourceFlags.AllowUnorderedAccess),
                ResourceStates.UnorderedAccess));
            _readback = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.ReadbackHeapProperties,
                HeapFlags.None, ResourceDescription.Buffer(checked((ulong)_outputBytes)), ResourceStates.CopyDest));
            _descriptors = Own(_gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(new DescriptorHeapDescription(
                DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 2, DescriptorHeapFlags.ShaderVisible)));
            _descriptorIncrement = _gpu.Device.GetDescriptorHandleIncrementSize(
                DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);
            var format = signed ? Format.BC6H_Sf16 : Format.BC6H_Uf16;
            _gpu.Device.CreateShaderResourceView(_input, new ShaderResourceViewDescription
            {
                Format = format,
                ViewDimension = ShaderResourceViewDimension.Texture2D,
                Shader4ComponentMapping = ShaderComponentMapping.Default,
                Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
            }, _descriptors.GetCPUDescriptorHandleForHeapStart());
            _gpu.Device.CreateUnorderedAccessView(_output, null, new UnorderedAccessViewDescription
            {
                Format = Format.Unknown,
                ViewDimension = UnorderedAccessViewDimension.Buffer,
                Buffer = new BufferUnorderedAccessView { NumElements = checked((uint)(_blockCount * 16)), StructureByteStride = 16 }
            }, new CpuDescriptorHandle(_descriptors.GetCPUDescriptorHandleForHeapStart(), 1, _descriptorIncrement));
            VerifyDevice("initialization");
        }
        catch (Exception failure)
        {
            DisposeAfterFailure(failure);
            throw;
        }
    }

    /// <summary>Gets the exact shader compiled for this observation, including any declared negative control.</summary>
    internal string ShaderSource { get; } = string.Empty;

    /// <summary>Gets the selected WARP device description for the execution receipt.</summary>
    internal string DeviceName => _gpu.DeviceName;

    /// <summary>Submits once, retires the GPU, then copies all native Float32 bit patterns in top-down order.</summary>
    /// <returns>Four Float32 bit patterns per texel, rows top-down and texels left to right across every block.</returns>
    /// <exception cref="InvalidOperationException">The probe was already captured, or the device was removed.</exception>
    internal uint[] Capture()
    {
        if (_captured)
        {
            throw new InvalidOperationException("Each oracle fixture owns exactly one dispatch.");
        }

        _captured = true;
        _recorder.BeginFrame();
        var commands = _recorder.CommandList;
        commands.CopyTextureRegion(new TextureCopyLocation(_input), 0, 0, 0,
            new TextureCopyLocation(_upload, _footprint));
        commands.ResourceBarrierTransition(_input, ResourceStates.CopyDest, ResourceStates.NonPixelShaderResource);
        commands.SetComputeRootSignature(_pipelines.RootSignature);
        commands.SetDescriptorHeaps(1, new[] { _descriptors });
        commands.SetComputeRootDescriptorTable(0, _descriptors.GetGPUDescriptorHandleForHeapStart());
        commands.SetComputeRootDescriptorTable(1,
            new GpuDescriptorHandle(_descriptors.GetGPUDescriptorHandleForHeapStart(), 1, _descriptorIncrement));
        commands.SetPipelineState(_pipelines.GetPipeline(0));
        commands.Dispatch(checked((uint)_blockCount), 1, 1);
        commands.ResourceBarrierTransition(_output, ResourceStates.UnorderedAccess, ResourceStates.CopySource);
        commands.CopyBufferRegion(_readback, 0, _output, 0, checked((ulong)_outputBytes));
        _recorder.EndFrame();
        _recorder.WaitForGpuIdle();
        VerifyDevice("completed Float32 readback");
        var mapped = _readback.Map<byte>(0, _outputBytes);
        try
        {
            return MemoryMarshal.Cast<byte, uint>(mapped).ToArray();
        }
        finally
        {
            _readback.Unmap(0, new Vortice.Direct3D12.Range(0, 0));
        }
    }

    /// <summary>Declares a single shader-visible t0 or u0 range without a sampler or renderer root ABI.</summary>
    /// <param name="type">The one descriptor type this table holds.</param>
    /// <returns>A one-descriptor table at register zero, space zero.</returns>
    private static RootParameter1 Table(DescriptorRangeType type) => new(new RootDescriptorTable1(new DescriptorRange1
    {
        RangeType = type,
        NumDescriptors = 1,
        BaseShaderRegister = 0,
        RegisterSpace = 0,
        OffsetInDescriptorsFromTableStart = 0
    }), ShaderVisibility.All);

    /// <summary>Loads exactly one native texel and preserves its Float32 bits without arithmetic in the pristine route.</summary>
    /// <param name="width">Surface width in texels: four per block.</param>
    /// <param name="control">The declared mutation, or None.</param>
    /// <returns>Complete cs_5_1 HLSL for one 4-by-4 thread group per block.</returns>
    private static string MakeShader(int width, Bc6hProbeControl control)
    {
        var coordinate = control == Bc6hProbeControl.FlipRows ? "int2(id.x, 3 - id.y)" : "int2(id.xy)";
        var mutation = control switch
        {
            Bc6hProbeControl.None or Bc6hProbeControl.FlipRows => string.Empty,
            Bc6hProbeControl.Clamp => "value = saturate(value);",
            Bc6hProbeControl.SwapRedBlue => "value = value.bgra;",
            Bc6hProbeControl.ZeroRgb => "value = float4(0, 0, 0, 1);",
            Bc6hProbeControl.ZeroAlpha => "value.a = 0;",
            _ => throw new ArgumentOutOfRangeException(nameof(control))
        };
        return $$"""
            Texture2D<float4> Input : register(t0);
            RWStructuredBuffer<uint4> Output : register(u0);
            [numthreads(4, 4, 1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 value = Input.Load(int3({{coordinate}}, 0));
                {{mutation}}
                Output[id.y * {{width}} + id.x] = asuint(value);
            }
            """;
    }

    /// <summary>Records device loss at its point of observation rather than accepting unreadable output.</summary>
    /// <param name="operation">The operation that just completed.</param>
    private void VerifyDevice(string operation)
    {
        var reason = _gpu.Device.DeviceRemovedReason;
        if (reason.Success)
        {
            return;
        }

        _gpu.PumpDebugMessages();
        _gpu.LogDeviceRemovedDiagnostics(operation);
        throw new InvalidOperationException($"BC6H oracle device removed after {operation}: {reason}.");
    }

    /// <summary>Registers ownership before any subsequent native initialization can fail.</summary>
    /// <typeparam name="T">Disposable owner type.</typeparam>
    /// <param name="resource">Newly created native owner.</param>
    /// <param name="stage">Release stage after GPU retirement; lower stages release first.</param>
    /// <returns>The registered owner.</returns>
    private T Own<T>(T resource, int stage = 1) where T : IDisposable
    {
        _resources.Add(resource, "BC6H WARP oracle", stage);
        return resource;
    }

    /// <summary>Preserves the original failure if retirement or release also fails.</summary>
    /// <param name="failure">The original construction or capture failure.</param>
    internal void DisposeAfterFailure(Exception failure)
    {
        try
        {
            Dispose();
        }
        catch (Exception cleanupFailure)
        {
            throw new AggregateException("BC6H oracle failed and cleanup could not complete.", failure, cleanupFailure);
        }
    }

    /// <summary>Retires or establishes device removal before releasing buffers, pipeline owners and the device.</summary>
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
                if (_gpu is not null && !_gpu.TryForceDeviceRemoval("bc6h-oracle"))
                {
                    Unretired.Add(this);
                    throw;
                }
            }

            _retired = true;
        }

        _resources.Dispose();
    }
}
