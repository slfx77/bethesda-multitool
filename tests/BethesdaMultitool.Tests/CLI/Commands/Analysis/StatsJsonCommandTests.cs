using System.Text;
using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Analysis;

/// <summary>
///     <c>stats --json</c> and the app's Overview read one record breakdown (RecordBreakdown, moved to Core from the
///     app's helpers): the totals line, the category cards and the card of unparsed types.
/// </summary>
public sealed class StatsJsonCommandTests
{
    private const uint NpcId = 0x00010001;

    /// <summary>
    ///     The totals line names what happened to the records by the kind of source: a plugin's are parsed, a dump's
    ///     reconstructed, a classic install's synthesized; the unparsed card's title follows the same split.
    /// </summary>
    [Fact]
    public void TheTotalsLineNamesWhatHappenedToTheRecords()
    {
        var records = new RecordCollection { TotalRecordsProcessed = 7 };

        Assert.StartsWith("Total Records Processed: 7    Parsed: ",
            RecordBreakdown.TotalsText(records, AnalysisFileType.EsmFile), StringComparison.Ordinal);
        Assert.StartsWith("Total Records Processed: 7    Reconstructed: ",
            RecordBreakdown.TotalsText(records, AnalysisFileType.Minidump), StringComparison.Ordinal);
        var classic = RecordBreakdown.TotalsText(records, AnalysisFileType.ClassicGameData);
        Assert.StartsWith("Synthesized: ", classic, StringComparison.Ordinal);
        Assert.EndsWith(" records from the install", classic, StringComparison.Ordinal);
        Assert.Equal("Other (not parsed)", RecordBreakdown.UnparsedTitle(true));
        Assert.Equal("Other (not reconstructed)", RecordBreakdown.UnparsedTitle(false));
    }

    /// <summary>
    ///     A generic record of a type a card names counts on that card (BSGN as Birthsigns); a type no card names is
    ///     kept on the Other Records card. Near miss: BSGN counted twice, again under Other Records.
    /// </summary>
    [Fact]
    public void TheCardsCountGenericRecordsAndKeepUnmappedTypesUnderOtherRecords()
    {
        var records = new RecordCollection
        {
            GenericRecords =
            [
                new GenericEsmRecord { RecordType = "BSGN", FormId = 1 },
                new GenericEsmRecord { RecordType = "PGRD", FormId = 2 },
                new GenericEsmRecord { RecordType = "PGRD", FormId = 3 }
            ]
        };

        var cards = RecordBreakdown.Categories(records);

        var characters = Assert.Single(cards, card => card.Name == "Characters");
        Assert.Equal(1, Assert.Single(characters.Records, row => row.Label == "Birthsigns").Count);
        var other = Assert.Single(cards, card => card.Name == "Other Records");
        var pathGrid = Assert.Single(other.Records);
        Assert.Equal("PGRD", pathGrid.Label);
        Assert.Equal(2, pathGrid.Count);
    }

    /// <summary>Unparsed types are listed by count, the largest first.</summary>
    [Fact]
    public void UnparsedTypesAreListedByCountDescending()
    {
        var rows = RecordBreakdown.Unparsed(new Dictionary<string, int>
        {
            ["IDLM"] = 1,
            ["NAVM"] = 5,
            ["PWAT"] = 3
        });

        Assert.Equal("NAVM|PWAT|IDLM", string.Join("|", rows.Select(row => row.Label)));
    }

    /// <summary>
    ///     The shipped exe writes the Overview of a plugin as one document on stdout: its totals line, the Characters
    ///     card with the NPC counted and no row that counts 0. Near misses: a resolver or log line on stdout; the
    ///     card's empty rows written (Creatures 0).
    /// </summary>
    [Fact]
    public async Task TheShippedExeWritesTheOverviewAsJson()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = CliExeRunner.WriteFalloutNvEsm(directory, Fixture());

        var run = await CliExeRunner.RunAsync(["stats", plugin, "--json"], cancellationToken);

        Assert.True(run.ExitCode == 0, run.Describe());
        using var document = JsonDocument.Parse(run.StandardOutput);
        var root = document.RootElement;
        Assert.Equal("EsmFile", root.GetProperty("fileType").GetString());
        Assert.Equal("FalloutNewVegas", root.GetProperty("game").GetString());
        var overview = root.GetProperty("overview");
        Assert.StartsWith("Total Records Processed: ", overview.GetProperty("totals").GetString(),
            StringComparison.Ordinal);
        var characters = overview.GetProperty("cards").EnumerateArray()
            .Single(card => card.GetProperty("title").GetString() == "Characters");
        var row = Assert.Single(characters.GetProperty("rows").EnumerateArray());
        Assert.Equal("NPCs", row.GetProperty("label").GetString());
        Assert.Equal(1, row.GetProperty("count").GetInt32());
        Assert.True(root.GetProperty("totalParsed").GetInt32() >= 1);
    }

    /// <summary>
    ///     <c>-o</c> needs <c>--json</c> and names a new file: without <c>--json</c> it is refused and nothing is
    ///     written; an existing file is refused and kept.
    /// </summary>
    [Fact]
    public async Task OutputNeedsJsonAndNeverReplacesAFile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = CliExeRunner.WriteFalloutNvEsm(directory, Fixture());
        var fresh = Path.Combine(directory.Path, "fresh.json");
        var existing = Path.Combine(directory.Path, "stats.json");
        await File.WriteAllTextAsync(existing, "keep", cancellationToken);

        var withoutJson = await CliExeRunner.RunAsync(["stats", plugin, "-o", fresh], cancellationToken);
        var replacing = await CliExeRunner.RunAsync(["stats", plugin, "--json", "-o", existing], cancellationToken);

        Assert.True(withoutJson.ExitCode == 1, withoutJson.Describe());
        Assert.Contains(CliText.Get("Cli_Stats_OutputNeedsJson"), withoutJson.StandardError, StringComparison.Ordinal);
        Assert.False(File.Exists(fresh));
        Assert.True(replacing.ExitCode == 1, replacing.Describe());
        Assert.Contains(CliText.Format("Cli_Stats_OutputExists", existing), replacing.StandardError,
            StringComparison.Ordinal);
        Assert.Equal("keep", await File.ReadAllTextAsync(existing, cancellationToken));
    }

    private static EsmTestFileBuilder Fixture() =>
        new EsmTestFileBuilder()
            .AddTopLevelGrup("NPC_",
                EsmTestFileBuilder.BuildRecord("NPC_", NpcId, 0,
                    ("EDID", Z("StatsTestNpc")),
                    ("FULL", Z("Stats Test Npc"))));

    private static byte[] Z(string value) => Encoding.ASCII.GetBytes(value + "\0");
}
