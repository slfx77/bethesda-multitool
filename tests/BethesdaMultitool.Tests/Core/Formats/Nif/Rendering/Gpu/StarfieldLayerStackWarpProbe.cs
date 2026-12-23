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
///     Owns one bounded WARP compute dispatch of a caller-written cs_5_1 probe that reads its inputs from
///     <c>StructuredBuffer&lt;uint&gt; Input : register(t0)</c> and writes float32 bit patterns to
///     <c>RWStructuredBuffer&lt;uint&gt; Output : register(u0)</c>. Built on <see cref="Bc6hWarpProbe" />'s lifetime
///     pattern (device, recorder and pipelines owned by stage, retired before release) with one uploaded input buffer
///     and one UAV.
/// </summary>
/// <remarks>
///     The inputs are uploaded, never written into the shader as literals (review finding S2): with literal inputs the
///     compiler may fold the whole merge to constants, and WARP would then execute none of its arithmetic.
/// </remarks>
internal sealed class StarfieldLayerStackWarpProbe : IDisposable
{
    private static readonly ConcurrentBag<StarfieldLayerStackWarpProbe> Unretired = new();
    private readonly RetiredResourceDisposal _resources = new();
    private readonly GpuDevice12 _gpu = null!;
    private readonly GpuCommandRecorder12 _recorder = null!;
    private readonly ShaderPipelineResources _pipelines = null!;
    private readonly ID3D12DescriptorHeap _descriptors = null!;
    private readonly ID3D12Resource _input = null!;
    private readonly ID3D12Resource _upload = null!;
    private readonly ID3D12Resource _output = null!;
    private readonly ID3D12Resource _readback = null!;
    private readonly int _inputBytes;
    private readonly int _outputBytes;
    private readonly uint _threadGroups;
    private readonly uint _descriptorIncrement;
    private bool _retired;
    private bool _captured;

    /// <summary>Compiles the probe, uploads its inputs and creates the output buffer.</summary>
    /// <param name="shaderSource">Complete cs_5_1 HLSL with entry <c>main</c>.</param>
    /// <param name="inputWords">The 32-bit words the probe reads from t0, in buffer order.</param>
    /// <param name="outputWords">The number of 32-bit words the probe writes.</param>
    /// <param name="threadGroups">The X thread-group count of the one dispatch.</param>
    internal StarfieldLayerStackWarpProbe(
        string shaderSource, ReadOnlySpan<uint> inputWords, int outputWords, int threadGroups)
    {
        if (inputWords.Length is < 1 or > 1_048_576)
        {
            throw new ArgumentOutOfRangeException(nameof(inputWords), inputWords.Length,
                "The probe reads 1 to 1,048,576 words.");
        }

        if (outputWords is < 1 or > 65536)
        {
            throw new ArgumentOutOfRangeException(nameof(outputWords), outputWords, "The probe writes 1 to 65,536 words.");
        }

        if (threadGroups is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(threadGroups), threadGroups,
                "The probe dispatches 1 to 65,535 groups.");
        }

        _inputBytes = inputWords.Length * 4;
        _outputBytes = outputWords * 4;
        _threadGroups = (uint)threadGroups;
        try
        {
            _gpu = Own(GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly)
                ?? throw new InvalidOperationException("WARP did not create the layer-stack probe device."), 5);
            if (!_gpu.IsSoftwareAdapter)
            {
                throw new InvalidOperationException("The layer-stack probe did not select WARP.");
            }

            _recorder = Own(new GpuCommandRecorder12(_gpu), 0);
            _pipelines = Own(new ShaderPipelineResources(_gpu.Device, 1), 4);
            _pipelines.Initialize(new VersionedRootSignatureDescription(new RootSignatureDescription1(
                RootSignatureFlags.None,
                new[] { Table(DescriptorRangeType.ShaderResourceView), Table(DescriptorRangeType.UnorderedAccessView) },
                Array.Empty<StaticSamplerDescription>())));
            var shader = ShaderProbeCompiler.Compile(
                shaderSource, "starfield-layer-stack-probe.comp.hlsl", "main", "cs_5_1");
            _pipelines.CreateCompute(0, new ComputePipelineStateDescription
            {
                RootSignature = _pipelines.RootSignature,
                ComputeShader = shader
            });

            // Buffers are created in COMMON; the copy in Capture promotes the input to COPY_DEST.
            _input = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.DefaultHeapProperties,
                HeapFlags.None, ResourceDescription.Buffer(checked((ulong)_inputBytes)), ResourceStates.Common));
            _upload = Own(_gpu.Device.CreateCommittedResource<ID3D12Resource>(HeapProperties.UploadHeapProperties,
                HeapFlags.None, ResourceDescription.Buffer(checked((ulong)_inputBytes)), ResourceStates.GenericRead));
            var uploaded = _upload.Map<byte>(0, _inputBytes);
            try
            {
                MemoryMarshal.AsBytes(inputWords).CopyTo(uploaded);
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
                DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 2,
                DescriptorHeapFlags.ShaderVisible)));
            _descriptorIncrement = _gpu.Device.GetDescriptorHandleIncrementSize(
                DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);
            _gpu.Device.CreateShaderResourceView(_input, new ShaderResourceViewDescription
            {
                Format = Format.Unknown,
                ViewDimension = ShaderResourceViewDimension.Buffer,
                Shader4ComponentMapping = ShaderComponentMapping.Default,
                Buffer = new BufferShaderResourceView
                {
                    FirstElement = 0,
                    NumElements = checked((uint)inputWords.Length),
                    StructureByteStride = 4,
                    Flags = BufferShaderResourceViewFlags.None
                }
            }, _descriptors.GetCPUDescriptorHandleForHeapStart());
            _gpu.Device.CreateUnorderedAccessView(_output, null, new UnorderedAccessViewDescription
            {
                Format = Format.Unknown,
                ViewDimension = UnorderedAccessViewDimension.Buffer,
                Buffer = new BufferUnorderedAccessView
                {
                    NumElements = checked((uint)outputWords),
                    StructureByteStride = 4
                }
            }, new CpuDescriptorHandle(_descriptors.GetCPUDescriptorHandleForHeapStart(), 1, _descriptorIncrement));
            VerifyDevice("initialization");
        }
        catch (Exception failure)
        {
            DisposeAfterFailure(failure);
            throw;
        }
    }

    /// <summary>Gets the selected WARP device description.</summary>
    internal string DeviceName => _gpu.DeviceName;

    /// <summary>Copies the inputs, submits once, retires the GPU and returns every written word.</summary>
    /// <returns>The probe's output words in buffer order.</returns>
    /// <exception cref="InvalidOperationException">The probe was already captured, or the device was removed.</exception>
    internal uint[] Capture()
    {
        if (_captured)
        {
            throw new InvalidOperationException("Each probe owns exactly one dispatch.");
        }

        _captured = true;
        _recorder.BeginFrame();
        var commands = _recorder.CommandList;
        commands.CopyBufferRegion(_input, 0, _upload, 0, checked((ulong)_inputBytes));
        commands.ResourceBarrierTransition(_input, ResourceStates.CopyDest, ResourceStates.NonPixelShaderResource);
        commands.SetComputeRootSignature(_pipelines.RootSignature);
        commands.SetDescriptorHeaps(1, new[] { _descriptors });
        commands.SetComputeRootDescriptorTable(0, _descriptors.GetGPUDescriptorHandleForHeapStart());
        commands.SetComputeRootDescriptorTable(1,
            new GpuDescriptorHandle(_descriptors.GetGPUDescriptorHandleForHeapStart(), 1, _descriptorIncrement));
        commands.SetPipelineState(_pipelines.GetPipeline(0));
        commands.Dispatch(_threadGroups, 1, 1);
        commands.ResourceBarrierTransition(_output, ResourceStates.UnorderedAccess, ResourceStates.CopySource);
        commands.CopyBufferRegion(_readback, 0, _output, 0, checked((ulong)_outputBytes));
        _recorder.EndFrame();
        _recorder.WaitForGpuIdle();
        VerifyDevice("completed readback");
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

    /// <summary>A single shader-visible t0 or u0 table, space zero.</summary>
    private static RootParameter1 Table(DescriptorRangeType type) => new(new RootDescriptorTable1(new DescriptorRange1
    {
        RangeType = type,
        NumDescriptors = 1,
        BaseShaderRegister = 0,
        RegisterSpace = 0,
        OffsetInDescriptorsFromTableStart = 0
    }), ShaderVisibility.All);

    /// <summary>Records device loss at its point of observation rather than accepting unreadable output.</summary>
    private void VerifyDevice(string operation)
    {
        var reason = _gpu.Device.DeviceRemovedReason;
        if (reason.Success)
        {
            return;
        }

        _gpu.PumpDebugMessages();
        _gpu.LogDeviceRemovedDiagnostics(operation);
        throw new InvalidOperationException($"Layer-stack probe device removed after {operation}: {reason}.");
    }

    /// <summary>Registers ownership before any subsequent native initialization can fail.</summary>
    private T Own<T>(T resource, int stage = 1) where T : IDisposable
    {
        _resources.Add(resource, "Starfield layer-stack WARP probe", stage);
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
            throw new AggregateException("The layer-stack probe failed and cleanup could not complete.", failure,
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
                if (_gpu is not null && !_gpu.TryForceDeviceRemoval("starfield-layer-stack-probe"))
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
