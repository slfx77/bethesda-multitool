using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Daggerfall's record category table and the function the record tree takes its groups through. The tree
///     builder itself is App code no test compiles, so these pin what it calls: each of the ten synthesized types
///     under its category and label, consumed from the builder's by-type map, and every other game untouched.
///     Every fixture type has a different count, so a row that names the wrong type shows as a wrong count.
/// </summary>
public sealed class ClassicRecordCategoriesTests
{
    // The record tree's categories in the order EsmBrowserTreeBuilder.BuildTree adds them.
    private static readonly string[] TreeCategories =
    [
        "Characters",
        "AI",
        "Quests & Dialogue",
        "Items",
        "Abilities",
        "World Objects",
        "Game Data",
        "Graphics",
        "Audio",
        "Misc Data"
    ];

    // The headings StatsCommand.BuildCategories prints its typed rows under.
    private static readonly string[] StatsHeadings =
    [
        "Characters",
        "Quests & Dialogue",
        "Items",
        "Abilities",
        "World",
        "Game Data",
        "AI",
        "Graphics & Audio"
    ];

    private static readonly string[] ExpectedTypesInOrder =
    [
        "DQST",
        "DBOK",
        "DTXT",
        "DLOC",
        "DBLK",
        "DMSH",
        "DREG",
        "DVID",
        "DSND",
        "DMUS"
    ];

    private static readonly string[] ExpectedCategoriesInOrder =
    [
        "Quests & Dialogue",
        "World Objects",
        "Graphics",
        "Audio"
    ];

    private static readonly string[] CategoriesWithoutDaggerfallRows =
    [
        "Characters",
        "AI",
        "Items",
        "Abilities",
        "Game Data",
        "Misc Data"
    ];

    private static readonly (string Name, int Count)[] ExpectedQuestsAndDialogue =
    [
        ("Quests", 1),
        ("Books", 2),
        ("Text", 3)
    ];

    private static readonly (string Name, int Count)[] ExpectedWorldObjects =
    [
        ("Locations", 4),
        ("Blocks", 5),
        ("Meshes", 6),
        ("Regions", 7)
    ];

    private static readonly (string Name, int Count)[] ExpectedGraphics =
    [
        ("Movies", 8)
    ];

    private static readonly (string Name, int Count)[] ExpectedAudio =
    [
        ("Sounds", 9),
        ("Music", 10)
    ];

    private static readonly (string Name, int Count)[] ExpectedBooksOnly =
    [
        ("Books", 2)
    ];

    private static readonly string[] LeftOverTypes =
    [
        "DXYZ"
    ];

    [Fact]
    public void EveryDaggerfallRecordTypeHasExactlyOneRow()
    {
        var sourceTypes = typeof(DaggerfallRecordSource)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string) &&
                        f.Name.EndsWith("RecordType", StringComparison.Ordinal))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var tableTypes = DaggerfallRecordCategories.Rows.Select(r => r.RecordType).ToArray();

        Assert.Equal(10, sourceTypes.Length);
        Assert.Equal(sourceTypes, tableTypes.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(ExpectedTypesInOrder, tableTypes);
        Assert.Equal(tableTypes.Length, tableTypes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void EveryRowNamesAnExistingTreeCategoryAndStatsHeading()
    {
        foreach (var row in DaggerfallRecordCategories.Rows)
        {
            Assert.Contains(row.TreeCategory, TreeCategories);
            Assert.Contains(row.StatsCategory, StatsHeadings);
        }

        var firstOccurrences = new List<string>();
        foreach (var row in DaggerfallRecordCategories.Rows)
        {
            if (!firstOccurrences.Contains(row.TreeCategory, StringComparer.Ordinal))
            {
                firstOccurrences.Add(row.TreeCategory);
            }
        }

        Assert.Equal(ExpectedCategoriesInOrder, firstOccurrences);

        // The rows' tree categories never step back in the builder's order: a subsequence of TreeCategories.
        var positions = DaggerfallRecordCategories.Rows
            .Select(r => Array.IndexOf(TreeCategories, r.TreeCategory))
            .ToArray();
        Assert.Equal(positions.Order().ToArray(), positions);
    }

    [Fact]
    public void TakeTreeGroups_Daggerfall_PlacesEachTypeUnderItsCategory()
    {
        var byType = Ten();
        var questList = byType["DQST"];

        var groups = new Dictionary<string, (string Name, IList Records)[]>(StringComparer.Ordinal);
        foreach (var category in TreeCategories)
        {
            groups[category] = ClassicRecordCategories.TakeTreeGroups(BethesdaGame.Daggerfall, category, byType);
        }

        Assert.Equal(ExpectedQuestsAndDialogue, Project(groups["Quests & Dialogue"]));
        Assert.Equal(ExpectedWorldObjects, Project(groups["World Objects"]));
        Assert.Equal(ExpectedGraphics, Project(groups["Graphics"]));
        Assert.Equal(ExpectedAudio, Project(groups["Audio"]));
        foreach (var category in CategoriesWithoutDaggerfallRows)
        {
            Assert.Empty(groups[category]);
        }

        Assert.Equal(LeftOverTypes, byType.Keys.ToArray());
        Assert.Same(questList, groups["Quests & Dialogue"][0].Records);
    }

    [Fact]
    public void TakeTreeGroups_NeverYieldsAnEmptyRow()
    {
        var byType = ByType(("DQST", 0), ("DBOK", 2));

        var groups = ClassicRecordCategories.TakeTreeGroups(BethesdaGame.Daggerfall, "Quests & Dialogue", byType);

        Assert.Equal(ExpectedBooksOnly, Project(groups));
        Assert.Empty(byType);
    }

    [Theory]
    [InlineData(BethesdaGame.Dawnstar)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Arena)]
    [InlineData(BethesdaGame.Unknown)]
    public void TakeTreeGroups_OtherGamesTakeNothing(BethesdaGame game)
    {
        var byType = Ten();

        foreach (var category in TreeCategories)
        {
            Assert.Empty(ClassicRecordCategories.TakeTreeGroups(game, category, byType));
        }

        Assert.Equal(11, byType.Count);
        Assert.Empty(ClassicRecordCategories.RowsFor(game));
    }

    private static Dictionary<string, IList> Ten()
    {
        return ByType(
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
            ("DXYZ", 1));
    }

    private static Dictionary<string, IList> ByType(params (string Type, int Count)[] counts)
    {
        var byType = new Dictionary<string, IList>(StringComparer.Ordinal);
        foreach (var (type, count) in counts)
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
        return groups.Select(g => (g.Name, g.Records.Count)).ToArray();
    }
}
