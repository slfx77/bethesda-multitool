using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Retains failed mesh initialization under the recorder's actual submission retirement proof.</summary>
/// <remarks>Registered before native acquisition. Resident entries remain cache-owned; retired entries
/// can release only after every batch, skinner and subsequent recording pin has also returned.</remarks>
internal sealed class GpuMeshCandidateRetirement12(
    ResourceResidencyEntry<string, GpuMeshResources12> entry) : IDisposable
{
    /// <summary>Releases a retired candidate; active pins or native release failures leave the recorder responsible for retry.</summary>
    public void Dispose()
    {
        if (entry.State == ResourceResidencyState.Retiring)
            entry.ReleaseAfterRetirement();
    }
}
