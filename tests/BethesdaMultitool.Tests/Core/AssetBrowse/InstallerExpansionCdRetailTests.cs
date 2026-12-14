using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A Morrowind expansion CD read in place, as Explore opens it: the planner picks the expansion's own master
///     (Tribunal.esm, Bloodmoon.esm) over the Morrowind.esm the disc also carries, which stays a load-order candidate
///     (InstallerExploreSourcePlannerTests pins that rule on a synthetic disc). Its records, its dialogue topics and
///     their lines, and, where the expansion adds exterior land (Bloodmoon's Solstheim), the Maps view's exterior
///     index and the CPU world preview are read from the cabinets without extracting anything; the disc folder is
///     unchanged afterwards.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class InstallerExpansionCdRetailTests
{
    private const string Tribunal2002 = "The Elder Scrolls III - Tribunal (2002-10-30, PC - Final)";
    private const string Tribunal2003 = "The Elder Scrolls III - Tribunal (2003-9-12, PC - Final)";
    private const string Bloodmoon = "The Elder Scrolls III - Bloodmoon (2003-5-1, PC - Final)";

    /// <summary>
    ///     Pins, per disc: the counts of topics, lines, cells and actors; the first line with text (its topic and the
    ///     start of its text: an expansion master re-saves base topics, so it is a Morrowind journal name); the worlds
    ///     with cells and their heightmapped land squares; and the authored (not engine-default) cells the world
    ///     preview draws around the first land square in grid order. Measured 2026-12-14: both Tribunal CDs read the
    ///     same, with no land of their own (Mournhold is interiors); Bloodmoon adds Solstheim's 150 land squares.
    /// </summary>
    [Theory]
    [InlineData(Tribunal2002, "Tribunal.esm", 893, 6_757, 121, 256, "A1_6_AddhiranirrInformant", "Addhiranirr Informant", 1, 0, 0)]
    [InlineData(Tribunal2003, "Tribunal.esm", 893, 6_757, 121, 256, "A1_6_AddhiranirrInformant", "Addhiranirr Informant", 1, 0, 0)]
    [InlineData(Bloodmoon, "Bloodmoon.esm", 860, 6_497, 276, 290, "A1_6_AddhiranirrInformant", "Addhiranirr Informant", 1, 150, 16)]
    public async Task AnExpansionCdReadsItsOwnMastersRecordsDialogueAndLandInPlace(string build, string plugin,
        int topics, int lines, int cells, int actors, string firstTopic, string firstText, int worlds, int land,
        int authored)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", build, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage(build));
        var root = Path.GetDirectoryName(header)!;
        var before = DiscFiles(root);
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(header, token);
        var source = Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
        Assert.Equal(plugin, source.Name);
        Assert.Contains(plan.MountedCandidates, member => member.Name == "Morrowind.esm");
        Assert.False(File.Exists(source.Identity));

        using var result = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(source.Identity, source.OpenRead,
            cancellationToken: token);
        var records = result.Records;
        var spoken = records.Dialogues.First(line => line.Responses.Any(response => !string.IsNullOrWhiteSpace(response.Text)));
        var topic = records.DialogTopics.First(dial => (uint?)dial.FormId == spoken.TopicFormId);
        var text = spoken.Responses.First(response => !string.IsNullOrWhiteSpace(response.Text)).Text!;
        var withCells = records.Worldspaces.Where(world => world.Cells.Count > 0).ToList();
        var squares = WorldRenderCache.BuildExteriorCellIndex(withCells)
            .Where(pair => pair.Value.Heightmap is not null).Select(pair => pair.Key)
            .OrderBy(key => key.X).ThenBy(key => key.Y).ToList();
        var drawn = 0;
        if (squares.Count > 0)
        {
            var first = squares[0];
            var world = withCells.First(candidate => candidate.FormId == first.World);
            var preview = WorldPreviewCommand.Render(records, world, first.X, first.Y, 4, HeightmapColorScheme.Green,
                true, token);
            drawn = preview.CellCount - preview.DefaultPlaneCount;
        }

        Assert.Equal((topics, lines, cells, actors, firstTopic, firstText, worlds, land, authored),
            (records.DialogTopics.Count, records.Dialogues.Count, records.Cells.Count,
                records.GenericRecords.Count(record => record.Tes3 is { Deleted: false, Actor: not null }),
                topic.EditorId ?? "", text.Length > 32 ? text[..32] : text, withCells.Count, squares.Count, drawn));
        Assert.Equal(before, DiscFiles(root));
    }

    private static string[] DiscFiles(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Select(path => new FileInfo(path))
        .Select(file => $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}")
        .Order(StringComparer.Ordinal).ToArray();
}
