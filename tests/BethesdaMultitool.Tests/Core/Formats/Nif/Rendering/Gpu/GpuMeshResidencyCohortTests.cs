using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Slfx77.Multitool.Core.Lifetime;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Checks aggregate recording ownership against actual mesh residency and its retry boundaries.</summary>
public sealed class GpuMeshResidencyCohortTests
{
    /// <summary>Repeated uses share one immutable pin set while independent recordings retire separately.</summary>
    [Fact]
    public void StablePublicationSurvivesEvictionAndCacheClosureUntilLastRecording()
    {
        using var fixture = new GpuMeshCohortFixture12();
        fixture.Add("mesh");
        using var cohort = fixture.Cohort(0, 0);
        using var first = new GpuMeshRecordingResidency12();
        using var second = new GpuMeshRecordingResidency12();
        first.Retain(cohort);
        first.Retain(cohort);
        second.Retain(cohort);
        Assert.Equal(1, first.Count);
        Assert.Equal(1, cohort.Count);
        Assert.Equal(2, cohort.BorrowerCount);
        fixture.Cache.Remove("mesh");
        fixture.Snapshots[0].Dispose();
        Assert.Throws<AggregateException>(fixture.Cache.Dispose);
        cohort.Dispose();
        first.Dispose();
        Assert.Throws<InvalidOperationException>(fixture.Entries[0].ReleaseAfterRetirement);
        Assert.Equal(0, fixture.Releases[0].ReleaseAttempts);
        second.Dispose();
        fixture.Entries[0].ReleaseAfterRetirement();
        Assert.Equal(1, fixture.Releases[0].ReleaseAttempts);
        Assert.Equal(0, cohort.BorrowerCount);
        Assert.Equal(0, cohort.Count);
    }

    /// <summary>Same-key replacements never redirect an old recording to the new resource identity.</summary>
    [Fact]
    public void ReplacementWithinOneRecordingRetainsBothExactCohorts()
    {
        using var fixture = new GpuMeshCohortFixture12();
        fixture.Add("mesh");
        using var old = fixture.Cohort(0);
        using var recording = new GpuMeshRecordingResidency12();
        recording.Retain(old);
        fixture.Add("mesh");
        using var replacement = fixture.Cohort(1);
        recording.Retain(replacement);
        recording.Retain(old);
        Assert.Equal(2, recording.Count);
        Assert.Equal(1, old.BorrowerCount);
        Assert.Equal(1, replacement.BorrowerCount);
        Assert.NotSame(fixture.Snapshots[0].Resource, fixture.Snapshots[1].Resource);
        foreach (var snapshot in fixture.Snapshots) { snapshot.Dispose(); }
        old.Dispose();
        replacement.Dispose();
        foreach (var entry in fixture.Entries) { Assert.Throws<InvalidOperationException>(entry.ReleaseAfterRetirement); }
        recording.Dispose();
        foreach (var entry in fixture.Entries) { entry.ReleaseAfterRetirement(); }
        Assert.All(fixture.Releases, release => Assert.Equal(1, release.ReleaseAttempts));
    }

    /// <summary>A sealed cohort cannot silently acquire new resources, and a closed publication cannot be borrowed.</summary>
    [Fact]
    public void AdmissionIsImmutableAndClosingAnUnusedPublicationReleasesItsPins()
    {
        using var fixture = new GpuMeshCohortFixture12();
        fixture.Add("mesh");
        using var cohort = new GpuMeshResidencyCohort12();
        Assert.Throws<InvalidOperationException>(cohort.Acquire);
        cohort.Include(fixture.Snapshots[0]);
        cohort.Seal();
        Assert.Throws<InvalidOperationException>(() => cohort.Include(fixture.Snapshots[0]));
        fixture.Snapshots[0].Dispose();
        cohort.Dispose();
        Assert.Throws<ObjectDisposedException>(cohort.Acquire);
        fixture.Entries[0].ReleaseAfterRetirement();
        Assert.Equal(1, fixture.Releases[0].ReleaseAttempts);
    }

    /// <summary>Returning the last lease from a cache disposer is rejected without losing its retry owner.</summary>
    [Fact]
    public void FailedFinalPinReturnStaysOwnedByItsRecording()
    {
        using var fixture = new GpuMeshCohortFixture12();
        fixture.Add("held");
        using var cohort = fixture.Cohort(0);
        using var recording = new GpuMeshRecordingResidency12();
        recording.Retain(cohort);
        fixture.Snapshots[0].Dispose();
        cohort.Dispose();
        using var sibling = GpuMeshResources12.CreateForResidency(_ => recording.Dispose(), _ => { });
        sibling.AcquireGeometry(() => default);
        sibling.Commit();
        var entry = fixture.Cache.Reserve("callback", 64);
        entry.Attach(sibling);
        entry.MarkPrepared();
        Assert.Throws<AggregateException>(entry.ReleaseAfterRetirement);
        Assert.Equal(1, recording.Count);
        Assert.Equal(1, cohort.BorrowerCount);
        Assert.Throws<InvalidOperationException>(fixture.Entries[0].ReleaseAfterRetirement);
        recording.Dispose();
        Assert.Equal(0, cohort.BorrowerCount);
        Assert.Equal(0, recording.Count);
        entry.ReleaseAfterRetirement();
        fixture.Entries[0].ReleaseAfterRetirement();
        Assert.Equal(ResourceResidencyState.Released, entry.State);
        Assert.Equal(1, fixture.Releases[0].ReleaseAttempts);
    }

    /// <summary>Wrong-thread lease retirement is rejected before decrementing the last borrow.</summary>
    [Fact]
    public void WrongThreadReturnCanBeRetriedOnTheOwnerThread()
    {
        using var fixture = new GpuMeshCohortFixture12();
        fixture.Add("mesh");
        using var cohort = fixture.Cohort(0);
        using var recording = new GpuMeshRecordingResidency12();
        recording.Retain(cohort);
        cohort.Dispose();
        fixture.Snapshots[0].Dispose();
        Exception? failure = null;
        var worker = new Thread(() => failure = Record.Exception(recording.Dispose));
        worker.Start();
        worker.Join();
        Assert.IsType<InvalidOperationException>(failure);
        Assert.Equal(1, cohort.BorrowerCount);
        Assert.Throws<InvalidOperationException>(fixture.Entries[0].ReleaseAfterRetirement);
        recording.Dispose();
        fixture.Entries[0].ReleaseAfterRetirement();
        Assert.Equal(1, fixture.Releases[0].ReleaseAttempts);
        Assert.Throws<ObjectDisposedException>(() => recording.Retain(cohort));
    }
}
