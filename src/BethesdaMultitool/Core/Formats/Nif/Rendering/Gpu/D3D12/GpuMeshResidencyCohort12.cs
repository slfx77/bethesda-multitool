using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Shares one immutable batch of exact mesh pins across independently retired recordings.</summary>
/// <remarks>The publication owns the initial reference. Recording leases establish no GPU proof;
/// their existing submission owner must return them only after abandonment or fence retirement.</remarks>
internal sealed class GpuMeshResidencyCohort12 : IDisposable
{
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly GpuMeshResidencyPins12 _pins = new();
    private int _borrowers;
    private bool _stopping;
    private bool _ownerReleased;

    internal bool IsSealed { get; private set; }
    internal int Count => _pins.Count;
    internal int BorrowerCount => _borrowers;

    /// <summary>Clones each resource only while assembling this publication's immutable cohort.</summary>
    internal void Include(ResourceResidencyPin<GpuMeshResources12> source)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_stopping, this);
        if (IsSealed) { throw new InvalidOperationException("A recorded mesh cohort is immutable."); }
        _pins.Retain(source);
    }

    /// <summary>Closes mesh admission before any recording may borrow this cohort.</summary>
    internal void Seal()
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_stopping, this);
        IsSealed = true;
    }

    /// <summary>Acquires one aggregate recording lease without cloning or walking its mesh pins.</summary>
    internal GpuMeshResidencyCohortLease12 Acquire()
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_stopping, this);
        if (!IsSealed) { throw new InvalidOperationException("Seal the mesh cohort before recording use."); }
        if (_borrowers == int.MaxValue) { throw new InvalidOperationException("Mesh cohort leases are exhausted."); }
        var lease = new GpuMeshResidencyCohortLease12(this);
        _borrowers++;
        return lease;
    }

    /// <summary>Returns one retired recording, preserving its lease when a final pin return fails.</summary>
    internal void ReleaseBorrow()
    {
        VerifyAccess();
        if (_borrowers <= 0) { throw new InvalidOperationException("The mesh cohort has no recording lease."); }
        if (_borrowers == 1 && _ownerReleased) { _pins.Dispose(); }
        _borrowers--;
    }

    /// <summary>Closes publication ownership; outstanding recordings retain the exact old resources.</summary>
    public void Dispose()
    {
        VerifyAccess();
        _stopping = true;
        if (_ownerReleased) { return; }
        if (_borrowers == 0) { _pins.Dispose(); }
        _ownerReleased = true;
    }

    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("Mesh cohort ownership belongs to its creating thread.");
        }
    }
}
