using System.Collections;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Records tab's category rows of a Morrowind plugin FILE, loaded through the calls the tab makes for an .esm
///     (SingleFileTab.Analysis: EsmFileAnalyzer.AnalyzeWithArtifactsAsync, then SemanticFileLoader
///     .LoadFromAnalysisResult over the retained file buffer), then grouped as EsmBrowserTreeBuilder.BuildTree groups
///     the generic records and asks ClassicRecordCategories.TakeTreeGroups for the categories its Synthesized calls
///     name. The loaded collection is the one a real plugin gives: IsTes3 set and, since MW-GAME-IDENTITY, the game
///     Morrowind (Unknown before). The builder's own Pick calls (Books, Scripts and the other Morrowind types) are App
///     code no test compiles; they take BOOK and SCPT before Synthesized runs, so here those two stay in the by-type
///     map with the TES3 header.
/// </summary>
public sealed class Tes3RecordCategoriesLoadTests
{
    // The builder's categories whose line calls Synthesized, in its order.
    private static readonly string[] SynthesizedCategories =
    [
        "Quests & Dialogue",
        "World Objects",
        "Graphics",
        "Audio"
    ];

    private static readonly (string Name, int Count)[] ExpectedDialogue =
    [
        ("Topics", Tes3CategoryPlugin.Topics),
        ("Responses", Tes3CategoryPlugin.Responses),
        ("Start Scripts", Tes3CategoryPlugin.StartScripts)
    ];

    private static readonly (string Name, int Count)[] ExpectedWorld =
    [
        ("Cells", 1),
        ("Path Grids", Tes3CategoryPlugin.PathGrids)
    ];

    // What the table leaves: the two types the builder picks by signature, and the TES3 header (Other Records).
    private static readonly string[] ExpectedLeftOver =
    [
        "BOOK",
        "SCPT",
        "TES3"
    ];

    /// <summary>
    ///     Topics, Responses and Start Scripts under Quests &amp; Dialogue, Cells and Path Grids under World Objects, nothing in
    ///     Graphics or Audio, and the rest left for the builder. Fails on the code of b2ae0291c, whose builder asked
    ///     for the table by result.Game (then Unknown for the file: no group at all, DIAL, INFO, SSCR and PGRD left for
    ///     Other Records, as the look of build 28 showed); this test's entry point takes the collection, so on that
    ///     code it does not compile. Near misses: a row under the wrong category or label. The table chosen by the
    ///     game label no longer differs on this route (the file loads as Morrowind since MW-GAME-IDENTITY); the
    ///     hand-built IsTes3 collections of ClassicRecordCategoriesTests keep that near miss.
    /// </summary>
    [Fact]
    public async Task AMorrowindPluginFile_GroupsItsTableTypesInTheRecordTree()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = await Tes3CategoryPlugin.WriteAsync(directory.Path, cancellationToken);

        var artifacts = await EsmFileAnalyzer.AnalyzeWithArtifactsAsync(path, null, false, cancellationToken);
        var buffer = artifacts.FileBuffer;
        Assert.NotNull(buffer);
        using var loaded = SemanticFileLoader.LoadFromAnalysisResult(
            path,
            artifacts.Result,
            AnalysisFileType.EsmFile,
            new SemanticFileLoadOptions { FileType = AnalysisFileType.EsmFile },
            new ByteArrayMemoryAccessor(buffer),
            buffer.LongLength,
            cancellationToken);
        var records = loaded.Records;
        Assert.True(records.IsTes3);

        var byType = ByType(records);
        var groups = new Dictionary<string, (string Name, IList Records)[]>(StringComparer.Ordinal);
        foreach (var category in SynthesizedCategories)
        {
            groups[category] = ClassicRecordCategories.TakeTreeGroups(records, category, byType);
        }

        Assert.Same(Tes3RecordCategories.Rows, ClassicRecordCategories.RowsFor(records));
        Assert.Equal(ExpectedDialogue, Project(groups["Quests & Dialogue"]));
        Assert.Equal(ExpectedWorld, Project(groups["World Objects"]));
        Assert.Same(Assert.Single(records.Cells), Assert.Single(groups["World Objects"][0].Records.Cast<object>()));
        Assert.Empty(groups["Graphics"]);
        Assert.Empty(groups["Audio"]);
        Assert.Equal(ExpectedLeftOver, byType.Keys.Order(StringComparer.Ordinal).ToArray());

        // The Records tab builds its tree from a merge (SingleFileTab.Analysis: loadOrderRecords.MergeWith(
        // primaryResult)), the second plugin namespaced first (Tes3LoadOrderNamespacer). A merge or rebase that built
        // its new collection without IsTes3 would bring back the fault of b2ae0291c on every load order.
        var merged = Tes3LoadOrderNamespacer.Namespaced(records, 1).MergeWith(records);
        Assert.True(merged.IsTes3);
        Assert.Same(Tes3RecordCategories.Rows, ClassicRecordCategories.RowsFor(merged));
        var mergedByType = ByType(merged);
        var mergedDialogue = ClassicRecordCategories.TakeTreeGroups(merged, "Quests & Dialogue", mergedByType);
        var mergedWorld = ClassicRecordCategories.TakeTreeGroups(merged, "World Objects", mergedByType);
        Assert.Equal(ExpectedDialogue.Select(row => row.Name), mergedDialogue.Select(group => group.Name));
        Assert.Equal(ExpectedWorld.Select(row => row.Name), mergedWorld.Select(group => group.Name));
        Assert.Equal(Count(merged, "DIAL"), mergedDialogue[0].Records.Count);
        Assert.Equal(Count(merged, "INFO"), mergedDialogue[1].Records.Count);
        Assert.Equal(Count(merged, "SSCR"), mergedDialogue[2].Records.Count);
        Assert.Same(merged.Cells, mergedWorld[0].Records);
        Assert.Equal(Count(merged, "PGRD"), mergedWorld[1].Records.Count);
        Assert.Equal(ExpectedLeftOver, mergedByType.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    private static int Count(RecordCollection records, string signature)
    {
        return records.GenericRecords.Count(record => string.Equals(record.RecordType, signature,
            StringComparison.Ordinal));
    }

    /// <summary>The generic records by signature, as EsmBrowserTreeBuilder.BuildTree groups them.</summary>
    private static Dictionary<string, IList> ByType(RecordCollection records)
    {
        return records.GenericRecords
            .GroupBy(r => r.RecordType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IList)g.ToList(), StringComparer.Ordinal);
    }

    private static (string Name, int Count)[] Project((string Name, IList Records)[] groups)
    {
        return [.. groups.Select(g => (g.Name, g.Records.Count))];
    }
}
