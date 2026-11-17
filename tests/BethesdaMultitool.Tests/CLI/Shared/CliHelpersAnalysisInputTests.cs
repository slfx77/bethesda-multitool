using System.CommandLine.Invocation;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Shared;

/// <summary>Checks that classic analysis receives the same confirmed install root as Explore.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class CliHelpersAnalysisInputTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-analysis-root-").FullName;

    [Theory]
    [InlineData("ARENA")]
    [InlineData("arena")]
    public void ArenaWrapperPassesItsDataChildToAnalysis(string child)
    {
        var install = WriteMarkers(child, BethesdaGame.Arena);
        var type = CliHelpers.ResolveAnalysisInput(_root, out var resolved, TestContext.Current.CancellationToken);
        Assert.Equal(AnalysisFileType.ClassicGameData, type);
        Assert.Equal(install, resolved, ignoreCase: true);
        Assert.Equal(ExploreSourcePlanner.Create(_root).AnalysisPath, resolved);
        Assert.Equal(AnalysisFileType.ClassicGameData,
            CliHelpers.ResolveAnalysisInput(install, out var direct));
        Assert.Equal(install, direct);
    }

    [Theory]
    [InlineData(BethesdaGame.Arena)]
    [InlineData(BethesdaGame.Daggerfall)]
    public void ExactGameRootWinsOverArenaChild(BethesdaGame game)
    {
        WriteMarkers(string.Empty, game);
        WriteMarkers("ARENA", BethesdaGame.Arena);
        Assert.Equal(AnalysisFileType.ClassicGameData,
            CliHelpers.ResolveAnalysisInput(_root, out var resolved));
        Assert.Equal(_root, resolved);
        Assert.Equal(game, ClassicGameLocator.DetectFromDirectory(resolved)?.Game);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public void PluginFoldersDoNotFallThroughToArena(bool inData, int count)
    {
        WriteMarkers("ARENA", BethesdaGame.Arena);
        var directory = inData ? Directory.CreateDirectory(Path.Combine(_root, "Data")).FullName : _root;
        for (var i = 0; i < count; i++)
            File.WriteAllBytes(Path.Combine(directory, $"plugin{i}.esm"), "TES4"u8.ToArray());
        Assert.Null(CliHelpers.ResolveAnalysisInput(_root, out var resolved));
        Assert.Equal(_root, resolved);
    }

    [Theory]
    [InlineData("ARENA", false)]
    [InlineData("other", true)]
    [InlineData("other/ARENA", true)]
    public async Task UnsupportedFoldersAreReportedAsExistingDirectories(string child, bool complete)
    {
        var install = WriteMarkers(child, BethesdaGame.Arena);
        if (!complete) File.Delete(Path.Combine(install, "TEMPLATE.DAT"));
        var result = await SemanticTes3CommandInvoker.RecordAsync(() =>
        {
            Assert.Null(CliHelpers.ResolveAnalysisInput(_root, out var resolved));
            Assert.Equal(_root, resolved);
            return Task.FromResult(0);
        });

        Assert.Contains($"Unsupported analysis directory: {_root}", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("File not found:", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExplicitFilesRemainTheInputBesideArena(bool plugin)
    {
        WriteMarkers("ARENA", BethesdaGame.Arena);
        var file = Path.Combine(_root, plugin ? "selected.esm" : "selected.bin");
        File.WriteAllBytes(file, plugin ? "TES4"u8.ToArray() : "test"u8.ToArray());
        Assert.Equal(plugin ? AnalysisFileType.EsmFile : AnalysisFileType.Unknown,
            CliHelpers.ResolveAnalysisInput(file, out var resolved));
        Assert.Equal(file, resolved);
    }

    [Fact]
    public async Task MissingInputIsNotCreatedOrRedirected()
    {
        WriteMarkers("ARENA", BethesdaGame.Arena);
        var missing = Path.Combine(_root, "[missing]");
        var result = await SemanticTes3CommandInvoker.RecordAsync(() =>
        {
            Assert.Null(CliHelpers.ResolveAnalysisInput(missing, out var resolved));
            Assert.Equal(missing, resolved);
            return Task.FromResult(0);
        });

        Assert.Contains($"File not found: {missing}", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Unsupported analysis directory:", result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(missing));
    }

    [Fact]
    public async Task UnsupportedDirectoryNameIsEscapedForConsoleMarkup()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_root, "[unsupported]")).FullName;
        var result = await SemanticTes3CommandInvoker.RecordAsync(() =>
        {
            Assert.Null(CliHelpers.ResolveAnalysisInput(directory, out var resolved));
            Assert.Equal(directory, resolved);
            return Task.FromResult(0);
        });

        Assert.Contains($"Unsupported analysis directory: {directory}", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("File not found:", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void WrapperDiscoveryHonorsCancellation()
    {
        WriteMarkers("ARENA", BethesdaGame.Arena);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            CliHelpers.ResolveAnalysisInput(_root, out _, cancellation.Token));
    }

    /// <summary>Calls each real action so invocation middleware cannot mask a missing discovery error boundary.</summary>
    [Theory]
    [InlineData("stats", 1)]
    [InlineData("list", 1)]
    [InlineData("show", 130)]
    public async Task CanceledWrapperDiscoveryUsesTheCommandsExistingExitPolicy(string name, int expectedExitCode)
    {
        WriteMarkers("ARENA", BethesdaGame.Arena);
        var command = name switch
        {
            "stats" => StatsCommand.Create(),
            "list" => ListCommand.Create(),
            "show" => ShowCommand.Create(),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        string[] arguments = name == "show" ? [_root, "START"] : [_root];
        var parsed = command.Parse(arguments);
        Assert.Empty(parsed.Errors);
        var action = Assert.IsAssignableFrom<AsynchronousCommandLineAction>(command.Action);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        var result = await SemanticTes3CommandInvoker.RecordAsync(() => action.InvokeAsync(parsed, canceled.Token));

        Assert.Equal(expectedExitCode, result.ExitCode);
    }

    /// <summary>
    ///     A game's program is analyzed as its master, with one line naming the game, platform and install. The near
    ///     miss is today's answer: the program analyzed as an unrecognized file.
    /// </summary>
    [Fact]
    public async Task GamesProgramIsAnalyzedAsItsMaster()
    {
        var program = FakeInstall.Program(_root, "FalloutNV.exe", ExecutableFormat.Mz);
        var master = FakeInstall.Master(_root, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        FakeInstall.Master(_root, @"Data\DeadMoney.esm", BethesdaGame.FalloutNewVegas);
        var result = await SemanticTes3CommandInvoker.RecordAsync(() =>
        {
            Assert.Equal(AnalysisFileType.EsmFile, CliHelpers.ResolveAnalysisInput(program, out var resolved,
                TestContext.Current.CancellationToken));
            Assert.Equal(master, resolved);
            return Task.FromResult(0);
        });

        Assert.Contains($"Fallout: New Vegas (PC), install at {_root}", result.Output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A program no data confirms is an error that says what was looked for, never "File not found" (the file
    ///     exists) nor an unsupported directory.
    /// </summary>
    [Fact]
    public async Task BareProgramSaysWhatWasLookedFor()
    {
        var program = FakeInstall.Program(Directory.CreateDirectory(Path.Combine(_root, "bare")).FullName,
            "FalloutNV.exe", ExecutableFormat.Mz);
        var result = await SemanticTes3CommandInvoker.RecordAsync(() =>
        {
            Assert.Null(CliHelpers.ResolveAnalysisInput(program, out var resolved,
                TestContext.Current.CancellationToken));
            Assert.Equal(program, resolved);
            return Task.FromResult(0);
        });

        Assert.Contains(@"No game data was found beside FalloutNV.exe (looked for Data\FalloutNV.esm).", result.Output,
            StringComparison.Ordinal);
        Assert.DoesNotContain("File not found:", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Unsupported analysis directory:", result.Output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An install folder whose Data holds the game's master is analyzed as that master; plugins without a master
    ///     stay the unsupported-directory error (<see cref="PluginFoldersDoNotFallThroughToArena" />).
    /// </summary>
    [Fact]
    public async Task InstallFolderIsAnalyzedAsItsMaster()
    {
        FakeInstall.Program(_root, "FalloutNV.exe", ExecutableFormat.Mz);
        var master = FakeInstall.Master(_root, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        var result = await SemanticTes3CommandInvoker.RecordAsync(() =>
        {
            Assert.Equal(AnalysisFileType.EsmFile, CliHelpers.ResolveAnalysisInput(_root, out var resolved,
                TestContext.Current.CancellationToken));
            Assert.Equal(master, resolved);
            return Task.FromResult(0);
        });

        Assert.Contains($"Fallout: New Vegas (PC), install at {_root}", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Unsupported analysis directory:", result.Output, StringComparison.Ordinal);
    }

    private string WriteMarkers(string child, BethesdaGame game)
    {
        var install = Directory.CreateDirectory(Path.Combine(_root,
            child.Replace('/', Path.DirectorySeparatorChar))).FullName;
        foreach (var marker in GameProfiles.For(game).InstallMarkers)
        {
            var file = Path.Combine(install, marker.Split('|')[0].Replace('\\', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, Array.Empty<byte>());
        }
        return install;
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
