using BethesdaRendererProfiler;
using Xunit;

namespace BethesdaMultitool.Tests.Profiler;

/// <summary>
///     The --trace-inherited-state switch: off by default, accepted beside every mode because it only reads, and
///     documented in the usage text.
/// </summary>
public sealed class InheritedStateTraceOptionsTests
{
    [Fact]
    public void Usage_DocumentsTheSwitchAndItsEnvironmentVariable()
    {
        Assert.Contains("--trace-inherited-state", RendererProfilerOptions.Usage, StringComparison.Ordinal);
        Assert.Contains("FALLOUT_VIEWER_INHERITED_STATE_TRACE", RendererProfilerOptions.Usage, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_LeavesTheTraceOffByDefault()
    {
        WithInput(input =>
        {
            Assert.True(RendererProfilerOptions.TryParse(["--input", input], out var options, out var error));
            Assert.Null(error);
            Assert.False(options.TraceInheritedState);
        });
    }

    [Fact]
    public void TryParse_TurnsTheTraceOnBesideALiveProfileAndBothEpilogues()
    {
        WithInput(input =>
        {
            Assert.True(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--duration-seconds", "30",
                    "--profile-settle-timeout-seconds", "120",
                    "--capture-animation-time", "0",
                    "--profile-end-capture", "end.png",
                    "--profile-end-backbuffer", "live.png",
                    "--trace-inherited-state"
                ],
                out var options,
                out var error));

            Assert.Null(error);
            Assert.True(options.TraceInheritedState);
        });
    }

    [Fact]
    public void TryParse_TurnsTheTraceOnBesideTheOneShotRoutes()
    {
        WithInput(input =>
        {
            Assert.True(RendererProfilerOptions.TryParse(
                ["--input", input, "--capture-frame", "frame.png", "--trace-inherited-state"],
                out var captureOptions,
                out var captureError));
            Assert.Null(captureError);
            Assert.True(captureOptions.TraceInheritedState);

            Assert.True(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--profile-settle-timeout-seconds", "120",
                    "--capture-export-tile", "export.png",
                    "--trace-inherited-state"
                ],
                out var exportOptions,
                out var exportError));
            Assert.Null(exportError);
            Assert.True(exportOptions.TraceInheritedState);
        });
    }

    private static void WithInput(Action<string> assertion)
    {
        var input = Path.Combine(Path.GetTempPath(), $"profiler-inherited-state-options-{Guid.NewGuid():N}.esm");
        try
        {
            File.WriteAllBytes(input, []);
            assertion(input);
        }
        finally
        {
            File.Delete(input);
        }
    }
}
