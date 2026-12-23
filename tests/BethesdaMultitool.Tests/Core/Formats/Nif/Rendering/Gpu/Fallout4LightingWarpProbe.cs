using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Lifetime;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Owns one bounded WARP compute dispatch of a kernel that includes fo4_lighting.hlsli (FO4-MATERIALS): one thread
///     writes one float4 per row into a structured buffer, which is read back as Float32 values. No renderer, texture or
///     display conversion is involved. Modeled on <see cref="Bc6hWarpProbe" />.
/// </summary>
internal sealed class Fallout4LightingWarpProbe : IDisposable
{
    private static readonly ConcurrentBag<Fallout4LightingWarpProbe> Unretired = new();
    private readonly RetiredResourceDisposal _resources = new();
    private readonly GpuDevice12 _gpu = null!;
    private readonly GpuCommandRecorder12 _recorder = null!;
    private readonly ShaderPipelineResources _pipelines = null!;
    private readonly ID3D12DescriptorHeap _descriptors = null!;
    private readonly ID3D12Resource _output = null!;
    private readonly ID3D12Resource _readback = null!;
    private readonly int _outputBytes;
    private bool _retired;
    private bool _captured;

    /// <summary>Compiles the kernel (cs_5_1, entry main, embedded includes resolved) and builds its output buffer.</summary>
    /// <param name="shaderSource">Complete HLSL that writes Output[0 .. rows - 1] from one thread.</param>
    /// <param name="rows">The float4 rows the kernel writes.</param>
    internal Fallout4LightingWarpProbe(string shaderSource, int rows)
    {
        if (rows is < 1 or > 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(rows));
        }

        _outputBytes = rows * 16;
        try
        {
            _gpu = Own(GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly)
                ?? throw new InvalidOperationException("WARP did not create the Fallout 4 lighting oracle device."), 5);
            if (!_gpu.IsSoftwareAdapter)
            {
                throw new InvalidOperationException("The oracle did not select WARP.");
            }

            _recorder = Own(new GpuCommandRecorder12(_gpu), 0);
            _pipelines = Own(new ShaderPipelineResources(_gpu.Device, 1), 4);
            _pipelines.Initialize(new VersionedRootSignatureDescription(new RootSignatureDescription1(
                RootSignatureFlags.None,
                new[] { UnorderedAccessTable() },
                Array.Empty<StaticSamplerDescription>())));
            var shader = ShaderProbeCompiler.Compile(shaderSource, "fo4-lighting-oracle.comp.hlsl", "main",
                "cs_5_1");
            _pipelines.CreateCompute(0, new ComputePipelineStateDescription
            {
                RootSignature = _pipelines.RootSignature,
                ComputeShader = shader
            });
            _output = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.DefaultHeapProperties,
                HeapFlags.None, ResourceDescription.Buffer(checked((ulong)_outputBytes), ResourceFlags.AllowUnorderedAccess),
                ResourceStates.UnorderedAccess));
            _readback = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.ReadbackHeapProperties,
                HeapFlags.None, ResourceDescription.Buffer(checked((ulong)_outputBytes)), ResourceStates.CopyDest));
            _descriptors = Own(_gpu.Device.CreateDescriptorHeap<ID3D12DescriptorHeap>(new DescriptorHeapDescription(
                DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 1,
                DescriptorHeapFlags.ShaderVisible)));
            _gpu.Device.CreateUnorderedAccessView(_output, null, new UnorderedAccessViewDescription
            {
                Format = Format.Unknown,
                ViewDimension = UnorderedAccessViewDimension.Buffer,
                Buffer = new BufferUnorderedAccessView { NumElements = checked((uint)rows), StructureByteStride = 16 }
            }, _descriptors.GetCPUDescriptorHandleForHeapStart());
            VerifyDevice("initialization");
        }
        catch (Exception failure)
        {
            DisposeAfterFailure(failure);
            throw;
        }
    }

    /// <summary>Gets the selected WARP device description for the execution receipt.</summary>
    internal string DeviceName => _gpu.DeviceName;

    /// <summary>Submits once, retires the GPU, then copies every Float32 the kernel wrote (four per row).</summary>
    internal float[] Capture()
    {
        if (_captured)
        {
            throw new InvalidOperationException("Each oracle owns exactly one dispatch.");
        }

        _captured = true;
        _recorder.BeginFrame();
        var commands = _recorder.CommandList;
        commands.SetComputeRootSignature(_pipelines.RootSignature);
        commands.SetDescriptorHeaps(1, new[] { _descriptors });
        commands.SetComputeRootDescriptorTable(0, _descriptors.GetGPUDescriptorHandleForHeapStart());
        commands.SetPipelineState(_pipelines.GetPipeline(0));
        commands.Dispatch(1, 1, 1);
        commands.ResourceBarrierTransition(_output, ResourceStates.UnorderedAccess, ResourceStates.CopySource);
        commands.CopyBufferRegion(_readback, 0, _output, 0, checked((ulong)_outputBytes));
        _recorder.EndFrame();
        _recorder.WaitForGpuIdle();
        VerifyDevice("completed Float32 readback");
        var mapped = _readback.Map<byte>(0, _outputBytes);
        try
        {
            return MemoryMarshal.Cast<byte, float>(mapped).ToArray();
        }
        finally
        {
            _readback.Unmap(0, new Vortice.Direct3D12.Range(0, 0));
        }
    }

    /// <summary>One shader-visible u0 range at register zero, space zero.</summary>
    private static RootParameter1 UnorderedAccessTable() => new(new RootDescriptorTable1(new DescriptorRange1
    {
        RangeType = DescriptorRangeType.UnorderedAccessView,
        NumDescriptors = 1,
        BaseShaderRegister = 0,
        RegisterSpace = 0,
        OffsetInDescriptorsFromTableStart = 0
    }), ShaderVisibility.All);

    private void VerifyDevice(string operation)
    {
        var reason = _gpu.Device.DeviceRemovedReason;
        if (reason.Success)
        {
            return;
        }

        _gpu.PumpDebugMessages();
        _gpu.LogDeviceRemovedDiagnostics(operation);
        throw new InvalidOperationException($"Fallout 4 lighting oracle device removed after {operation}: {reason}.");
    }

    private T Own<T>(T resource, int stage = 1) where T : IDisposable
    {
        _resources.Add(resource, "Fallout 4 lighting WARP oracle", stage);
        return resource;
    }

    /// <summary>Preserves the original failure if retirement or release also fails.</summary>
    internal void DisposeAfterFailure(Exception failure)
    {
        try
        {
            Dispose();
        }
        catch (Exception cleanupFailure)
        {
            throw new AggregateException("Fallout 4 lighting oracle failed and cleanup could not complete.", failure,
                cleanupFailure);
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
                if (_gpu is not null && !_gpu.TryForceDeviceRemoval("fo4-lighting-oracle"))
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
