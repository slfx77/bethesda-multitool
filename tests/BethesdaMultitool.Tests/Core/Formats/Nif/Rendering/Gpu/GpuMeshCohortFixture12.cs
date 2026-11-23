using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Builds real mesh/cache ownership with observable releases and no native allocations.</summary>
internal sealed class GpuMeshCohortFixture12 : IDisposable
{
    private readonly GpuDeletionQueue12 _queue = new(2);
    internal ResourceResidencyCache<string, GpuMeshResources12> Cache { get; } = new(16 * 1024 * 1024, 8192);
    internal List<ResourceResidencyEntry<string, GpuMeshResources12>> Entries { get; } = [];
    internal List<ResourceResidencyPin<GpuMeshResources12>> Snapshots { get; } = [];
    internal List<GpuSubmissionProbe12> Releases { get; } = [];

    /// <summary>Publishes one exact cache owner and retains its separate batch snapshot.</summary>
    internal void Add(string key)
    {
        var release = new GpuSubmissionProbe12();
        var resources = GpuMeshResources12.Begin(_queue, _ => release.Dispose(), _ => { });
        resources.AcquireGeometry(() => default);
        resources.Commit();
        var entry = Cache.Reserve(key, 64);
        entry.Attach(resources);
        entry.MarkPrepared();
        entry.PublishPrepared();
        if (!Cache.TryAcquire(key, out var snapshot))
        {
            throw new InvalidOperationException("The fixture did not publish its mesh.");
        }
        Entries.Add(entry);
        Snapshots.Add(snapshot!);
        Releases.Add(release);
    }

    /// <summary>Retains the supplied snapshot subset once, with the same immutable gate used by batch publication.</summary>
    internal GpuMeshResidencyCohort12 Cohort(params int[] indices)
    {
        var cohort = new GpuMeshResidencyCohort12();
        foreach (var index in indices) { cohort.Include(Snapshots[index]); }
        cohort.Seal();
        return cohort;
    }

    /// <summary>Returns all snapshots before explicitly retiring their mesh owners and cleanup queues.</summary>
    public void Dispose()
    {
        foreach (var snapshot in Snapshots) { snapshot.Dispose(); }
        foreach (var entry in Entries) { entry.ReleaseAfterRetirement(); }
        Cache.Dispose();
        _queue.Dispose();
    }
}
