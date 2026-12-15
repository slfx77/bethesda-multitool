using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Video;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Mpeg2;
using BethesdaMultitool.Tests.Helpers;
using ImageMagick;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Video;

/// <summary>
///     <c>video info</c> and <c>video export</c> on a hand-built MPEG-2 stream under a name without an extension, which
///     only its content identifies: the header's facts, and PNGs of the stored pictures in the fixture's colors.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class VideoCommandMpeg2Tests
{
    /// <summary>
    ///     The table states the sizes, the frames and sequences, the exact rate and that there is no sound.
    /// </summary>
    [Fact]
    public async Task Info_StatesWhatTheHeadersSay()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var movie = await WriteMovieAsync(directory.Path);

        var (exitCode, output) = await InvokeAsync(["info", movie]);

        Assert.Equal(0, exitCode);
        Assert.Contains("MPEG-2 video elementary stream", output, StringComparison.Ordinal);
        Assert.Matches(Row("Size", "16x16"), output);
        Assert.Matches(Row("Displayed size", "16x12"), output);
        Assert.Matches(Row("Frames", "5 in 2 sequence(s)"), output);
        Assert.Matches(Row("Frame rate", "29.970 fps (30000/1001)"), output);
        Assert.Matches(Row("Duration", "0.17 s"), output);
        Assert.Matches(Row("Audio", "none in this stream"), output);
    }

    /// <summary>
    ///     Every second frame from the first: three PNGs at the stored size, each in its own frame's color.
    /// </summary>
    [Fact]
    public async Task Export_WritesTheStoredPictures()
    {
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode MPEG-2 video.");
        using var directory = new CliExeRunner.TempDirectory();
        var movie = await WriteMovieAsync(directory.Path);
        var folder = Path.Combine(directory.Path, "out");

        var (exitCode, output) = await InvokeAsync(["export", movie, "-o", folder, "--every", "2"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("Wrote 3 of 5 frame(s)", output, StringComparison.Ordinal);
        Assert.Equal(["movie_f00000.png", "movie_f00002.png", "movie_f00004.png"],
            Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal((16, 16, 254, 0, 0), Corner(Path.Combine(folder, "movie_f00000.png")));
        Assert.Equal((16, 16, 0, 0, 255), Corner(Path.Combine(folder, "movie_f00002.png")));
        Assert.Equal((16, 16, 0, 0, 0), Corner(Path.Combine(folder, "movie_f00004.png")));
    }

    private static async Task<string> WriteMovieAsync(string folder)
    {
        var path = Path.Combine(folder, "movie");
        await File.WriteAllBytesAsync(path, Mpeg2MediaFixture.Standard(), TestContext.Current.CancellationToken);
        return path;
    }

    private static Task<(int ExitCode, string Output)> InvokeAsync(string[] arguments) =>
        SemanticTes3CommandInvoker.InvokeAsync(VideoCommand.Create(), arguments,
            TestContext.Current.CancellationToken);

    /// <summary>A table row holding exactly <paramref name="value" /> after its label.</summary>
    private static string Row(string label, string value) =>
        @"\s" + Regex.Escape(label) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S";

    /// <summary>A picture's size and its last pixel.</summary>
    private static (int Width, int Height, int Red, int Green, int Blue) Corner(string path)
    {
        using var image = new MagickImage(path);
        using var pixels = image.GetPixels();
        var rgb = pixels.ToByteArray((int)image.Width - 1, (int)image.Height - 1, 1, 1, PixelMapping.RGB)!;
        return ((int)image.Width, (int)image.Height, rgb[0], rgb[1], rgb[2]);
    }
}
