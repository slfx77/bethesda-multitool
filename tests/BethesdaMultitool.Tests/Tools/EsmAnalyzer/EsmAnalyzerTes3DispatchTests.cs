using System.CommandLine;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using EsmAnalyzer.Commands;
using EsmAnalyzer.Commands.Audits;
using EsmAnalyzer.Commands.OpenMwParity;
using EsmAnalyzer.Commands.SpeedTree;
using EsmAnalyzer.Commands.Terrain;
using Xunit;

namespace BethesdaMultitool.Tests.Tools.EsmAnalyzer;

/// <summary>
///     The EsmAnalyzer callsites whose record load moved to the format-aware semantic dispatcher, driven over a
///     synthetic TES3 plugin. The TES4 record parser now refuses a TES3 scan, so a callsite left on it throws before
///     the output each tool produces only after its records loaded. The manifest-driven corpus suppression report is
///     the one migrated callsite not driven here: it needs event logs, dumps and dialogue CSVs before it loads.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class EsmAnalyzerTes3DispatchTests
{
    private const string AbsentFormId = "0x00FFFFFE";

    /// <summary>
    ///     Each command prints its post-load line only after the TES3 records were dispatched and parsed. map-stats
    ///     counts 2: ObjectBoundsIndex.BuildCombined always adds the two engine marker FormIDs 0x17 and 0x20, and the
    ///     fixture's GMST records categorize as nothing.
    /// </summary>
    [Theory]
    [InlineData("map-stats", "Categorized 2 base object FormIDs")]
    [InlineData("worldmap-diag", "Found 0 placed references")]
    [InlineData("category-audit", "Found 0 placed references")]
    [InlineData("facegen", "Found 0 NPCs total")]
    public async Task AnalyzerCommandReachesItsPostLoadLineForTes3(string commandName, string postLoadLine)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = await SemanticTes3DispatchFixture.WritePluginAsync(directory.Path, "analyzer-dispatch.esm",
            TestContext.Current.CancellationToken);
        Command command = commandName switch
        {
            "map-stats" => MapStatsCommands.CreateMapStatsCommand(),
            "worldmap-diag" => WorldMapDiagCommands.CreateWorldMapDiagCommand(),
            "category-audit" => CategoryAuditCommands.CreateCategoryAuditCommand(),
            "facegen" => FaceGenCommands.CreateFaceGenCommand(),
            _ => throw new ArgumentOutOfRangeException(nameof(commandName), commandName, "Unknown command case.")
        };
        var arguments = commandName == "facegen" ? new[] { path, AbsentFormId } : new[] { path };

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(command, arguments,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains(postLoadLine, output, StringComparison.Ordinal);
        SemanticTes3DispatchFixture.AssertReleased(path, SemanticTes3DispatchFixture.Plugin().Length);
    }

    /// <summary>
    ///     The SpeedTree metadata loader maps a TES3 plugin (no TREE records) to an empty map and releases the file.
    ///     Left on the TES4 parser it throws NotSupportedException instead.
    /// </summary>
    [Fact]
    public async Task SpeedTreeMetadataLoadsTes3WithoutTreeRecords()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = await SemanticTes3DispatchFixture.WritePluginAsync(directory.Path, "speedtree-dispatch.esm",
            TestContext.Current.CancellationToken);

        // The loader blocks on the async analyzer internally, so it runs on the thread pool.
        var map = await Task.Run(() => SpeedTreeMetadata.BuildTreeMetadataMap(path),
            TestContext.Current.CancellationToken);

        Assert.Empty(map);
        SemanticTes3DispatchFixture.AssertReleased(path, SemanticTes3DispatchFixture.Plugin().Length);
    }

    /// <summary>
    ///     The OpenMW field verifier, the one TES3-only tool, loads its records before it consults esmtool. The esmtool
    ///     path names no file, so its launch fails, every dump degrades to "no comparable records" and no process
    ///     starts. Left on the TES4 parser, the verifier throws before its banner.
    /// </summary>
    [Fact]
    public async Task OpenMwFieldVerifierLoadsTes3BeforeConsultingEsmtool()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = await SemanticTes3DispatchFixture.WritePluginAsync(directory.Path, "openmw-dispatch.esm",
            TestContext.Current.CancellationToken);
        var absentEsmtool = Path.Combine(directory.Path, "absent-esmtool.exe");

        var (exitCode, output) = await SemanticTes3CommandInvoker.RecordAsync(() =>
            Task.Run(() => VerifyOpenMwFields.Run(path, absentEsmtool), TestContext.Current.CancellationToken));

        Assert.Equal(0, exitCode);
        Assert.Contains("Tier-2 field diff vs esmtool", output, StringComparison.Ordinal);
        Assert.Contains("GMST: no comparable records/fields.", output, StringComparison.Ordinal);
        Assert.Contains("All compared fields match.", output, StringComparison.Ordinal);
        SemanticTes3DispatchFixture.AssertReleased(path, SemanticTes3DispatchFixture.Plugin().Length);
    }
}
