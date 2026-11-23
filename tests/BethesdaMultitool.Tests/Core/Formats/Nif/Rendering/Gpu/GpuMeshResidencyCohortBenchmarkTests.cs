using System.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Measures the old per-recording clone path against actual reusable cohort ownership headlessly.</summary>
[Trait("Category", TestCategories.Benchmark)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuMeshResidencyCohortBenchmarkTests(ITestOutputHelper output)
{
    /// <summary>Includes publication construction, three in-flight recordings, and all recording/pin returns.</summary>
    [Theory]
    [InlineData(256)]
    [InlineData(4096)]
    public void RepeatedPublicationRecordings(int meshCount)
    {
        using var fixture = new GpuMeshCohortFixture12();
        for (var index = 0; index < meshCount; index++) { fixture.Add($"mesh-{index}"); }
        const int recordings = 128;
        const int publicationLength = 16;
        Measure(fixture, useCohorts: false, recordings: 16, publicationLength);
        Measure(fixture, useCohorts: true, recordings: 16, publicationLength);
        var before = new (double Milliseconds, long Bytes)[3];
        var after = new (double Milliseconds, long Bytes)[3];
        for (var run = 0; run < before.Length; run++)
        {
            if (run % 2 == 0)
            {
                before[run] = Measure(fixture, false, recordings, publicationLength);
                after[run] = Measure(fixture, true, recordings, publicationLength);
            }
            else
            {
                after[run] = Measure(fixture, true, recordings, publicationLength);
                before[run] = Measure(fixture, false, recordings, publicationLength);
            }
        }
        var beforeBytes = before.Select(result => result.Bytes).Order().ElementAt(1);
        var afterBytes = after.Select(result => result.Bytes).Order().ElementAt(1);
        output.WriteLine($"meshes={meshCount} recordings={recordings} publicationLength={publicationLength} inFlight=3 " +
            $"baselineMs={before.Select(result => result.Milliseconds).Order().ElementAt(1):F3} " +
            $"cohortMs={after.Select(result => result.Milliseconds).Order().ElementAt(1):F3} " +
            $"baselineBytes={beforeBytes} cohortBytes={afterBytes}");
        // Allocation is deterministic ownership work. Timing is advisory and is not an FPS claim.
        Assert.True(afterBytes < beforeBytes / 4, $"Cohort allocated {afterBytes} versus {beforeBytes} bytes.");
        Assert.All(fixture.Releases, release => Assert.Equal(0, release.ReleaseAttempts));
        fixture.Dispose();
        Assert.All(fixture.Releases, release => Assert.Equal(1, release.ReleaseAttempts));
    }

    private static (double Milliseconds, long Bytes) Measure(
        GpuMeshCohortFixture12 fixture, bool useCohorts, int recordings, int publicationLength)
    {
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var started = Stopwatch.GetTimestamp();
        var inFlight = new IDisposable?[3];
        GpuMeshResidencyCohort12? publication = null;
        try
        {
            for (var frame = 0; frame < recordings; frame++)
            {
                var slot = frame % inFlight.Length;
                inFlight[slot]?.Dispose();
                inFlight[slot] = null;
                if (useCohorts)
                {
                    if (frame % publicationLength == 0)
                    {
                        publication?.Dispose();
                        publication = new GpuMeshResidencyCohort12();
                        foreach (var snapshot in fixture.Snapshots) { publication.Include(snapshot); }
                        publication.Seal();
                    }
                    var recording = new GpuMeshRecordingResidency12();
                    inFlight[slot] = recording;
                    recording.Retain(publication!);
                }
                else
                {
                    var pins = new GpuMeshResidencyPins12();
                    inFlight[slot] = pins;
                    foreach (var snapshot in fixture.Snapshots) { pins.Retain(snapshot); }
                }
            }
        }
        finally
        {
            publication?.Dispose();
            foreach (var recording in inFlight) { recording?.Dispose(); }
        }
        return (Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            GC.GetAllocatedBytesForCurrentThread() - allocated);
    }
}
