using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Analysis;

/// <summary>
///     <c>stats</c> on a classic game's synthesized records: Daggerfall's types print under the headings of
///     Daggerfall's own table, in the table's order, and a type the table does not name stays under "Other"; every
///     other game keeps all of its generic types under "Other", by count descending, then by signature.
/// </summary>
public sealed class StatsCommandClassicCategoryTests
{
    // Every type a different count, so a row that names the wrong type shows as a wrong count.
    private static readonly (string Type, int Count)[] Counts =
    [
        ("DQST", 1),
        ("DBOK", 2),
        ("DTXT", 3),
        ("DLOC", 4),
        ("DBLK", 5),
        ("DMSH", 6),
        ("DREG", 7),
        ("DVID", 8),
        ("DSND", 9),
        ("DMUS", 10),
        ("DCRT", 11),
        ("DXYZ", 1)
    ];

    private static readonly (string Category, string Type, int Count)[] ExpectedDaggerfall =
    [
        ("Characters", "DCRT", 11),
        ("Quests & Dialogue", "DQST", 1),
        ("Quests & Dialogue", "DBOK", 2),
        ("Quests & Dialogue", "DTXT", 3),
        ("World", "DLOC", 4),
        ("World", "DBLK", 5),
        ("World", "DMSH", 6),
        ("World", "DREG", 7),
        ("Graphics & Audio", "DVID", 8),
        ("Graphics & Audio", "DSND", 9),
        ("Graphics & Audio", "DMUS", 10),
        ("Other", "DXYZ", 1)
    ];

    private static readonly (string Category, string Type, int Count)[] ExpectedOtherGame =
    [
        ("Other", "DCRT", 11),
        ("Other", "DMUS", 10),
        ("Other", "DSND", 9),
        ("Other", "DVID", 8),
        ("Other", "DREG", 7),
        ("Other", "DMSH", 6),
        ("Other", "DBLK", 5),
        ("Other", "DLOC", 4),
        ("Other", "DTXT", 3),
        ("Other", "DBOK", 2),
        ("Other", "DQST", 1),
        ("Other", "DXYZ", 1)
    ];

    [Fact]
    public void Daggerfall_PrintsItsTypesUnderTheTableHeadings()
    {
        var records = Collection(BethesdaGame.Daggerfall);

        Assert.Equal(ExpectedDaggerfall, StatsCommand.BuildCategories(records));
    }

    [Fact]
    public void OtherGames_KeepEveryGenericTypeUnderOther()
    {
        var records = Collection(BethesdaGame.Dawnstar);

        Assert.Equal(ExpectedOtherGame, StatsCommand.BuildCategories(records));
    }

    private static RecordCollection Collection(BethesdaGame game)
    {
        var generic = new List<GenericEsmRecord>();
        uint formId = 0;
        foreach (var (type, count) in Counts)
        {
            for (var i = 0; i < count; i++)
            {
                generic.Add(new GenericEsmRecord { RecordType = type, FormId = ++formId });
            }
        }

        return new RecordCollection
        {
            Game = game,
            GenericRecords = generic
        };
    }
}
