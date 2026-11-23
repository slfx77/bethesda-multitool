using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Daggerfall's and Morrowind's record category tables and the function the record tree takes its groups through
///     (Morrowind's response rows also name their topic through Tes3RecordCategories.TopicNamesByResponse). The tree
///     builder itself is App code no test compiles, so these pin what it calls: each synthesized type
///     under its category and label, consumed from the builder's by-type map, and every other game untouched.
///     Every fixture type has a different count, so a row that names the wrong type shows as a wrong count. The table
///     is chosen from a collection built by hand: Daggerfall's install with its game, as ClassicGameAnalyzer loads it,
///     and a Morrowind plugin with IsTes3 set and an Unknown game, the state the file loader built before
///     MW-GAME-IDENTITY (it now sets Morrowind too); that state keeps "the table chosen by the game label" a near miss
///     the loader route can no longer show. A Morrowind plugin FILE through the real loader:
///     Tes3RecordCategoriesLoadTests.
/// </summary>
public sealed class ClassicRecordCategoriesTests
{
    // Daggerfall's install as ClassicGameAnalyzer loads it: the game set, no TES3 framing.
    private static readonly RecordCollection Daggerfall = new() { Game = BethesdaGame.Daggerfall };

    // TES3 framing with no game (the file loader's state before MW-GAME-IDENTITY): the table follows the framing.
    private static readonly RecordCollection Tes3Load = new() { IsTes3 = true };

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
        "DCRT",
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
        "Characters",
        "Quests & Dialogue",
        "World Objects",
        "Graphics",
        "Audio"
    ];

    private static readonly string[] CategoriesWithoutDaggerfallRows =
    [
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

    // The categories whose EsmBrowserTreeBuilder line calls Synthesized (:99, :146, :178, :189).
    private static readonly string[] SynthesizedCategories =
    [
        "Characters",
        "Quests & Dialogue",
        "World Objects",
        "Graphics",
        "Audio"
    ];

    private static readonly ClassicRecordCategoryRow[] ExpectedMorrowindRows =
    [
        new("DIAL", "Quests & Dialogue", "Topics", "Quests & Dialogue"),
        new("INFO", "Quests & Dialogue", "Responses", "Quests & Dialogue"),
        new("SSCR", "Quests & Dialogue", "Start Scripts", "Quests & Dialogue"),
        new("CELL", "World Objects", "Cells", "World"),
        new("LAND", "World Objects", "Landscape", "World"),
        new("PGRD", "World Objects", "Path Grids", "World")
    ];

    private static readonly (string Name, int Count)[] ExpectedMorrowindDialogue =
    [
        ("Topics", 2),
        ("Responses", 5)
    ];

    private static readonly (string Name, int Count)[] ExpectedMorrowindWorld =
    [
        ("Path Grids", 3)
    ];

    private static readonly string[] MorrowindLeftOver =
    [
        "STAT"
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

        Assert.Equal(11, sourceTypes.Length);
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
        var byType = DaggerfallTypesAndUnknown();
        var questList = byType["DQST"];

        var groups = new Dictionary<string, (string Name, IList Records)[]>(StringComparer.Ordinal);
        foreach (var category in TreeCategories)
        {
            groups[category] = ClassicRecordCategories.TakeTreeGroups(Daggerfall, category, byType);
        }

        Assert.Equal(("Creatures", 11), Assert.Single(Project(groups["Characters"])));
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

        var groups = ClassicRecordCategories.TakeTreeGroups(Daggerfall, "Quests & Dialogue", byType);

        Assert.Equal(ExpectedBooksOnly, Project(groups));
        Assert.Empty(byType);
    }

    /// <summary>
    ///     Morrowind's six rows (design P3 section 3.4), in order, each in a category whose builder line calls
    ///     Synthesized (Quests &amp; Dialogue, World Objects, Graphics, Audio: EsmBrowserTreeBuilder.cs:99, :146,
    ///     :178, :189) and under an existing stats heading, chosen for a TES3 load whose game is Unknown, as a real
    ///     Morrowind plugin loaded before MW-GAME-IDENTITY. Near misses: a row in Characters or Game Data (the builder
    ///     never asks those categories, so the type would stay in Other Records), a wrong label, a missing type, the
    ///     table chosen by the game label (the first staging: a real plugin got no table).
    /// </summary>
    [Fact]
    public void Morrowind_PlacesItsSixUnpickedTypes()
    {
        Assert.Same(Tes3RecordCategories.Rows, ClassicRecordCategories.RowsFor(Tes3Load));
        Assert.Equal(ExpectedMorrowindRows, Tes3RecordCategories.Rows.ToArray());
        foreach (var row in Tes3RecordCategories.Rows)
        {
            Assert.Contains(row.TreeCategory, SynthesizedCategories);
            Assert.Contains(row.StatsCategory, StatsHeadings);
        }
    }

    /// <summary>
    ///     The tree takes Morrowind's topics, responses and path grids (a TES3 load has no generic CELL or LAND) and
    ///     leaves a type no table names. Near miss: the Daggerfall table applied to Morrowind, which takes nothing.
    /// </summary>
    [Fact]
    public void TakeTreeGroups_Morrowind_PlacesTopicsResponsesAndPathGrids()
    {
        var byType = ByType(("DIAL", 2), ("INFO", 5), ("PGRD", 3), ("STAT", 4));

        var dialogue = ClassicRecordCategories.TakeTreeGroups(Tes3Load, "Quests & Dialogue", byType);
        var world = ClassicRecordCategories.TakeTreeGroups(Tes3Load, "World Objects", byType);

        Assert.Equal(ExpectedMorrowindDialogue, Project(dialogue));
        Assert.Equal(ExpectedMorrowindWorld, Project(world));
        Assert.Equal(MorrowindLeftOver, byType.Keys.ToArray());
    }

    /// <summary>
    ///     A Morrowind response row names its topic: the typed response's topic FormID, then the topic's editor id.
    ///     Near misses: the response's own INAM id, a response whose topic is missing (left out, not empty), and any
    ///     collection that is not Morrowind's (empty).
    /// </summary>
    [Fact]
    public void TopicNamesByResponse_NamesEachResponsesTopic()
    {
        var records = new RecordCollection
        {
            IsTes3 = true,
            DialogTopics =
            [
                new DialogTopicRecord { FormId = 10, EditorId = "latest rumors" },
                new DialogTopicRecord { FormId = 11, EditorId = "Greeting 5" }
            ],
            Dialogues =
            [
                new DialogueRecord { FormId = 100, TopicFormId = 10, EditorId = "1234567890123456789" },
                new DialogueRecord { FormId = 101, TopicFormId = 11 },
                new DialogueRecord { FormId = 102, TopicFormId = 99 },
                new DialogueRecord { FormId = 103 }
            ]
        };

        var names = Tes3RecordCategories.TopicNamesByResponse(records);

        Assert.Equal(2, names.Count);
        Assert.Equal("latest rumors", names[100]);
        Assert.Equal("Greeting 5", names[101]);
        Assert.Empty(Tes3RecordCategories.TopicNamesByResponse(records with { IsTes3 = false }));
    }

    /// <summary>
    ///     A load of any other game, without TES3 framing, takes nothing (an Unknown game included: a plugin whose game
    ///     no header names). Near miss: Morrowind's table given to every Unknown load.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Dawnstar)]
    [InlineData(BethesdaGame.Arena)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Unknown)]
    public void TakeTreeGroups_OtherGamesTakeNothing(BethesdaGame game)
    {
        var byType = DaggerfallTypesAndUnknown();
        var records = new RecordCollection { Game = game };

        foreach (var category in TreeCategories)
        {
            Assert.Empty(ClassicRecordCategories.TakeTreeGroups(records, category, byType));
        }

        Assert.Equal(12, byType.Count);
        Assert.Empty(ClassicRecordCategories.RowsFor(records));
    }

    private static Dictionary<string, IList> DaggerfallTypesAndUnknown()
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
            ("DCRT", 11),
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
