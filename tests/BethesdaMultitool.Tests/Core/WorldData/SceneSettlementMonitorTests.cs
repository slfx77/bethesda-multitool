using System.Diagnostics;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

public sealed class SceneSettlementMonitorTests
{
    private static readonly long Step = (long)(Stopwatch.Frequency * SceneSettlementMonitor.SampleInterval.TotalSeconds);

    [Fact]
    public void IsSampleDue_FirstSampleAlways_ThenOncePerInterval()
    {
        var monitor = new SceneSettlementMonitor();
        const long start = 1_000_000;

        Assert.True(monitor.IsSampleDue(start));
        monitor.Observe(Census(), 0, start);

        Assert.False(monitor.IsSampleDue(start + Step - 1));
        Assert.True(monitor.IsSampleDue(start + Step));
    }

    [Fact]
    public void Observe_SettlesOnTheCaptureGatesFixpoint_AndReportsTheChangeOnce()
    {
        var monitor = new SceneSettlementMonitor();
        var clean = Census();
        var time = 1_000_000L;

        // The baseline and three equal clean samples are not yet the four comparisons the gate asks for.
        for (var i = 0; i < 4; i++, time += Step)
        {
            Assert.False(monitor.Observe(clean, 0, time));
            Assert.False(monitor.IsSettled);
        }

        Assert.True(monitor.Observe(clean, 0, time));
        Assert.True(monitor.IsSettled);
        Assert.Equal(time, monitor.SettledTimestamp);
        Assert.Equal(4 * SceneSettlementMonitor.SampleInterval.TotalMilliseconds,
            monitor.LastSettleDuration.TotalMilliseconds, 1);

        // Staying settled is not a change.
        Assert.False(monitor.Observe(clean, 0, time + Step));
        Assert.True(monitor.IsSettled);
        Assert.Equal(6, monitor.Samples);
    }

    [Fact]
    public void Observe_PendingWorkClearsTheFlag_AndNamesWhatIsLoading()
    {
        var monitor = new SceneSettlementMonitor();
        var time = 1_000_000L;
        for (var i = 0; i < 5; i++, time += Step)
        {
            monitor.Observe(Census(), 0, time);
        }

        Assert.True(monitor.IsSettled);

        Assert.True(monitor.Observe(Census(queuedDecodes: 7), 0, time));
        Assert.False(monitor.IsSettled);
        Assert.Equal(0, monitor.SettledTimestamp);
        Assert.Contains("QueuedDecodes=7", monitor.UnsettledTerms, StringComparison.Ordinal);
    }

    [Fact]
    public void Observe_MovedDemandClearsTheFlag_EvenWithNothingPending()
    {
        var monitor = new SceneSettlementMonitor();
        var time = 1_000_000L;
        for (var i = 0; i < 5; i++, time += Step)
        {
            monitor.Observe(Census(), 0, time);
        }

        Assert.True(monitor.Observe(Census(referenceInstances: 140), 0, time));
        Assert.False(monitor.IsSettled);
        Assert.Contains("ReferenceInstances 100->140", monitor.UnsettledTerms, StringComparison.Ordinal);
    }

    [Fact]
    public void Observe_FrameCeilingMaintenanceSweep_KeepsASettledScene()
    {
        var monitor = new SceneSettlementMonitor();
        var time = 1_000_000L;
        for (var i = 0; i < 5; i++, time += Step)
        {
            monitor.Observe(Census(), 0, time);
        }

        Assert.False(monitor.Observe(
            Census(referenceBatchBuildInProgress: true),
            CaptureSceneCensus.FrameCeilingBatchBuildTriggerCode,
            time));
        Assert.True(monitor.IsSettled);

        // Any other batch build is unfinished work.
        Assert.True(monitor.Observe(Census(referenceBatchBuildInProgress: true), 1, time + Step));
        Assert.False(monitor.IsSettled);
    }

    [Fact]
    public void Observe_SettleDuration_RunsFromTheFirstUnsettledSample()
    {
        var monitor = new SceneSettlementMonitor();
        var time = 1_000_000L;
        for (var i = 0; i < 5; i++, time += Step)
        {
            monitor.Observe(Census(), 0, time);
        }

        var unsettledAt = time;
        monitor.Observe(Census(queuedDecodes: 1), 0, time);
        time += Step;
        monitor.Observe(Census(queuedDecodes: 1), 0, time);
        for (var i = 0; i < 5; i++)
        {
            time += Step;
            monitor.Observe(Census(), 0, time);
        }

        Assert.True(monitor.IsSettled);
        Assert.Equal(
            Stopwatch.GetElapsedTime(unsettledAt, time).TotalMilliseconds,
            monitor.LastSettleDuration.TotalMilliseconds,
            1);
    }

    private static CaptureSceneCensus Census(
        int referenceInstances = 100,
        int queuedDecodes = 0,
        bool referenceBatchBuildInProgress = false)
    {
        var references = new WorldRenderStats
        {
            ReferenceInstances = referenceInstances,
            ReferenceDrawn = 90,
            ReferenceSubmeshDraws = 300,
            ReferenceMeshMissing = 10,
            ReferenceQueuedDecodes = queuedDecodes,
            ReferenceBatchBuildInProgress = referenceBatchBuildInProgress,
            WaterDraws = 5
        };
        var terrain = new WorldRenderStats { TerrainDraws = 40 };
        return CaptureSceneCensus.From(references, terrain);
    }
}
