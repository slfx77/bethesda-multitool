using System.Collections;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Where a Battlespire install's records sit in the record tree and in <c>stats</c> (BS-RECORDS-POLISH, look 114
///     ticket B1: BattlespireRecordCategories through ClassicRecordCategories.RowsFor): texts under Quests &amp;
///     Dialogue, levels and meshes under World Objects, images under Graphics, for Battlespire's load only. Before, the
///     four sat under "Other Records" as BMSH, BIMG, BTXT and BLVL. The tree builder is App code no test compiles, so
///     these pin what it calls. Every fixture type has a different count, so a row that names the wrong type shows as a
///     wrong count.
/// </summary>
public sealed class BattlespireRecordCategoriesTests
{
    private static readonly (string Type, string Tree, string Name, string Stats)[] ExpectedRows =
    [
        ("BTXT", "Quests & Dialogue", "Texts", "Quests & Dialogue"),
        ("BROW", "Quests & Dialogue", "Talk rows", "Quests & Dialogue"),
        ("BLVL", "World Objects", "Levels", "World"),
        ("BMSH", "World Objects", "Meshes", "World"),
        ("BIMG", "Graphics", "Images", "Graphics & Audio")
    ];

    private static readonly (string Type, int Count)[] Counts =
    [
        ("BMSH", 3),
        ("BIMG", 5),
        ("BTXT", 4),
        ("BROW", 6),
        ("BLVL", 2),
        ("BXYZ", 1)
    ];

    private static readonly (string Name, int Count)[] ExpectedTexts = [("Texts", 4), ("Talk rows", 6)];

    private static readonly (string Name, int Count)[] ExpectedWorld = [("Levels", 2), ("Meshes", 3)];

    private static readonly (string Name, int Count)[] ExpectedGraphics = [("Images", 5)];

    private static readonly string[] LeftOver = ["BXYZ"];

    private static readonly (string Category, string Type, int Count)[] ExpectedStats =
    [
        ("Quests & Dialogue", "BTXT", 4),
        ("Quests & Dialogue", "BROW", 6),
        ("World", "BLVL", 2),
        ("World", "BMSH", 3),
        ("Graphics & Audio", "BIMG", 5),
        ("Other", "BXYZ", 1)
    ];

    /// <summary>
    ///     The four rows, in the record tree's category order (Quests &amp; Dialogue, World Objects, Graphics, each a
    ///     category whose builder line calls Synthesized), under existing <c>stats</c> headings. Near misses: a row in
    ///     a category the builder never asks (the type would stay in Other Records), BTXT under "Text" (Daggerfall's
    ///     label), the images under "Audio".
    /// </summary>
    [Fact]
    public void ABattlespireLoad_PlacesItsTypes()
    {
        var rows = ClassicRecordCategories.RowsFor(new RecordCollection { Game = BethesdaGame.Battlespire });

        Assert.Same(BattlespireRecordCategories.Rows, rows);
        Assert.Equal(ExpectedRows, rows.Select(row => (row.RecordType, row.TreeCategory, row.TypeName,
            row.StatsCategory)));
    }

    /// <summary>
    ///     The tree takes each type under its category and leaves only a type no row names for "Other Records". Near
    ///     miss: a group left in the catch-all, listed twice.
    /// </summary>
    [Fact]
    public void TheTree_TakesEachTypeUnderItsCategory()
    {
        var records = new RecordCollection { Game = BethesdaGame.Battlespire };
        var byType = ByType();

        Assert.Empty(ClassicRecordCategories.TakeTreeGroups(records, "Characters", byType));
        Assert.Equal(ExpectedTexts, Project(ClassicRecordCategories.TakeTreeGroups(records, "Quests & Dialogue",
            byType)));
        Assert.Equal(ExpectedWorld, Project(ClassicRecordCategories.TakeTreeGroups(records, "World Objects", byType)));
        Assert.Equal(ExpectedGraphics, Project(ClassicRecordCategories.TakeTreeGroups(records, "Graphics", byType)));
        Assert.Empty(ClassicRecordCategories.TakeTreeGroups(records, "Audio", byType));
        Assert.Equal(LeftOver, byType.Keys);
    }

    /// <summary>
    ///     <c>stats</c> prints the four under the table's headings, in the table's order, and a type the table does not
    ///     name under "Other". Near miss: HEAD's output, every type under "Other" by count.
    /// </summary>
    [Fact]
    public void Stats_PrintsTheTypesUnderTheTableHeadings()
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

        var records = new RecordCollection { Game = BethesdaGame.Battlespire, GenericRecords = generic };

        Assert.Equal(ExpectedStats, StatsCommand.BuildCategories(records));
    }

    /// <summary>
    ///     No other game takes the table, the other XnGine games included. Near miss: an arm keyed on the engine.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Daggerfall)]
    [InlineData(BethesdaGame.Redguard)]
    [InlineData(BethesdaGame.Arena)]
    [InlineData(BethesdaGame.Unknown)]
    public void NoOtherGameTakesTheTable(BethesdaGame game)
    {
        Assert.DoesNotContain(ClassicRecordCategories.RowsFor(new RecordCollection { Game = game }),
            row => row.RecordType is "BTXT" or "BROW" or "BLVL" or "BMSH" or "BIMG");
    }

    private static Dictionary<string, IList> ByType()
    {
        var byType = new Dictionary<string, IList>(StringComparer.Ordinal);
        foreach (var (type, count) in Counts)
        {
            var records = new List<GenericEsmRecord>();
            for (var i = 0; i < count; i++)
            {
                records.Add(new GenericEsmRecord { RecordType = type, FormId = (uint)i + 1 });
            }

            byType[type] = records;
        }

        return byType;
    }

    private static (string Name, int Count)[] Project((string Name, IList Records)[] groups)
    {
        return groups.Select(group => (group.Name, group.Records.Count)).ToArray();
    }
}
