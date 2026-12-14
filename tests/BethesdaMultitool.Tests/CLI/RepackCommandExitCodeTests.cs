using BethesdaMultitool.CLI.Commands.Repack;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Runs synthetic repack commands to distinguish handled failures from successful conversion.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class RepackCommandExitCodeTests : IDisposable
{
    private readonly CliExeRunner.TempDirectory _directory = CliExeRunner.CreateTempDirectory();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    /// <summary>Rejected source paths return failure before creating the destination.</summary>
    /// <param name="problem">The missing source prerequisite.</param>
    /// <param name="expected">The existing validation message.</param>
    [Theory]
    [InlineData("missing", "Folder does not exist")]
    [InlineData("file", "Folder does not exist")]
    [InlineData("xex", "default.xex not found")]
    [InlineData("master", "Data/FalloutNV.esm not found")]
    public async Task InvalidSource_ExitsOneWithoutOutput(string problem, string expected)
    {
        var source = Path.Combine(_directory.Path, "source");
        var output = Path.Combine(_directory.Path, "output");
        if (problem == "file")
        {
            await File.WriteAllBytesAsync(source, Array.Empty<byte>(), TestContext.Current.CancellationToken);
        }
        else if (problem != "missing")
        {
            Directory.CreateDirectory(source);
            if (problem == "master")
            {
                await File.WriteAllBytesAsync(Path.Combine(source, "default.xex"), Array.Empty<byte>(),
                    TestContext.Current.CancellationToken);
            }
        }

        var result = await InvokeAsync(PhaseOptions(source, output));

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(expected, result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
        Assert.DoesNotContain("Source contents:", result.Output, StringComparison.Ordinal);
    }

    /// <summary>Explicit help remains successful without source validation or generated files.</summary>
    [Fact]
    public async Task Help_ExitsZeroWithoutOutput()
    {
        var result = await InvokeAsync(["--help"]);

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("Validating source folder", result.Output, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory.Path));
    }

    /// <summary>Disabling the six selectable phases still runs normal INI conversion and reports success.</summary>
    [Fact]
    public async Task DisabledSelectablePhases_ExitZeroAndKeepNormalIniConversion()
    {
        var source = await CreateSourceAsync();
        var output = Path.Combine(_directory.Path, "output [converted]");

        var result = await InvokeAsync(PhaseOptions(source, output));

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Conversion Complete", result.Output, StringComparison.Ordinal);
        Assert.Contains(output, result.Output, StringComparison.Ordinal);
        var ini = Assert.Single(Directory.EnumerateFiles(output));
        Assert.Equal("Fallout_default.ini", Path.GetFileName(ini));
        Assert.Contains("test.dds", await File.ReadAllTextAsync(ini, TestContext.Current.CancellationToken),
            StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(output, "Data")));
        Assert.Contains("test.ddx", await File.ReadAllTextAsync(Path.Combine(source, "Fallout.ini"),
            TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Naming one category runs only that category: the video copy, and not the empty master, which the ESM phase
    ///     would try to convert.
    /// </summary>
    [Fact]
    public async Task NamingOneCategory_RunsOnlyThatCategory()
    {
        var source = await CreateSourceAsync();
        await AddVideoAsync(source);
        var output = Path.Combine(_directory.Path, "output");

        var result = await InvokeAsync([source, output, "--video"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Menu files:   0", result.Output, StringComparison.Ordinal);
        Assert.Contains("Conversion Complete", result.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(output, "Data", "Video", "intro.bik")));
        Assert.False(File.Exists(Path.Combine(output, "Data", "FalloutNV.esm")));
        Assert.True(File.Exists(Path.Combine(output, "Fallout_default.ini")));
    }

    /// <summary>Naming a category false skips only it; the categories left unnamed still run.</summary>
    [Fact]
    public async Task NamingOneCategoryFalse_SkipsOnlyThatCategory()
    {
        var source = await CreateSourceAsync();
        await AddVideoAsync(source);
        var output = Path.Combine(_directory.Path, "output");

        var result = await InvokeAsync([source, output, "--esm", "false"]);

        Assert.Equal(0, result.ExitCode);
        Assert.True(File.Exists(Path.Combine(output, "Data", "Video", "intro.bik")));
        Assert.False(File.Exists(Path.Combine(output, "Data", "FalloutNV.esm")));
    }

    /// <summary>
    ///     --bsa-files names the BSA category, so nothing else runs (here no archive matches, which succeeds).
    /// </summary>
    [Fact]
    public async Task BsaFilesAlone_RunsOnlyTheBsaCategory()
    {
        var source = await CreateSourceAsync();
        await AddVideoAsync(source);
        var output = Path.Combine(_directory.Path, "output");

        var result = await InvokeAsync([source, output, "--bsa-files", "Fallout - Sound.bsa"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Conversion Complete", result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(output, "Data", "Video")));
        Assert.False(File.Exists(Path.Combine(output, "Data", "FalloutNV.esm")));
    }

    /// <summary>A destination file collision reaches the service failure result and is not overwritten.</summary>
    [Fact]
    public async Task OutputIsFile_ExitsOneAndPreservesFile()
    {
        var source = await CreateSourceAsync();
        var output = Path.Combine(_directory.Path, "output [blocked]");
        byte[] sentinel = [11, 22, 33];
        await File.WriteAllBytesAsync(output, sentinel, TestContext.Current.CancellationToken);

        var result = await InvokeAsync(PhaseOptions(source, output));

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Valid Xbox 360 Fallout: New Vegas installation", result.Output, StringComparison.Ordinal);
        Assert.Contains("Conversion Failed", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Conversion Complete", result.Output, StringComparison.Ordinal);
        Assert.Equal(sentinel, await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(output));
    }

    /// <summary>A processor-reported failure remains unsuccessful even though source validation passed.</summary>
    [Fact]
    public async Task IniDestinationIsDirectory_ExitsOneWithoutGeneratedFiles()
    {
        var source = await CreateSourceAsync();
        var output = Path.Combine(_directory.Path, "output");
        var collision = Path.Combine(output, "Fallout_default.ini");
        Directory.CreateDirectory(collision);

        var result = await InvokeAsync(PhaseOptions(source, output));

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Conversion Failed", result.Output, StringComparison.Ordinal);
        Assert.Contains("Failed to process INI", result.Output, StringComparison.Ordinal);
        Assert.Contains("Fallout_default.ini", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Conversion Complete", result.Output, StringComparison.Ordinal);
        Assert.True(Directory.Exists(collision));
        Assert.Empty(Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories));
    }

    /// <summary>Creates validation markers and an INI; disabled ESM processing never parses the marker bytes.</summary>
    /// <returns>The owned source folder.</returns>
    private async Task<string> CreateSourceAsync()
    {
        var source = Directory.CreateDirectory(Path.Combine(_directory.Path, "source [synthetic]")).FullName;
        var data = Directory.CreateDirectory(Path.Combine(source, "Data")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(source, "default.xex"), Array.Empty<byte>(),
            TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(data, "FalloutNV.esm"), Array.Empty<byte>(),
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(source, "Fallout.ini"), "[General]\nsTestTexture=test.ddx\n",
            TestContext.Current.CancellationToken);
        return source;
    }

    /// <summary>Adds one loose movie, which the video phase copies as it is.</summary>
    /// <param name="source">The owned source folder.</param>
    /// <returns>A task that completes when the movie is written.</returns>
    private static async Task AddVideoAsync(string source)
    {
        var video = Directory.CreateDirectory(Path.Combine(source, "Data", "Video")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(video, "intro.bik"), "synthetic BIK copy payload"u8.ToArray(),
            TestContext.Current.CancellationToken);
    }

    /// <summary>Disables only selectable phases so each invocation exercises the unchanged INI default.</summary>
    /// <param name="source">The source path supplied to the real command.</param>
    /// <param name="output">The destination supplied to the real command.</param>
    /// <returns>Command arguments without codecs or game-data dependencies.</returns>
    private static string[] PhaseOptions(string source, string output) =>
    [
        source, output, "--video", "false", "--music", "false", "--bsa", "false",
        "--menus", "false", "--esm", "false", "--esp", "false"
    ];

    /// <summary>Invokes the real command through the existing isolated console helper.</summary>
    /// <param name="arguments">Arguments parsed by System.CommandLine.</param>
    /// <returns>The command exit code and recorded output.</returns>
    private static Task<(int ExitCode, string Output)> InvokeAsync(string[] arguments) =>
        SemanticTes3CommandInvoker.InvokeAsync(RepackCommand.Create(), arguments, TestContext.Current.CancellationToken);
}
