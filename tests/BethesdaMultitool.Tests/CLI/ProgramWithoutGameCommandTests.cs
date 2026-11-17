using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Assets;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>assets list</c>, <c>assets export</c>, <c>dialogue audio</c> and <c>dialogue audio-catalog</c> on a game's
///     program: alone in a folder, each says the resolver's sentence as <c>stats</c> does
///     (<c>CliHelpersAnalysisInputTests.BareProgramSaysWhatWasLookedFor</c>: the same line, "Error:" and the
///     sentence) and exits 1, as <c>stats</c> does; beside its data, each opens the install as before. Run as the CLI
///     runs them, against the recording console the archive command failure tests use, with the default exception
///     handler off, so an exception that escapes a command fails the test instead of becoming an exit code. The
///     program is FakeInstall's 64-byte MZ file; its folder holds nothing else and its parent only that folder.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ProgramWithoutGameCommandTests : IDisposable
{
    private const string Sentence =
        @"Error: No game data was found beside FalloutNV.exe (looked for Data\FalloutNV.esm).";

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-program-alone-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>
    ///     A program with no game data beside it: the sentence and exit 1, nothing written. Near misses: today's
    ///     opening of the program as an archive (the archive reader's refusal on stderr for <c>assets</c> and
    ///     <c>dialogue audio</c>, an exception that escapes <c>dialogue audio-catalog</c>, whose catch has no
    ///     InvalidDataException); the sentence with another exit code; a check in one command only.
    /// </summary>
    /// <param name="name">The command, as typed after the program's name.</param>
    [Theory]
    [InlineData("assets list")]
    [InlineData("assets export")]
    [InlineData("dialogue audio")]
    [InlineData("dialogue audio-catalog")]
    public async Task AProgramAloneInAFolder_SaysTheResolversSentence_AndExitsOne(string name)
    {
        var alone = Directory.CreateDirectory(Path.Combine(_root, "alone")).FullName;
        var program = FakeInstall.Program(alone, "FalloutNV.exe", ExecutableFormat.Mz);
        var output = Path.Combine(_root, "out");

        var (exitCode, text) = await RunAsync(name, program, output);

        Assert.Equal(1, exitCode);
        Assert.Contains(Sentence, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Invalid BSA magic", text, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output), "The command wrote output for a program with no game data.");
    }

    /// <summary>
    ///     A program beside two games' data (default.xex, the Xbox 360 program of New Vegas and of Skyrim, beside both
    ///     masters) places neither: the resolver's several-games sentence, as <c>stats</c> prints it, and exit 1.
    ///     Near miss: a check on an Unknown resolution only, which opens the program as an archive (stderr, no
    ///     sentence on the console).
    /// </summary>
    [Fact]
    public async Task AProgramBesideTwoGames_SaysTheSeveralGamesSentence_AndExitsOne()
    {
        var program = FakeInstall.Program(_root, "default.xex", ExecutableFormat.Xex);
        FakeInstall.Master(_root, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        FakeInstall.Master(_root, @"Data\Skyrim.esm", BethesdaGame.Skyrim);

        var (exitCode, text) = await RunAsync("assets list", program, Path.Combine(_root, "out"));

        Assert.Equal(1, exitCode);
        Assert.Contains("Error: This folder holds Fallout: New Vegas, The Elder Scrolls V: Skyrim. Open one game's " +
            "folder to load its records.", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A program beside its data opens the install the resolver's plan names, as before: <c>assets list</c> lists
    ///     the Data folder and exits 0, <c>dialogue audio</c> finds no voice file for the line and exits 3 (Missing).
    ///     Near miss: a check that refuses every program, which would print the sentence and exit 1.
    /// </summary>
    /// <param name="name">The command, as typed after the program's name.</param>
    /// <param name="expected">The command's exit code for this install.</param>
    [Theory]
    [InlineData("assets list", 0)]
    [InlineData("dialogue audio", 3)]
    public async Task AProgramBesideItsData_OpensTheInstall(string name, int expected)
    {
        var program = FakeInstall.Program(_root, "FalloutNV.exe", ExecutableFormat.Mz);
        FakeInstall.Master(_root, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        var (exitCode, text) = await RunAsync(name, program, Path.Combine(_root, "out"));

        Assert.Equal(expected, exitCode);
        Assert.DoesNotContain("No game data was found", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Error", text, StringComparison.Ordinal);
    }

    private static Task<(int ExitCode, string Output)> RunAsync(string name, string program, string output)
    {
        (Command Command, string[] Arguments) run = name switch
        {
            "assets list" => (AssetsCommand.Create(), new[] { "list", program }),
            "assets export" => (AssetsCommand.Create(), new[] { "export", program, "-o", output, "--path", "x" }),
            "dialogue audio" => (DialogueAudioCommand.Create(),
                new[] { program, "--plugin", "FalloutNV.esm", "--info", "0x1", "--response", "1" }),
            "dialogue audio-catalog" => (DialogueAudioCatalogCommand.Create(), new[] { program }),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "No such command row.")
        };
        return SemanticTes3CommandInvoker.InvokeAsync(run.Command, run.Arguments,
            TestContext.Current.CancellationToken);
    }
}
