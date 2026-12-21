using System.IO.Compression;
using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Video;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Video;

/// <summary>
///     <c>video info</c> and <c>video export</c> say which FLIC chunks the decode passed over: a chunk type the format
///     defines no picture for used to be skipped without a word. The movie is <see cref="FlicMediaFixture" /> with its
///     hold block's chunk set to type 99; the control keeps the postage stamp (type 18), which is not reported. Every
///     input is synthetic; the command runs against a recording console.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class VideoSkippedChunkTests
{
    private const string Skipped = "type 99 x1 (no picture data the FLC format defines; passed over)";

    [Theory]
    [InlineData(99, true)]
    [InlineData(18, false)]
    public async Task Info_NamesTheChunkTypesItPassedOver(int extraChunk, bool reported)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "LABEL.FLC");
        await File.WriteAllBytesAsync(path, FlicMediaFixture.Create(extraChunk: (ushort)extraChunk),
            TestContext.Current.CancellationToken);

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(
            VideoCommand.Create(), ["info", path], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Matches(@"Frames\s+\S\s+4\s+\S", output);
        if (reported)
        {
            Assert.Matches(@"Skipped chunks\s+\S\s+" + Regex.Escape(Skipped) + @"\s+\S", output);
        }
        else
        {
            Assert.DoesNotContain("Skipped chunks", output, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("disc/movies/LABEL.FLC")]
    [InlineData(@"disc\movies\LABEL.FLC")]
    public async Task Export_UsesOnlyTheFileNameOfAnArchiveEntry(string entryName)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var archivePath = Path.Combine(directory.Path, "movies.zip");
        var token = TestContext.Current.CancellationToken;
        using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
        {
            await using var source = archive.CreateEntry("disc/movies/LABEL.FLC").Open();
            await source.WriteAsync(FlicMediaFixture.Create(), token);
        }

        var output = Path.Combine(directory.Path, "out");
        var (exitCode, _) = await SemanticTes3CommandInvoker.InvokeAsync(
            VideoCommand.Create(), ["export", archivePath, "--entry", entryName, "--end", "0", "-o", output], token);

        Assert.Equal(0, exitCode);
        Assert.Equal("LABEL_f000.png", Path.GetFileName(Assert.Single(Directory.EnumerateFiles(output))));
    }

    [Fact]
    public async Task Export_NamesTheChunkTypesItPassedOver()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "LABEL.FLC");
        await File.WriteAllBytesAsync(path, FlicMediaFixture.Create(extraChunk: 99), TestContext.Current.CancellationToken);
        var output = Path.Combine(directory.Path, "out");

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            VideoCommand.Create(), ["export", path, "-o", output], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("LABEL.FLC: " + Skipped, text, StringComparison.Ordinal);
        Assert.Equal(4, Directory.EnumerateFiles(output, "LABEL_f*.png").Count());
    }
}
