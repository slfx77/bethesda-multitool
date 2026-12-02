using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Vortice.Direct3D12;

namespace BethesdaMultitool;

/// <summary>
///     The 2D map's top-down overlay hands the water pass its OWN scene depth (sweep item R2), the way the scene
///     capture's legacy route does on the same target class (WorldView3DControl.SceneCapture.cs,
///     TryEnsureCaptureDepthSrv and the read-only-DSV water branch): a persistent bindless slot reserved early beside
///     the live and capture depth slots, an R32_Float view over the target's single-sample MAX-resolved depth on an
///     MSAA target (the multisampled view only when that copy cannot be allocated) or over the depth itself on a 1x
///     target, and the read-only DSV with the depth in DepthRead | PixelShaderResource while the water draws. Each
///     game's water shader then takes its depth branch, the real water column under every pixel, instead of the
///     no-depth proxy.
///     <para>
///         The view is rewritten only when the overlay's target is recreated: an earlier overlay command list may
///         still read the slot, and the capture slot is not shared for the same reason.
///     </para>
/// </summary>
internal sealed class TopDownWaterDepth
{
    private const ResourceStates SampledDepthState =
        ResourceStates.DepthRead | ResourceStates.PixelShaderResource;

    private GpuDescriptorHeapAllocator12.PersistentAllocation? _slot;
    private GpuOffscreenSceneTarget12? _viewTarget;
    private bool _viewUsesResolvedCopy;
    private int _viewSampleCount = 1;
    private bool _depthSampled;

    /// <summary>The sample count the bound view reports to the water shaders (1 on the resolved copy and on 1x).</summary>
    public int SampleCount => _viewSampleCount;

    /// <summary>
    ///     Reserves the slot once, from the heap's early region, beside the live and capture depth slots: rewrites
    ///     into late or recycled slots were seen to read stale content on the GPU (WorldView3DControl.Lifecycle.cs,
    ///     EnsureDepthSrv). The overlay also calls it before its water pass, for a 3D view with no surface yet.
    /// </summary>
    public void Reserve(GpuDescriptorHeapAllocator12 heap)
    {
        ArgumentNullException.ThrowIfNull(heap);
        _slot ??= heap.AllocatePersistent();
    }

    /// <summary>Forgets the slot and its view: the heap that held the slot is being disposed.</summary>
    public void Forget()
    {
        _slot = null;
        _viewTarget = null;
        _viewUsesResolvedCopy = false;
        _viewSampleCount = 1;
        _depthSampled = false;
    }

    /// <summary>
    ///     Makes the slot view <paramref name="target" />'s depth, writing the view only when the target is new.
    ///     False when no slot is reserved; the overlay then draws its water with no depth.
    /// </summary>
    public bool TryPrepare(GpuDevice12 gpu, GpuOffscreenSceneTarget12 target, out uint bindlessIndex)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        ArgumentNullException.ThrowIfNull(target);
        bindlessIndex = uint.MaxValue;
        if (_slot is not { } slot)
        {
            return false;
        }

        if (!ReferenceEquals(_viewTarget, target))
        {
            var useResolved = target.IsMsaa &&
                              target.TryEnsureResolvedDepthResource() &&
                              target.ResolvedDepthResource is not null;
            var depthResource = useResolved ? target.ResolvedDepthResource! : target.DepthResource;
            var msaaView = target.IsMsaa && !useResolved;
            var srvDesc = new ShaderResourceViewDescription
            {
                Format = Vortice.DXGI.Format.R32_Float,
                ViewDimension = msaaView
                    ? ShaderResourceViewDimension.Texture2DMultisampled
                    : ShaderResourceViewDimension.Texture2D,
                Shader4ComponentMapping = ShaderComponentMapping.Default
            };
            if (!msaaView)
            {
                srvDesc.Texture2D = new Texture2DShaderResourceView
                {
                    MipLevels = 1,
                    MostDetailedMip = 0
                };
            }

            gpu.Device.CreateShaderResourceView(depthResource, srvDesc, slot.Cpu);
            _viewTarget = target;
            _viewUsesResolvedCopy = useResolved;
            _viewSampleCount = msaaView ? target.SampleCount : 1;
        }

        bindlessIndex = slot.BindlessIndex;
        return true;
    }

    /// <summary>
    ///     Records the depth hand-over after every opaque depth writer and before the water draw: the MAX resolve
    ///     when the view is the resolved copy, then the read-only DSV and the depth's move to
    ///     DepthRead | PixelShaderResource. False (nothing recorded) when the resolve cannot be recorded; the overlay
    ///     then draws its water with no depth.
    /// </summary>
    public bool TryBeginWaterPass(ID3D12GraphicsCommandList cmd, GpuOffscreenSceneTarget12 target)
    {
        ArgumentNullException.ThrowIfNull(cmd);
        ArgumentNullException.ThrowIfNull(target);
        if (!ReferenceEquals(_viewTarget, target))
        {
            return false;
        }

        if (_viewUsesResolvedCopy && !target.TryRecordDepthMaxResolve(cmd))
        {
            return false;
        }

        target.BindColorReadOnlyDepth(cmd);
        cmd.ResourceBarrierTransition(target.DepthResource, ResourceStates.DepthWrite, SampledDepthState);
        _depthSampled = true;
        return true;
    }

    /// <summary>
    ///     Records the depth's return to DepthWrite and rebinds the writable DSV, for the blended references drawn
    ///     after the water. A no-op when <see cref="TryBeginWaterPass" /> recorded nothing.
    /// </summary>
    public void EndWaterPass(ID3D12GraphicsCommandList cmd, GpuOffscreenSceneTarget12 target)
    {
        ArgumentNullException.ThrowIfNull(cmd);
        ArgumentNullException.ThrowIfNull(target);
        if (!_depthSampled)
        {
            return;
        }

        target.BindColorOnly(cmd);
        cmd.ResourceBarrierTransition(target.DepthResource, SampledDepthState, ResourceStates.DepthWrite);
        _depthSampled = false;
        target.Rebind(cmd);
    }

    /// <summary>
    ///     Returns the target to its documented baseline before the readback, and on a failed pass before its list
    ///     is submitted: the depth to DepthWrite with the writable DSV, the resolved copy to its idle state. Records
    ///     nothing when both are already there.
    /// </summary>
    public void Restore(ID3D12GraphicsCommandList cmd, GpuOffscreenSceneTarget12 target)
    {
        EndWaterPass(cmd, target);
        target.RestoreResolvedDepth(cmd);
    }
}
