namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Reserves Shared retirement ownership before Execute without prematurely owning the caller's lifetime.</summary>
/// <remarks>Used only on the recorder's creating thread. The holder is admitted before native execution;
/// uncertain execution then transfers ownership without allocating bookkeeping. Successful or definitely
/// unsubmitted work clears the borrowed reference and leaves disposal with the original caller.</remarks>
internal sealed class GpuConditionalSubmissionLifetime12(IDisposable resource) : IDisposable
{
    private IDisposable? _resource = resource;
    private bool _ownsResource;

    /// <summary>Transfers the already-registered caller lifetime after execution becomes uncertain.</summary>
    internal void TakeOwnership() => _ownsResource = true;

    /// <summary>Ends the temporary borrow after success or definite abandonment without releasing the resource.</summary>
    internal void KeepCallerOwnership() => _resource = null;

    /// <summary>Releases an owned uncertain lifetime only after caller-proven retirement, retaining failed release for retry.</summary>
    public void Dispose()
    {
        if (!_ownsResource) { return; }
        _resource?.Dispose();
        _resource = null;
    }
}
