using System.Collections;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Morrowind's categories on the installed Morrowind.esm, loaded through the real loader (RealAssetEsmCache, the
///     SemanticFileLoader.LoadAsync route of <c>stats</c>; the Records tab's route builds the same collection, IsTes3
///     set and the game Morrowind since MW-GAME-IDENTITY, Unknown before). The counts are those <c>stats</c> printed
///     on build 28 (TestOutput/matrix-plan-20261116/BROWSER-TREES-MW/measure/stats-morrowind-b28.txt): DIAL 2,358,
///     INFO 23,693, PGRD 1,194, and no SSCR line under any heading although that output lists every generic type, so
///     the file holds no start script. The tree's Other Records was 27,246 there: these three types and the TES3
///     header.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3RecordCategoriesRetailTests
{
    private const string Dialogue = "Quests & Dialogue";
    private const int TopicCount = 2358;
    private const int ResponseCount = 23693;
    private const int PathGridCount = 1194;
    private const int TribunalStartScripts = 3;

    private static readonly string[] TribunalStartScriptIds =
    [
        "TribunalMain",
        "MarkTRStartScript",
        "TribFabAttackCheck"
    ];

    private static readonly string[] SynthesizedCategories =
    [
        Dialogue,
        "World Objects",
        "Graphics",
        "Audio"
    ];

    private static readonly (string Name, int Count)[] ExpectedDialogue =
    [
        ("Topics", TopicCount),
        ("Responses", ResponseCount)
    ];

    private static readonly (string Name, int Count)[] ExpectedWorld =
    [
        ("Path Grids", PathGridCount)
    ];

    /// <summary>
    ///     <c>stats</c>: DIAL and INFO once each under Quests &amp; Dialogue, PGRD once under World, right after a
    ///     World line, no SSCR line, every type once, Quests &amp; Dialogue and Other each one block. Build 28 printed
    ///     DIAL and INFO twice and PGRD under Other. "World" is not asserted as one block: the typed map marker line
    ///     ("Markers", 82 synthesized markers) prints after Graphics &amp; Audio for every game that has markers, so
    ///     World opens twice on this file whatever the table does (PACKAGE.md, the decision it asks for).
    /// </summary>
    [Fact]
    public async Task Stats_PrintsTopicsResponsesAndPathGridsOnceUnderTheirHeadings()
    {
        var records = await MasterAsync();

        var printed = StatsCommand.BuildCategories(records);

        var topics = Assert.Single(printed, line => line.Type == "DIAL");
        Assert.Equal((Dialogue, TopicCount), (topics.Category, topics.Count));
        var responses = Assert.Single(printed, line => line.Type == "INFO");
        Assert.Equal((Dialogue, ResponseCount), (responses.Category, responses.Count));
        var pathGrids = Assert.Single(printed, line => line.Type == "PGRD");
        Assert.Equal(("World", PathGridCount), (pathGrids.Category, pathGrids.Count));
        Assert.Equal("World", printed[printed.IndexOf(pathGrids) - 1].Category);
        Assert.DoesNotContain(records.GenericRecords, record => record.RecordType == "SSCR");
        Assert.DoesNotContain(printed, line => line.Type == "SSCR");
        Assert.Equal(printed.Count, printed.Select(line => line.Type).Distinct(StringComparer.Ordinal).Count());

        var headings = printed
            .Where((line, index) => index == 0 ||
                                    !string.Equals(printed[index - 1].Category, line.Category,
                                        StringComparison.Ordinal))
            .Select(line => line.Category)
            .ToList();
        Assert.Single(headings, heading => heading == Dialogue);
        Assert.Single(headings, heading => heading == "Other");
    }

    /// <summary>
    ///     The record tree: Topics and Responses under Quests &amp; Dialogue, Path Grids under World Objects, nothing
    ///     in Graphics or Audio, and the builder's by-type map, which ends as Other Records once its Pick calls have
    ///     run, smaller by exactly those 27,245 records. Build 28 showed none of the three groups.
    /// </summary>
    [Fact]
    public async Task Tree_TakesTopicsResponsesAndPathGridsOutOfOtherRecords()
    {
        var records = await MasterAsync();
        var byType = records.GenericRecords
            .GroupBy(r => r.RecordType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IList)g.ToList(), StringComparer.Ordinal);
        var before = byType.Values.Sum(list => list.Count);

        var groups = new Dictionary<string, (string Name, IList Records)[]>(StringComparer.Ordinal);
        foreach (var category in SynthesizedCategories)
        {
            groups[category] = ClassicRecordCategories.TakeTreeGroups(records, category, byType);
        }

        Assert.Equal(ExpectedDialogue, Project(groups[Dialogue]));
        Assert.Equal(ExpectedWorld, Project(groups["World Objects"]));
        Assert.Empty(groups["Graphics"]);
        Assert.Empty(groups["Audio"]);
        Assert.Equal(before - TopicCount - ResponseCount - PathGridCount, byType.Values.Sum(list => list.Count));
        Assert.False(byType.ContainsKey("SSCR"));
    }

    /// <summary>
    ///     Start scripts on a real file: Tribunal.esm beside the installed Morrowind.esm holds three SSCR records
    ///     (TribunalMain, MarkTRStartScript, TribFabAttackCheck; measured by the main session with `list -t SSCR`,
    ///     TestOutput/matrix-plan-20261116/BROWSER-TREES-MW/measure/list-sscr-Tribunal.txt). <c>stats</c> lists SSCR
    ///     once, under Quests &amp; Dialogue, and the tree's Quests &amp; Dialogue groups hold ("Start Scripts", 3).
    ///     Fails on b2ae0291c's code: Tribunal.esm then loaded with an Unknown game, so SSCR stayed under Other and the
    ///     tree had no Start Scripts row. Loaded through RealAssetEsmCache, which takes any plugin path.
    /// </summary>
    [Fact]
    public async Task Tribunal_PlacesItsStartScriptsUnderQuestsAndDialogue()
    {
        var master = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var tribunal = Path.Combine(Path.GetDirectoryName(master)!, "Tribunal.esm");
        Assert.SkipWhen(!File.Exists(tribunal), RealAssetPaths.SkipMessage("Tribunal.esm"));

        var result = await RealAssetEsmCache.LoadAsync(tribunal, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.True(records.IsTes3);

        Assert.Equal(TribunalStartScriptIds,
            records.GenericRecords
                .Where(record => record.RecordType == "SSCR")
                .Select(record => record.EditorId ?? ""));

        var printed = StatsCommand.BuildCategories(records);
        var startScripts = Assert.Single(printed, line => line.Type == "SSCR");
        Assert.Equal((Dialogue, TribunalStartScripts), (startScripts.Category, startScripts.Count));

        var byType = records.GenericRecords
            .GroupBy(r => r.RecordType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IList)g.ToList(), StringComparer.Ordinal);
        var dialogue = Project(ClassicRecordCategories.TakeTreeGroups(records, Dialogue, byType));
        Assert.Contains(("Start Scripts", TribunalStartScripts), dialogue);
    }

    private static async Task<RecordCollection> MasterAsync()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        Assert.True(result.Records.IsTes3);
        return result.Records;
    }

    private static (string Name, int Count)[] Project((string Name, IList Records)[] groups)
    {
        return [.. groups.Select(g => (g.Name, g.Records.Count))];
    }
}
