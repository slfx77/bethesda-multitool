using BethesdaRendererProfiler;
using Xunit;

namespace BethesdaMultitool.Tests.Profiler;

/// <summary>
///     The --profile-end-backbuffer contract: a live-profile epilogue with the same scored-state requirements as
///     --profile-end-capture except the animation pin, since the frame read back runs the live clocks unless
///     --profile-end-backbuffer-clock pins them (renderer design v3, R0 instrument 5).
/// </summary>
public sealed class ProfileEndBackBufferOptionsTests
{
    [Fact]
    public void Usage_DocumentsTheBackBufferEpilogue()
    {
        Assert.Contains("--profile-end-backbuffer", RendererProfilerOptions.Usage, StringComparison.Ordinal);
        Assert.Contains("--profile-end-backbuffer-clock <s>", RendererProfilerOptions.Usage, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_DefaultsToNoBackBufferReadback()
    {
        WithInput(input =>
        {
            Assert.True(RendererProfilerOptions.TryParse(["--input", input], out var options, out var error));
            Assert.Null(error);
            Assert.Null(options.ProfileEndBackBufferPath);
            Assert.Null(options.ProfileEndBackBufferClockSeconds);
        });
    }

    [Fact]
    public void TryParse_MapsTheBackBufferEpilogueWithoutAnAnimationPin()
    {
        WithInput(input =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"profile-backbuffer-{Guid.NewGuid():N}.png");
            Assert.True(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--duration-seconds", "30",
                    "--profile-settle-timeout-seconds", "120",
                    "--profile-end-backbuffer", path
                ],
                out var options,
                out var error));

            Assert.Null(error);
            Assert.Equal(Path.GetFullPath(path), options.ProfileEndBackBufferPath);
            Assert.Null(options.ProfileEndCapturePath);
            Assert.Null(options.CaptureAnimationTimeSeconds);
            Assert.Null(options.ProfileEndBackBufferClockSeconds);
        });
    }

    [Fact]
    public void TryParse_PinsTheReadBackFramesClock()
    {
        WithInput(input =>
        {
            Assert.True(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--duration-seconds", "30",
                    "--profile-settle-timeout-seconds", "120",
                    "--profile-end-backbuffer", "profile-backbuffer.png",
                    "--profile-end-backbuffer-clock", "12.5"
                ],
                out var options,
                out var error));

            Assert.Null(error);
            Assert.Equal(12.5f, options.ProfileEndBackBufferClockSeconds);
            Assert.Null(options.CaptureAnimationTimeSeconds);
        });
    }

    [Fact]
    public void TryParse_RejectsTheClockWithoutTheBackBuffer()
    {
        WithInput(input =>
        {
            Assert.False(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--duration-seconds", "30",
                    "--profile-settle-timeout-seconds", "120",
                    "--profile-end-backbuffer-clock", "0"
                ],
                out _,
                out var error));

            Assert.Equal("--profile-end-backbuffer-clock requires --profile-end-backbuffer.", error);
        });
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void TryParse_RejectsAClockThatIsNotAFiniteNonNegativeTime(string seconds)
    {
        WithInput(input =>
        {
            Assert.False(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--duration-seconds", "30",
                    "--profile-settle-timeout-seconds", "120",
                    "--profile-end-backbuffer", "profile-backbuffer.png",
                    "--profile-end-backbuffer-clock", seconds
                ],
                out _,
                out var error));

            Assert.Equal("--profile-end-backbuffer-clock must be a finite non-negative number.", error);
        });
    }

    [Fact]
    public void TryParse_AcceptsTheBackBufferBesideTheEndCapture()
    {
        WithInput(input =>
        {
            var directory = Path.GetTempPath();
            var backBuffer = Path.Combine(directory, $"profile-backbuffer-{Guid.NewGuid():N}.png");
            var capture = Path.Combine(directory, $"profile-end-{Guid.NewGuid():N}.png");
            Assert.True(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--duration-seconds", "30",
                    "--profile-settle-timeout-seconds", "120",
                    "--capture-animation-time", "0",
                    "--profile-end-capture", capture,
                    "--profile-end-backbuffer", backBuffer
                ],
                out var options,
                out var error));

            Assert.Null(error);
            Assert.Equal(Path.GetFullPath(backBuffer), options.ProfileEndBackBufferPath);
            Assert.Equal(Path.GetFullPath(capture), options.ProfileEndCapturePath);
        });
    }

    [Theory]
    [InlineData(false, true, "static", "--profile-end-backbuffer requires --duration-seconds.")]
    [InlineData(true, false, "static", "--profile-end-backbuffer requires --profile-settle-timeout-seconds.")]
    [InlineData(true, true, "orbit", "--profile-end-backbuffer requires deterministic static camera motion.")]
    public void TryParse_RejectsAnUnscoredOrMovingBackBufferEpilogue(
        bool includeDuration,
        bool includeSettle,
        string cameraMotion,
        string expectedError)
    {
        WithInput(input =>
        {
            var args = new List<string>
            {
                "--input", input,
                "--profile-end-backbuffer", "profile-backbuffer.png",
                "--camera-motion", cameraMotion
            };
            if (includeDuration)
            {
                args.AddRange(["--duration-seconds", "30"]);
            }

            if (includeSettle)
            {
                args.AddRange(["--profile-settle-timeout-seconds", "120"]);
            }

            Assert.False(RendererProfilerOptions.TryParse(args.ToArray(), out _, out var error));
            Assert.Equal(expectedError, error);
        });
    }

    [Fact]
    public void TryParse_RejectsAWhitespaceBackBufferPath()
    {
        WithInput(input =>
        {
            Assert.False(RendererProfilerOptions.TryParse(
                ["--input", input, "--profile-end-backbuffer", " "],
                out _,
                out var error));

            Assert.Equal("--profile-end-backbuffer requires a non-empty path.", error);
        });
    }

    [Fact]
    public void TryParse_RejectsTheBackBufferOutsideTheLiveProfileLoop()
    {
        WithInput(input =>
        {
            Assert.False(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--duration-seconds", "30",
                    "--profile-settle-timeout-seconds", "120",
                    "--profile-end-backbuffer", "profile-backbuffer.png",
                    "--capture-frame", "one-shot.png"
                ],
                out _,
                out var error));

            Assert.NotNull(error);
            Assert.Contains("live profile loop", error, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void TryParse_RejectsOneFileForBothEpilogues()
    {
        WithInput(input =>
        {
            Assert.False(RendererProfilerOptions.TryParse(
                [
                    "--input", input,
                    "--duration-seconds", "30",
                    "--profile-settle-timeout-seconds", "120",
                    "--capture-animation-time", "0",
                    "--profile-end-capture", "same.png",
                    "--profile-end-backbuffer", "same.png"
                ],
                out _,
                out var error));

            Assert.Equal("--profile-end-backbuffer and --profile-end-capture must name different files.", error);
        });
    }

    private static void WithInput(Action<string> assertion)
    {
        var input = Path.Combine(Path.GetTempPath(), $"profiler-backbuffer-options-{Guid.NewGuid():N}.esm");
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
