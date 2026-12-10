using System.Globalization;
using BethesdaMultitool.CLI.Commands.Save;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Travels.Saves;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The save commands on a J2ME Travels store, synthetic (<see cref="TravelsSaveFixture" />). A numbered record
///     folder's source is the folder itself, which no report file can overwrite, so a second report into the same
///     folder must succeed; a named game install that does not exist is refused.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class TravelsSaveCommandTests
{
    [Fact]
    public async Task ANumberedRecordFolderReportsTwiceIntoTheSameFolder()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateDirectory(Path.Combine(temp.Path, "export")).FullName;
        foreach (var (id, bytes) in TravelsSaveFixture.StormholdRecords())
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, id.ToString(CultureInfo.InvariantCulture)), bytes, token);
        }

        var output = Path.Combine(temp.Path, "report");
        for (var run = 1; run <= 2; run++)
        {
            var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SaveCommand.Create(),
                ["report", folder, "-o", output], token);
            Assert.True(exit == 0, $"run {run}: exit {exit}: {text}");
        }

        var summary = await File.ReadAllTextAsync(Path.Combine(output, "save_summary.txt"), token);
        Assert.Contains("Numbered record files", summary, StringComparison.Ordinal);
        // A numbered folder carries no store name: the folder's own name stands in for it.
        Assert.Contains("Save,Store,export", await File.ReadAllTextAsync(Path.Combine(output, "save_fields.csv"), token),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStoreDecodesAndAMissingGameInstallIsRefused()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var metadata = TravelsSaveFixture.WriteFreeJ2me(Path.Combine(temp.Path, "rms"), "save1",
            TravelsSaveFixture.StoreName, 1_000, TravelsSaveFixture.StormholdRecords());

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SaveCommand.Create(), ["decode", metadata], token);
        Assert.Equal(0, exit);
        Assert.Contains("es_gamestate4711", text, StringComparison.Ordinal);
        Assert.Contains("FreeJ2ME-Plus record store", text, StringComparison.Ordinal);

        var missing = Path.Combine(temp.Path, "no-such-game");
        (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SaveCommand.Create(),
            ["decode", metadata, "--game", missing], token);
        Assert.Equal(1, exit);
        Assert.Contains("Game install not found", text, StringComparison.Ordinal);
        Assert.Contains("no-such-game", text, StringComparison.Ordinal);
    }
}
