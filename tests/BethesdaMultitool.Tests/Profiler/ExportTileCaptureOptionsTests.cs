using BethesdaRendererProfiler;
using Xunit;

namespace BethesdaMultitool.Tests.Profiler;

/// <summary>
///     The --capture-export-tile contract: a one-shot route that runs the World tab's export over the cells around
///     the camera and exits. It can also wait for the live scene to settle first.
/// </summary>
public sealed class ExportTileCaptureOptionsTests
{
    [Fact]
    public void Usage_DocumentsTheRouteAndItsSettings()
    {
        foreach (var option in new[]
                 {
                     "--capture-export-tile", "--capture-export-projection", "--capture-export-direction",
                     "--capture-export-scale", "--capture-export-cells"
                 })
        {
            Assert.Contains(option, RendererProfilerOptions.Usage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TryParse_DefaultsToNoRouteAndTheExportTabsDefaults()
    {
        WithInput(input =>
        {
            Assert.True(RendererProfilerOptions.TryParse(["--input", input], out var options, out var error));
            Assert.Null(error);
            Assert.Null(options.CaptureExportTilePath);
            Assert.Equal("Orthographic", options.CaptureExportProjection.ToString());
            Assert.Equal(0, options.CaptureExportDirection);
            Assert.Equal(1f, options.CaptureExportScale);
            Assert.Equal(1, options.CaptureExportCells);
        });
    }

    [Fact]
    public void TryParse_MapsTheRouteAndEverySetting()
    {
        WithInput(input =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"export-tile-{Guid.NewGuid():N}.png");
            Assert.True(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--profile-settle-timeout-seconds", "120",
                    "--capture-export-tile", path,
                    "--capture-export-projection", "Isometric",
                    "--capture-export-direction", "3",
                    "--capture-export-scale", "0.5",
                    "--capture-export-cells", "3",
                    "--capture-hour", "2"
                ],
                out var options,
                out var error));

            Assert.Null(error);
            Assert.Equal(Path.GetFullPath(path), options.CaptureExportTilePath);
            Assert.Equal("Isometric", options.CaptureExportProjection.ToString());
            Assert.Equal(3, options.CaptureExportDirection);
            Assert.Equal(0.5f, options.CaptureExportScale);
            Assert.Equal(3, options.CaptureExportCells);
            Assert.Equal(2f, options.CaptureHour);
            Assert.Equal(120, options.ProfileSettleTimeoutSeconds);
            Assert.Null(options.DurationSeconds);
        });
    }

    [Theory]
    [InlineData("orthographic", "Orthographic")]
    [InlineData("TRIMETRIC", "Trimetric")]
    [InlineData(" isometric ", "Isometric")]
    public void TryParse_ReadsEachProjectionName(string value, string expected)
    {
        WithInput(input =>
        {
            Assert.True(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--profile-settle-timeout-seconds", "120",
                    "--capture-export-tile", "export.png",
                    "--capture-export-projection", value
                ],
                out var options,
                out var error));

            Assert.Null(error);
            Assert.Equal(expected, options.CaptureExportProjection.ToString());
        });
    }

    [Theory]
    [InlineData(new[] { "--capture-export-tile", " " }, "--capture-export-tile requires a non-empty path.")]
    [InlineData(new[] { "--capture-export-tile", "export.jpg" }, "--capture-export-tile expects a .png path.")]
    [InlineData(
        new[] { "--capture-export-cells", "2" },
        "--capture-export-projection, --capture-export-direction, --capture-export-scale and --capture-export-cells require --capture-export-tile.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--duration-seconds", "30" },
        "--capture-export-tile is a one-shot route; it cannot be combined with --duration-seconds, --profile-end-capture, --profile-end-backbuffer, --scenario or another capture mode.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--capture-frame", "frame.png" },
        "--capture-export-tile is a one-shot route; it cannot be combined with --duration-seconds, --profile-end-capture, --profile-end-backbuffer, --scenario or another capture mode.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--capture-topdown", "map.png" },
        "--capture-export-tile is a one-shot route; it cannot be combined with --duration-seconds, --profile-end-capture, --profile-end-backbuffer, --scenario or another capture mode.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--camera-motion", "orbit" },
        "--capture-export-tile requires deterministic static camera motion.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--capture-export-projection", "perspective" },
        "--capture-export-projection expects 'orthographic', 'isometric' or 'trimetric', got 'perspective'.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--capture-export-direction", "4" },
        "--capture-export-direction expects 0, 1, 2 or 3, got 4.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--capture-export-scale", "0" },
        "--capture-export-scale must be a positive number.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--capture-export-scale", "4.5" },
        "--capture-export-scale must be at most 4 (the Export tab's largest preset).")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--capture-export-cells", "0" },
        "--capture-export-cells requires a positive integer.")]
    [InlineData(
        new[] { "--capture-export-tile", "export.png", "--capture-export-cells", "9" },
        "--capture-export-cells must be between 1 and 8 (inclusive).")]
    public void TryParse_RejectsAnInvalidRoute(string[] routeArguments, string expectedError)
    {
        WithInput(input =>
        {
            string[] args = ["--input", input, "--profile-settle-timeout-seconds", "120", .. routeArguments];

            Assert.False(RendererProfilerOptions.TryParse(args, out _, out var error));
            Assert.Equal(expectedError, error);
        });
    }

    [Fact]
    public void TryParse_AllowsExportWithoutLiveSettlement()
    {
        WithInput(input =>
        {
            Assert.True(RendererProfilerOptions.TryParse(
                ["--input", input, "--capture-export-tile", "export.png"],
                out var options,
                out var error));

            Assert.Null(error);
            Assert.NotNull(options.CaptureExportTilePath);
            Assert.Null(options.ProfileSettleTimeoutSeconds);
        });
    }

    [Fact]
    public void TryParse_RejectsTheRouteBesideALiveProfileEpilogue()
    {
        WithInput(input =>
        {
            Assert.False(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--profile-settle-timeout-seconds", "120",
                    "--duration-seconds", "30",
                    "--profile-end-backbuffer", "live.png",
                    "--capture-export-tile", "export.png"
                ],
                out _,
                out var error));

            Assert.Equal(
                "--capture-export-tile is a one-shot route; it cannot be combined with --duration-seconds, " +
                "--profile-end-capture, --profile-end-backbuffer, --scenario or another capture mode.",
                error);
        });
    }

    private static void WithInput(Action<string> assertion)
    {
        var input = Path.Combine(Path.GetTempPath(), $"profiler-export-tile-options-{Guid.NewGuid():N}.esm");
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
