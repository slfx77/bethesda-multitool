using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Owns one committed geometry block and its optional mapping until native release succeeds.</summary>
/// <remarks>Attach this initially empty owner to Shared residency before initialization. Disposal requires
/// caller-proven retirement of every allocation and recorded copy; a failed release remains retryable.</remarks>
internal sealed unsafe class GpuGeometryBlock12 : IDisposable
{
    private ID3D12Resource? _resource;
    private bool _mapped;

    /// <summary>Gets the initialized native block without transferring ownership.</summary>
    internal ID3D12Resource Resource => _resource
        ?? throw new InvalidOperationException("The geometry block has no native backing.");

    /// <summary>Gets the persistent CPU mapping for UPLOAD backing, or zero for DEFAULT backing.</summary>
    internal IntPtr MappedPointer { get; private set; }

    /// <summary>Creates and optionally maps a block after its complete physical charge has been reserved.</summary>
    /// <param name="device">Creating render thread's device.</param>
    /// <param name="description">Description used to measure the reserved allocation size.</param>
    /// <param name="backingMode">UPLOAD maps persistently; DEFAULT starts in COMMON for recorded copies.</param>
    /// <exception cref="InvalidOperationException">This owner already holds native backing.</exception>
    internal void Initialize(ID3D12Device device, ResourceDescription description, GpuGeometryArenaBackingMode backingMode)
    {
        if (_resource is not null) throw new InvalidOperationException("Geometry backing is already initialized.");
        var upload = backingMode == GpuGeometryArenaBackingMode.UploadHeap;
        _resource = device.CreateCommittedResource<ID3D12Resource>(
            upload ? HeapProperties.UploadHeapProperties : HeapProperties.DefaultHeapProperties,
            HeapFlags.None, description, upload ? ResourceStates.GenericRead : ResourceStates.Common);
        if (!upload) return;
        void* mapped = null;
        _resource.Map(0, &mapped).CheckError();
        _mapped = true;
        MappedPointer = (IntPtr)mapped;
    }

    /// <summary>Unmaps and releases once, preserving the owner and unfinished step when a native call fails.</summary>
    public void Dispose()
    {
        if (_resource is null) return;
        if (_mapped)
        {
            _resource.Unmap(0);
            _mapped = false;
            MappedPointer = IntPtr.Zero;
        }
        _resource.Dispose();
        _resource = null;
    }
}
