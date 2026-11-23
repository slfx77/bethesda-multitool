using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Returns exactly one cohort reference after its recording's independent retirement proof.</summary>
internal sealed class GpuMeshResidencyCohortLease12(GpuMeshResidencyCohort12 owner) : IDisposable
{
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
        Justification = "This is a borrowed reference returned through ReleaseBorrow; Dispose closes publication ownership.")]
    private GpuMeshResidencyCohort12? _owner = owner;

    /// <summary>Leaves a failed final return attached to this lease for the submission owner's retry.</summary>
    public void Dispose()
    {
        _owner?.ReleaseBorrow();
        _owner = null;
    }
}
