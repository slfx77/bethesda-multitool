using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Retains each published cohort once for one recording, including mid-recording replacements.</summary>
internal sealed class GpuMeshRecordingResidency12 : IDisposable
{
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly HashSet<GpuMeshResidencyCohort12> _cohorts = new(ReferenceEqualityComparer.Instance);
    private readonly RetiredResourceDisposal _leases = new();
    private bool _disposed;

    internal int Count => _cohorts.Count;

    /// <summary>Acquires an aggregate lease after this collection is registered with its recording owner.</summary>
    internal void Retain(GpuMeshResidencyCohort12 cohort)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_cohorts.Contains(cohort)) { return; }
        _cohorts.EnsureCapacity(_cohorts.Count + 1);
        GpuMeshResidencyCohortLease12? lease = cohort.Acquire();
        try
        {
            _leases.Add(lease, "recorded mesh cohort");
            lease = null;
        }
        finally { lease?.Dispose(); }
        _cohorts.Add(cohort);
    }

    /// <summary>Returns independently retired leases, retaining failures for the recorder's next retry.</summary>
    public void Dispose()
    {
        VerifyAccess();
        _disposed = true;
        _leases.Dispose();
        _cohorts.Clear();
    }

    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("Recorded mesh cohorts belong to their creating thread.");
        }
    }
}
