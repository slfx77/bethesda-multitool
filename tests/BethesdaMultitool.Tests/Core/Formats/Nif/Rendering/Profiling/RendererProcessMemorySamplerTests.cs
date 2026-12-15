using System.Diagnostics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     The process-memory fields the renderer-profiler trace adds to every <c>frame-aggregate</c> and
///     <c>profile-window</c> event, and the sampler that reads them.
/// </summary>
public sealed class RendererProcessMemorySamplerTests
{
    [Fact]
    public void AddTo_WritesEveryCounterUnderItsTraceName()
    {
        var sample = new RendererProcessMemorySample(
            PrivateBytes: 11L,
            WorkingSetBytes: 22L,
            PeakWorkingSetBytes: 33L,
            PeakPagefileBytes: 44L,
            ManagedHeapBytes: 55L,
            ManagedCommittedBytes: 77L,
            SampleMicroseconds: 66.5,
            Source: "GetProcessMemoryInfo",
            Error: null);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal) { ["frame"] = 7L };

        sample.AddTo(fields);

        Assert.Equal(7L, fields["frame"]);
        Assert.Equal(11L, fields["processPrivateBytes"]);
        Assert.Equal(22L, fields["processWorkingSetBytes"]);
        Assert.Equal(33L, fields["processPeakWorkingSetBytes"]);
        Assert.Equal(44L, fields["processPeakPagefileBytes"]);
        Assert.Equal(55L, fields["managedHeapBytes"]);
        Assert.Equal(77L, fields["managedCommittedBytes"]);
        Assert.Equal(66.5, (double)fields["processMemorySampleMicroseconds"]!, 6);
        Assert.Equal("GetProcessMemoryInfo", fields["processMemorySource"]);
        Assert.False(fields.ContainsKey("processMemoryError"));
        Assert.Equal(9, fields.Count);
    }

    [Fact]
    public void AddTo_RefusedReading_WritesNullCountersAndTheError()
    {
        var sample = new RendererProcessMemorySample(
            null, null, null, null, 55L, 77L, 3.25, null, "InvalidOperationException: process has exited");
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);

        sample.AddTo(fields);

        Assert.Null(fields["processPrivateBytes"]);
        Assert.Null(fields["processWorkingSetBytes"]);
        Assert.Null(fields["processPeakWorkingSetBytes"]);
        Assert.Null(fields["processPeakPagefileBytes"]);
        Assert.Null(fields["processMemorySource"]);
        Assert.Equal(55L, fields["managedHeapBytes"]);
        Assert.Equal("InvalidOperationException: process has exited", fields["processMemoryError"]);

        using var document = JsonDocument.Parse(RendererProfilerTraceJson.Serialize(fields));
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("processPrivateBytes").ValueKind);
        Assert.Equal(55, document.RootElement.GetProperty("managedHeapBytes").GetInt64());
    }

    [Fact]
    public void Sample_ReadsThisProcess()
    {
        var sample = RendererProcessMemorySampler.Sample();

        Assert.Null(sample.Error);
        Assert.NotNull(sample.Source);
        Assert.True(sample.WorkingSetBytes > 0, $"working set {sample.WorkingSetBytes}");
        Assert.True(sample.PeakWorkingSetBytes >= sample.WorkingSetBytes,
            $"peak working set {sample.PeakWorkingSetBytes} below working set {sample.WorkingSetBytes}");
        Assert.True(sample.ManagedHeapBytes > 0, $"managed heap {sample.ManagedHeapBytes}");
        Assert.True(sample.SampleMicroseconds >= 0d, $"sample cost {sample.SampleMicroseconds}");
    }

    /// <summary>
    ///     The Windows read must report the counters <see cref="Process" /> reports. The two lifetime peaks can only
    ///     grow, so a <see cref="Process" /> reading taken before the sample bounds it from below and one taken after
    ///     bounds it from above, whatever else the test process allocates meanwhile. A sampler that read the wrong
    ///     field, or the current value in place of the peak, falls outside the bracket.
    /// </summary>
    [Fact]
    public void Sample_OnWindows_ReadsTheCountersProcessReports()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The GetProcessMemoryInfo read is Windows-only.");
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var peakPagefileBefore = process.PeakPagedMemorySize64;
        var peakWorkingSetBefore = process.PeakWorkingSet64;

        var sample = RendererProcessMemorySampler.Sample();

        process.Refresh();
        Assert.Equal(RendererProcessMemorySampler.WindowsCountersSource, sample.Source);
        Assert.InRange(sample.PeakPagefileBytes!.Value, peakPagefileBefore, process.PeakPagedMemorySize64);
        Assert.InRange(sample.PeakWorkingSetBytes!.Value, peakWorkingSetBefore, process.PeakWorkingSet64);
        Assert.True(sample.PrivateBytes > 0, $"private bytes {sample.PrivateBytes}");
        Assert.True(sample.PeakPagefileBytes >= sample.PrivateBytes,
            $"commit peak {sample.PeakPagefileBytes} below private bytes {sample.PrivateBytes}");
    }
}
