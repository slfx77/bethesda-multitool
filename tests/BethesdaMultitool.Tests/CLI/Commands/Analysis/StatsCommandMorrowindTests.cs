using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Analysis;

/// <summary>
///     <c>stats</c> on a Morrowind plugin FILE, loaded the way the command loads it (UnifiedAnalyzer.AnalyzeAsync,
///     StatsCommand.RunStatsAsync), then laid out by StatsCommand.BuildCategories, the list DisplayStats prints: the
///     generic SSCR records print under "Quests &amp; Dialogue" and PGRD under "World", each right after the last line
///     of its heading; DIAL and INFO, which the typed topics and responses already print, are not printed again; a type
///     no table names stays under "Other". The tests of the first staging handed BuildCategories a collection whose
///     game was Morrowind; a real Morrowind plugin then loaded with an Unknown game (the file analyzer read a TES4
///     header only) and IsTes3 set, so the table never applied to a real file (stats on Morrowind.esm, build 28: DIAL
///     and INFO twice, PGRD under Other). Since MW-GAME-IDENTITY the loader sets the game Morrowind too, so this file
///     route no longer tells "the table chosen by records.Game" from "chosen by the TES3 framing": that near miss is
///     caught by the hand-built IsTes3 collections of ClassicRecordCategoriesTests. Daggerfall's output is pinned
///     unchanged by StatsCommandClassicCategoryTests, Oblivion PSP's by OblivionPspStringRecordsTests.
/// </summary>
public sealed class StatsCommandMorrowindTests
{
    private const string Dialogue = "Quests & Dialogue";

    // The typed topic and responses and the typed interior cell print first; SSCR joins the one Quests & Dialogue
    // block after INFO, PGRD the one World block after CELL; the rest of the generic types stay under Other, by count
    // descending (SCPT 6, BOOK 5, the TES3 header 1).
    private static readonly (string Category, string Type, int Count)[] ExpectedFromFile =
    [
        (Dialogue, "DIAL", Tes3CategoryPlugin.Topics),
        (Dialogue, "INFO", Tes3CategoryPlugin.Responses),
        (Dialogue, "SSCR", Tes3CategoryPlugin.StartScripts),
        ("World", "CELL", 1),
        ("World", "PGRD", Tes3CategoryPlugin.PathGrids),
        ("Other", "SCPT", Tes3CategoryPlugin.Scripts),
        ("Other", "BOOK", Tes3CategoryPlugin.Books),
        ("Other", "TES3", 1)
    ];

    private static readonly (string Type, int Count)[] PluginGameCounts =
    [
        ("DIAL", 1),
        ("INFO", 2),
        ("SSCR", 3),
        ("PGRD", 4),
        ("STAT", 5)
    ];

    // A plugin game's generic records, whatever their signatures, stay under "Other", by count descending.
    private static readonly (string Category, string Type, int Count)[] PluginGameOrder =
    [
        ("Other", "STAT", 5),
        ("Other", "PGRD", 4),
        ("Other", "SSCR", 3),
        ("Other", "INFO", 2),
        ("Other", "DIAL", 1)
    ];

    /// <summary>
    ///     The plugin written to a file and loaded as <c>stats</c> loads it: each type once, SSCR in the one Quests
    ///     &amp; Dialogue block, PGRD in the one World block, no heading printed twice. Fails on the code of b2ae0291c:
    ///     the table was chosen by records.Game, then Unknown for the file, so DIAL and INFO printed a second time and
    ///     SSCR and PGRD printed under Other. Near misses: a table row appended after the last line (its heading opened
    ///     a second time), DIAL and INFO listed twice. A table chosen by the game label is no longer a near miss here:
    ///     since MW-GAME-IDENTITY the file loads as Morrowind, so that label gives the same table.
    /// </summary>
    [Fact]
    public async Task AMorrowindPluginFile_ListsEachTypeOnceUnderOneHeading()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = await Tes3CategoryPlugin.WriteAsync(directory.Path, cancellationToken);

        using var result = await UnifiedAnalyzer.AnalyzeAsync(path, null, cancellationToken);
        Assert.True(result.Records.IsTes3);

        var printed = StatsCommand.BuildCategories(result.Records);

        Assert.Equal(ExpectedFromFile, printed);
        Assert.Equal(printed.Count, printed.Select(line => line.Type).Distinct(StringComparer.Ordinal).Count());
        var headings = Headings(printed);
        Assert.Equal(headings.Length, headings.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     A plugin game's load (Oblivion, no TES3 framing) keeps DIAL, INFO, SSCR and PGRD generic records under
    ///     "Other": only a TES3 load takes Morrowind's table. Near miss: a table chosen by signature.
    /// </summary>
    [Fact]
    public void APluginGameLoad_KeepsTheseSignaturesUnderOther()
    {
        var generic = new List<GenericEsmRecord>();
        uint formId = 100;
        foreach (var (type, count) in PluginGameCounts)
        {
            for (var i = 0; i < count; i++)
            {
                generic.Add(new GenericEsmRecord { RecordType = type, FormId = ++formId });
            }
        }

        var records = new RecordCollection
        {
            Game = BethesdaGame.Oblivion,
            GenericRecords = generic
        };

        Assert.Equal(PluginGameOrder, StatsCommand.BuildCategories(records));
    }

    /// <summary>The headings DisplayStats prints: a line's category when it differs from the line before.</summary>
    private static string[] Headings(List<(string Category, string Type, int Count)> printed)
    {
        return
        [
            .. printed
                .Where((line, index) => index == 0 ||
                                        !string.Equals(printed[index - 1].Category, line.Category,
                                            StringComparison.Ordinal))
                .Select(line => line.Category)
        ];
    }
}
