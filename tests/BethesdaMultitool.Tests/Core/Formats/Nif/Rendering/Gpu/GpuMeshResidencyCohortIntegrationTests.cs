using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Checks cohort leases against real headless WARP recording and fence retirement.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuMeshResidencyCohortIntegrationTests
{
    /// <summary>Idle proof for prior submissions does not release the aggregate used by an open recording.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenRecordingKeepsCohortUntilItsOwnAbortOrFence(bool submit)
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var fixture = new GpuMeshCohortFixture12();
        fixture.Add("mesh");
        using var cohort = fixture.Cohort(0);
        recorder.BeginFrame();
        RetainCurrentRecording(recorder, cohort);
        recorder.EndFrame();
        recorder.BeginFrame();
        RetainCurrentRecording(recorder, cohort);
        cohort.Dispose();
        fixture.Snapshots[0].Dispose();
        fixture.Cache.Remove("mesh");
        recorder.WaitForGpuIdle();
        Assert.Equal(1, cohort.BorrowerCount);
        Assert.Throws<InvalidOperationException>(fixture.Entries[0].ReleaseAfterRetirement);
        if (submit)
        {
            recorder.EndFrame();
            Assert.Equal(0, fixture.Releases[0].ReleaseAttempts);
            recorder.WaitForGpuIdle();
        }
        else
        {
            Assert.True(recorder.AbortFrame());
        }
        Assert.Equal(0, cohort.BorrowerCount);
        fixture.Entries[0].ReleaseAfterRetirement();
        Assert.Equal(1, fixture.Releases[0].ReleaseAttempts);
    }

    /// <summary>Transfers ownership before use and cleans up only a rejected registration.</summary>
    private static void RetainCurrentRecording(GpuCommandRecorder12 recorder, GpuMeshResidencyCohort12 cohort)
    {
        GpuMeshRecordingResidency12? pending = new();
        try
        {
            recorder.EnqueueDisposeAfterCurrentFrame(pending);
            var borrowed = pending;
            pending = null;
            borrowed.Retain(cohort);
            borrowed.Retain(cohort);
        }
        finally { pending?.Dispose(); }
    }
}
