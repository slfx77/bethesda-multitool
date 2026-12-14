using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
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
///     index and the CPU world preview are read from the cabinets without extracting anything. With that Morrowind.esm
///     added as Load Order adds it, the expansion's actors build from the installer's archives. The disc folder is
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

    /// <summary>
    ///     The expansion's actors as the Actors tab builds them once Load Order adds the Morrowind.esm the same disc
    ///     carries (Explore offers it as a load-order candidate; it is the expansion master's only MAST): the base
    ///     master is stamped at load index 1 and the unstamped expansion master merged over it, as SingleFileTab merges
    ///     a load order under a mounted primary. Every actor the expansion master defines is resolved by its id in the
    ///     merged records, composed and built from the installer mount's archives (AssetSourceDiscovery.FromInstaller:
    ///     Morrowind.bsa beside the expansion's own), with no refusal and no lost part; the first of its NPCs in record
    ///     order loads every texture it names through the Actors tab's service. The disc folder is unchanged.
    ///     <para>
    ///         An id both masters define (in the Steam masters 42 of Tribunal's 256 actors and 2 of Bloodmoon's
    ///         290) resolves to Morrowind.esm's definition: the highest FormID wins and the opened file is stamped
    ///         first, the app's rule and not the game's, which loads the expansion last (records-actors-dialogue.md).
    ///         For those ids this builds the base master's actor; it checks that every id builds, not which
    ///         definition the game shows.
    ///     </para>
    /// </summary>
    [Theory]
    [InlineData(Tribunal2002, 256)]
    [InlineData(Tribunal2003, 256)]
    [InlineData(Bloodmoon, 290)]
    public async Task AnExpansionCdsActorsBuildOverTheMorrowindEsmTheDiscCarries(string build, int actors)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", build, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage(build));
        var root = Path.GetDirectoryName(header)!;
        var before = DiscFiles(root);
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(header, token);
        var source = Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
        var master = Assert.Single(plan.MountedCandidates, member => member.Name == "Morrowind.esm");

        using var expansion = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(source.Identity, source.OpenRead,
            cancellationToken: token);
        using var morrowind = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(master.Identity, master.OpenRead,
            cancellationToken: token);
        var masters = expansion.RawResult.MountedPluginMasters;
        Assert.NotNull(masters);
        Assert.Equal("Morrowind.esm", Assert.Single(masters));
        var merged = Tes3LoadOrderNamespacer.Namespaced(morrowind.Records, 1).MergeWith(expansion.Records);
        var ids = expansion.Records.GenericRecords
            .Where(record => record.Tes3 is { Deleted: false, Actor: not null })
            .Select(record => record.EditorId ?? "").ToList();
        var discovery = AssetSourceDiscovery.FromInstaller(source);
        Assert.True(discovery.HasMeshes, "The installer mount offers no mesh source.");
        using var archives = MeshArchiveSet.Open(Assert.IsType<AssetSourcePlan>(discovery.MeshPlan));
        var problems = new List<string>();
        uint? firstNpc = null;
        foreach (var id in ids)
        {
            token.ThrowIfCancellationRequested();
            if (MorrowindActorComposer.ResolveActor(merged, id) is not { } formId)
            {
                problems.Add($"{id}: not resolved in the merged records");
                continue;
            }

            var actorPlan = MorrowindActorComposer.Compose(merged, formId);
            if (!actorPlan.IsCreature) { firstNpc ??= formId; }
            var built = MorrowindActorSceneBuilder.Build(actorPlan, archives);
            if (built.Scene is null)
            {
                problems.Add($"{id}: refused {built.Refusal} {built.RefusalSubject}");
            }

            problems.AddRange(built.Skips
                .Where(skip => skip.Kind is not MorrowindSceneSkipKind.LightNotPlaced)
                .Select(skip => $"{id}: {skip.Kind} {skip.Subject}"));
        }

        Assert.Equal(actors, ids.Count);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));

        using var service = NpcBrowserService.TryCreateMorrowind(merged, source.Identity, discovery,
            cancellationToken: token);
        Assert.NotNull(service);
        var npc = Assert.IsType<uint>(firstNpc);
        var scene = service.BuildViewerScene(npc, headOnly: false, noEquip: false, noWeapon: false,
            cancellationToken: token);
        Assert.NotNull(scene);
        Assert.Equal(BethesdaGame.Morrowind, scene.Game);
        Assert.Null(service.MorrowindRefusal(npc));
        using var textures = new NifTextureResolver(Assert.IsType<AssetSourcePlan>(discovery.TexturePlan));
        var named = scene.MeshParts.Select(part => part.Submesh.DiffuseTexturePath)
            .Where(path => !string.IsNullOrEmpty(path)).Select(path => path!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var missing = named.Where(path => !scene.GeneratedTextures.ContainsKey(NifTexturePathUtility.Normalize(path))
            && textures.GetTexture(path) is null).ToList();
        Assert.NotEmpty(named);
        Assert.True(missing.Count == 0, "Not loaded: " + string.Join("; ", missing.Take(10)));
        Assert.Equal(before, DiscFiles(root));
    }

    private static string[] DiscFiles(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Select(path => new FileInfo(path))
        .Select(file => $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}")
        .Order(StringComparer.Ordinal).ToArray();
}
