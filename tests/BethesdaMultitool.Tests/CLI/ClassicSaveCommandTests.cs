using BethesdaMultitool.CLI.Commands.Save;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using BethesdaMultitool.Tests.Core.Formats.SaveGame;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicSaveCommandTests
{
    [Fact]
    public async Task EmptyDirectoryReportsAnUnrecognizedSlotWithoutWritingAReport()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var output = Path.Combine(temp.Path, "report");
        var (exit, _) = await SemanticTes3CommandInvoker.InvokeAsync(SaveCommand.Create(),
            ["report", temp.Path, "-o", output], TestContext.Current.CancellationToken);
        Assert.Equal(1, exit);
        Assert.False(Directory.Exists(output));
    }

    [Theory]
    [InlineData("SAVEGAME.00")]
    [InlineData("SAVETREE.DAT")]
    public async Task ModernSaveWithClassicNameKeepsItsOriginalDecoder(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        using var temp = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(temp.Path, name);
        await File.WriteAllBytesAsync(path, SaveFileParserTests.BuildCompletePayload("ENGLISH"), token);
        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SaveCommand.Create(), ["decode", path], token);
        Assert.Equal(0, exit);
        Assert.Contains("Decode Statistics", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public async Task ReportCollisionPreservesRetailInputAndWritesNoSibling()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var slot = RealAssetPaths.Classics.Fallout1SaveSlot();
        Assert.SkipWhen(slot is null, RealAssetPaths.SkipMessage("a retail Fallout save slot"));
        using var temp = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(temp.Path, "save_fields.csv");
        var original = await File.ReadAllBytesAsync(Path.Combine(slot, "SAVE.DAT"), token);
        await File.WriteAllBytesAsync(input, original, token);
        var (exit, _) = await SemanticTes3CommandInvoker.InvokeAsync(SaveCommand.Create(),
            ["report", input, "-o", temp.Path], token);
        Assert.Equal(1, exit);
        Assert.Equal(original, await File.ReadAllBytesAsync(input, token));
        Assert.False(File.Exists(Path.Combine(temp.Path, "save_summary.txt")));
    }

    [Theory]
    [InlineData("report")]
    [InlineData("reports")]
    [Trait("Category", BucketBTestGuard.Category)]
    public async Task FalloutSlotDecodeAndReportExposeTheSameRetailFields(string spelling)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var slot = RealAssetPaths.Classics.Fallout1SaveSlot();
        Assert.SkipWhen(slot is null, RealAssetPaths.SkipMessage("a retail Fallout save slot"));

        using var temp = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(slot, "SAVE.DAT");
        var (decodeExit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SaveCommand.Create(),
            ["decode", input], token);
        var (reportExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(SaveCommand.Create(),
            [spelling, slot, "-o", temp.Path], token);
        Assert.Equal(0, decodeExit);
        Assert.Equal(0, reportExit);
        var summary = await File.ReadAllTextAsync(Path.Combine(temp.Path, "save_summary.txt"), token);
        var csv = await File.ReadAllTextAsync(Path.Combine(temp.Path, "save_fields.csv"), token);
        // Compare with the owning reader. A different live Steam save can have a different player and map.
        var save = BethesdaMultitool.Core.Formats.Fallout.FalloutSaveFile.Parse(
            await File.ReadAllBytesAsync(input, token), Path.GetFileName(input));
        Assert.Contains(save.PlayerName, text, StringComparison.Ordinal);
        Assert.Contains(save.MapName, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(save.PlayerName, summary, StringComparison.Ordinal);
        Assert.Contains(save.MapName, csv, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("Section,Field,Value", csv, StringComparison.Ordinal);
    }
}
