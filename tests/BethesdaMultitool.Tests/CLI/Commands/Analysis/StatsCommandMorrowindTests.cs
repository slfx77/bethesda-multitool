using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Analysis;

/// <summary>
///     <c>stats</c> on a Morrowind plugin since P3-2 (design P3 section 3.4, a stated CLI change, as the review ruled
///     it): the generic SSCR records print under "Quests &amp; Dialogue" and PGRD under "World", each right after the
///     last line of its heading, so no heading is printed twice; DIAL and INFO, which the typed topics and responses
///     already print, are not printed again; a type no table names stays under "Other". The TES3 parser keeps CELL and
///     LAND out of the generic records, so in a real Morrowind load only DIAL, INFO, SSCR and PGRD are concerned.
///     Daggerfall's output is pinned unchanged by StatsCommandClassicCategoryTests.
/// </summary>
public sealed class StatsCommandMorrowindTests
{
    // Every type a different count, so a row that names the wrong type shows as a wrong count.
    private static readonly (string Type, int Count)[] Counts =
    [
        ("DIAL", 1),
        ("INFO", 2),
        ("SSCR", 3),
        ("CELL", 4),
        ("LAND", 5),
        ("PGRD", 6),
        ("STAT", 7)
    ];

    // No typed line at all: each table row goes to the end of the list, in the table's order.
    private static readonly (string Category, string Type, int Count)[] ExpectedGenericOnly =
    [
        ("Quests & Dialogue", "DIAL", 1),
        ("Quests & Dialogue", "INFO", 2),
        ("Quests & Dialogue", "SSCR", 3),
        ("World", "CELL", 4),
        ("World", "LAND", 5),
        ("World", "PGRD", 6),
        ("Other", "STAT", 7)
    ];

    // Before P3-2 every generic type of a Morrowind plugin printed under "Other", by count descending.
    private static readonly (string Category, string Type, int Count)[] UnplacedOrder =
    [
        ("Other", "STAT", 7),
        ("Other", "PGRD", 6),
        ("Other", "LAND", 5),
        ("Other", "CELL", 4),
        ("Other", "SSCR", 3),
        ("Other", "INFO", 2),
        ("Other", "DIAL", 1)
    ];

    private static readonly (string Type, int Count)[] RealShapeCounts =
    [
        ("DIAL", 1),
        ("INFO", 2),
        ("SSCR", 3),
        ("PGRD", 6),
        ("STAT", 7)
    ];

    // A load's shape: the typed topics (1), responses (2) and one worldspace print first; SSCR joins the one
    // "Quests & Dialogue" block after INFO, PGRD the one "World" block after WRLD; DIAL and INFO are listed once.
    private static readonly (string Category, string Type, int Count)[] ExpectedRealShape =
    [
        ("Quests & Dialogue", "DIAL", 1),
        ("Quests & Dialogue", "INFO", 2),
        ("Quests & Dialogue", "SSCR", 3),
        ("World", "WRLD", 1),
        ("World", "PGRD", 6),
        ("Other", "STAT", 7)
    ];

    /// <summary>
    ///     The six types print under the table's headings in its order. Near misses: Morrowind given no table (every
    ///     line under "Other", the order this test also pins for another game), or a row under the wrong heading.
    /// </summary>
    [Fact]
    public void Morrowind_PrintsItsTypesUnderTheTableHeadings()
    {
        Assert.Equal(ExpectedGenericOnly,
            StatsCommand.BuildCategories(Collection(BethesdaGame.Morrowind, Counts)));
        Assert.Equal(UnplacedOrder, StatsCommand.BuildCategories(Collection(BethesdaGame.Oblivion, Counts)));
    }

    /// <summary>
    ///     With the typed topics, responses and a worldspace present, as in a real load: DIAL and INFO once (the typed
    ///     lines), SSCR inside the one "Quests &amp; Dialogue" block, PGRD inside the one "World" block. Near misses:
    ///     DIAL and INFO listed twice (the first staging), SSCR or PGRD appended after the last line so that their
    ///     heading prints a second time.
    /// </summary>
    [Fact]
    public void Morrowind_WithTypedLines_ListsEachTypeOnceUnderOneHeading()
    {
        var records = Collection(BethesdaGame.Morrowind, RealShapeCounts) with
        {
            DialogTopics = [new DialogTopicRecord { FormId = 1 }],
            Dialogues = [new DialogueRecord { FormId = 2 }, new DialogueRecord { FormId = 3 }],
            Worldspaces = [new WorldspaceRecord { FormId = 4 }]
        };

        var printed = StatsCommand.BuildCategories(records);

        Assert.Equal(ExpectedRealShape, printed);
        Assert.Equal(printed.Select(line => line.Category).Distinct().Count(),
            printed.Select((line, index) => (line.Category, index))
                .Count(entry => entry.index == 0 || printed[entry.index - 1].Category != entry.Category));
    }

    private static RecordCollection Collection(BethesdaGame game, (string Type, int Count)[] counts)
    {
        var generic = new List<GenericEsmRecord>();
        uint formId = 100;
        foreach (var (type, count) in counts)
        {
            for (var i = 0; i < count; i++)
            {
                generic.Add(new GenericEsmRecord { RecordType = type, FormId = ++formId });
            }
        }

        return new RecordCollection
        {
            Game = game,
            IsTes3 = game == BethesdaGame.Morrowind,
            GenericRecords = generic
        };
    }
}
