using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Maps and Actors routes of a PC install disc read in place (PC-DISC-PLUGIN-SOURCES, d1d3fec44): the master
///     is analyzed from the installer mount, the Maps view's exterior index and the CPU world preview read its LAND,
///     and the Actors tab's services take their meshes and textures from <see cref="AssetSourceDiscovery.FromInstaller" />,
///     as SingleFileTab.NpcBrowser does for a mounted plugin. Nothing is extracted and the disc folder is unchanged.
/// </summary>
/// <remarks>
///     One theory row per disc: its master is analyzed once for the row and released after it, so a run holds one
///     analysis at a time. The three Morrowind CDs and the two Oblivion discs carry these masters (MD5 of the files
///     <c>archive extract</c> wrote, December 14, 2026): the 2002-4-26 CD its own Morrowind.esm (79,821,084 bytes),
///     the 2003-9-10 and 2004-8-11 CDs the Steam release's (79,837,557 bytes), which holds the same 1,390 LAND,
///     2,675 NPC_ and 260 CREA records (counted by a separate record walker); their Morrowind.bsa is one file that
///     differs from both the 2002 CD's and Steam's. The 2006-5-4 DVD and Game of the Year Disc 1 carry one
///     Oblivion.esm (247,388,812 bytes, not Steam's).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class InstallerWorldAndActorsRetailTests
{
    private const string Morrowind2002 = "The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)";
    private const string Morrowind2003 = "The Elder Scrolls III - Morrowind (2003-9-10, PC - Final)";
    private const string Morrowind2004 = "The Elder Scrolls III - Morrowind (2004-8-11, PC - Final)";
    private const string Oblivion2006 = "The Elder Scrolls IV - Oblivion (2006-5-4, PC - Final)";
    private const string OblivionGoty =
        "The Elder Scrolls IV - Oblivion - Game of the Year Edition (2007-8-21, PC - Final)";

    /// <summary>
    ///     A Morrowind CD read in place. The Maps view indexes the Wilderness world's 1,390 land squares and the CPU
    ///     world preview draws a 4 x 4 cell square of them. Every actor of the master is counted and every tenth, in
    ///     record order, is built from the installer mount's meshes (building all 2,935 took 9 min 47 s on the 2002 CD;
    ///     the Steam master's MorrowindActorSceneRetailTests builds them all from an install). The ordinator and
    ///     Huleeya load every texture they name through the Actors tab's service.
    /// </summary>
    /// <param name="build">The corpus build holding the CD.</param>
    /// <returns>A task that completes when the CD was checked.</returns>
    [Theory]
    [InlineData(Morrowind2002)]
    [InlineData(Morrowind2003)]
    [InlineData(Morrowind2004)]
    public async Task AMorrowindCdDrawsItsLandAndBuildsItsActorsFromTheInstallerMount(string build)
    {
        var opened = await OpenAsync(build, "");
        var token = TestContext.Current.CancellationToken;

        AssertLandAndPreview(opened, -3, -3, 1, 1_390, "Wilderness", token);
        AssertEveryTenthMorrowindActorBuilds(opened, token);
        AssertMorrowindActorTextures(opened, "ordinator wander", 26, token);
        AssertMorrowindActorTextures(opened, "huleeya", 19, token);
        opened.AssertDiscUnchanged();
    }

    /// <summary>
    ///     An Oblivion disc read in place. The Maps view indexes 57 worlds' 28,489 land squares and the CPU world
    ///     preview draws a 4 x 4 cell square of Tamriel; the Actors tab's service lists 1,978 NPCs and 574 creatures
    ///     and builds Baurus with every texture he names loaded from the disc; and the Assets pane previews a model
    ///     stored in a BSA inside the cabinets (cathedralcloisterrec01.nif), its geometry complete and all 14 of its
    ///     textures loaded.
    /// </summary>
    /// <param name="build">The corpus build holding the disc.</param>
    /// <param name="set">The set's folder in the build; empty for the build's root.</param>
    /// <returns>A task that completes when the disc was checked.</returns>
    [Theory]
    [InlineData(Oblivion2006, "")]
    [InlineData(OblivionGoty, "Disc 1")]
    public async Task AnOblivionDiscDrawsItsLandBuildsBaurusAndPreviewsAModelFromItsCabinets(string build, string set)
    {
        var opened = await OpenAsync(build, set);
        var token = TestContext.Current.CancellationToken;

        AssertLandAndPreview(opened, 0, 0, 57, 28_489, "Tamriel", token);
        AssertBaurusBuilds(opened, token);
        await AssertTheAssetsPanePreviewsACabinetModelAsync(opened, token);
        opened.AssertDiscUnchanged();
    }

    private static void AssertLandAndPreview(Opened opened, int x, int y, int worldCount, int landCount,
        string largest, CancellationToken token)
    {
        var records = opened.Result.Records;
        var worlds = records.Worldspaces.Where(world => world.Cells.Count > 0).ToList();
        var index = WorldRenderCache.BuildExteriorCellIndex(worlds);
        var world = worlds.MaxBy(candidate => candidate.Cells.Count)!;

        var preview = WorldPreviewCommand.Render(records, world, x, y, 4, HeightmapColorScheme.Green, true, token);

        Assert.Equal((worldCount, landCount, largest, 16), (worlds.Count,
            index.Count(pair => pair.Value.Heightmap is not null), world.EditorId ?? "", preview.CellCount));
    }

    private static void AssertEveryTenthMorrowindActorBuilds(Opened opened, CancellationToken token)
    {
        var records = opened.Result.Records;
        var discovery = AssetSourceDiscovery.FromInstaller(opened.Source);
        Assert.True(discovery.HasMeshes, "The installer mount offers no mesh source.");
        using var archives = MeshArchiveSet.Open(Assert.IsType<AssetSourcePlan>(discovery.MeshPlan));
        var problems = new List<string>();
        var npcs = 0;
        var creatures = 0;
        var built = 0;
        var actors = records.GenericRecords.Where(record => record.Tes3 is { Deleted: false, Actor: not null }).ToList();
        for (var i = 0; i < actors.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var plan = MorrowindActorComposer.Compose(records, actors[i].FormId);
            if (plan.IsCreature) { creatures++; }
            else { npcs++; }

            if (i % 10 != 0) { continue; }

            built++;
            var build = MorrowindActorSceneBuilder.Build(plan, archives);

            if (build.Scene is null)
            {
                problems.Add($"{plan.ActorId}: refused {build.Refusal} {build.RefusalSubject}");
            }

            problems.AddRange(build.Skips
                .Where(skip => skip.Kind is not MorrowindSceneSkipKind.LightNotPlaced)
                .Select(skip => $"{plan.ActorId}: {skip.Kind} {skip.Subject}"));
        }

        Assert.Equal((2_675, 260, 294), (npcs, creatures, built));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
    }

    private static void AssertMorrowindActorTextures(Opened opened, string actorId, int textureCount,
        CancellationToken token)
    {
        var records = opened.Result.Records;
        var discovery = AssetSourceDiscovery.FromInstaller(opened.Source);
        using var service = NpcBrowserService.TryCreateMorrowind(records, opened.Source.Identity, discovery,
            cancellationToken: token);
        Assert.NotNull(service);
        var formId = Assert.IsType<uint>(MorrowindActorComposer.ResolveActor(records, actorId));

        var scene = service.BuildViewerScene(formId, headOnly: false, noEquip: false, noWeapon: false,
            cancellationToken: token);

        Assert.NotNull(scene);
        Assert.Equal(BethesdaGame.Morrowind, scene.Game);
        Assert.Null(service.MorrowindRefusal(formId));
        AssertTexturesLoad(actorId, scene, discovery, textureCount);
    }

    private static void AssertBaurusBuilds(Opened opened, CancellationToken token)
    {
        var bytes = Assert.IsType<byte[]>(opened.Result.RawResult.MountedPluginBytes);
        var scan = Assert.IsType<EsmRecordScanResult>(opened.Result.RawResult.EsmRecords);
        var discovery = AssetSourceDiscovery.FromInstaller(opened.Source);
        Assert.True(discovery.HasMeshes, "The installer mount offers no mesh source.");
        using var service = NpcBrowserService.TryCreateFromAnalyzedEsm(new ByteArrayMemoryAccessor(bytes),
            bytes.LongLength, scan, scan.BigEndianRecords > 0, opened.Source.Identity, discovery,
            cancellationToken: token, useExternalStrings: false);
        Assert.NotNull(service);
        var rows = service.GetNpcList();
        var baurus = Assert.Single(rows, row => string.Equals(row.EditorId, "Baurus", StringComparison.Ordinal));

        var scene = service.BuildViewerScene(baurus.FormId, headOnly: false, noEquip: false, noWeapon: false,
            cancellationToken: token);

        Assert.Equal((1_978, 574), (service.NpcCount, service.CreatureCount));
        Assert.NotNull(scene);
        Assert.Equal(BethesdaGame.Oblivion, scene.Game);
        AssertTexturesLoad("Baurus", scene, discovery, null);
    }

    private static async Task AssertTheAssetsPanePreviewsACabinetModelAsync(Opened opened, CancellationToken token)
    {
        const string model = @"meshes\architecture\cathedral\cathedralcloisterrec01.nif";
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(opened.Header, token),
            cancellationToken: token);
        var node = Assert.Single(Descendants(source.Session.Root),
            candidate => string.Equals(candidate.VirtualPath, model, StringComparison.OrdinalIgnoreCase));

        var prepared = AssetNifPreviewSource.Load(source.Session, node, token);

        var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
        Assert.True(prepared.ExternalGeometry.IsComplete);
        Assert.NotEmpty(scene.MeshParts);
        var plan = Assert.IsType<AssetSourcePlan>(scene.TexturePlan);
        using var textures = new NifTextureResolver(plan);
        var named = scene.MeshParts.Select(part => part.Submesh.DiffuseTexturePath)
            .Where(path => !string.IsNullOrEmpty(path)).Select(path => path!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal((14, 0), (named.Count, named.Count(path => textures.GetTexture(path) is null)));
    }

    private static IEnumerable<AssetNode> Descendants(AssetNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>
    ///     Every diffuse texture the scene names loads as the viewer loads it: a texture the scene generated in
    ///     memory (FaceGen face and body composites) from <see cref="BethesdaViewerScene.GeneratedTextures" />,
    ///     every other one through the source's texture plan (a count, when pinned).
    /// </summary>
    private static void AssertTexturesLoad(string actor, BethesdaViewerScene scene, BsaDiscoveryResult discovery,
        int? expectedCount)
    {
        using var textures = new NifTextureResolver(Assert.IsType<AssetSourcePlan>(discovery.TexturePlan));
        var named = scene.MeshParts.Select(part => part.Submesh.DiffuseTexturePath)
            .Where(path => !string.IsNullOrEmpty(path)).Select(path => path!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var missing = named.Where(path => !scene.GeneratedTextures.ContainsKey(NifTexturePathUtility.Normalize(path))
            && textures.GetTexture(path) is null).ToList();
        Assert.NotEmpty(named);
        Assert.True(missing.Count == 0, $"{actor}: not loaded: " + string.Join("; ", missing.Take(10)));
        if (expectedCount is { } count) { Assert.Equal((actor, count), (actor, named.Count)); }
    }

    private static async Task<Opened> OpenAsync(string build, string set)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", build, set, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage(Path.Combine(build, set)));
        return await Opened.CreateAsync(header);
    }

    /// <summary>One disc's mounted master, analyzed for one theory row.</summary>
    private sealed class Opened
    {
        private Opened(string header, InstallerPluginSource source, UnifiedAnalysisResult result, string root,
            string[] before)
        {
            Header = header;
            Source = source;
            Result = result;
            _root = root;
            _before = before;
        }

        private readonly string _root;
        private readonly string[] _before;

        internal string Header { get; }

        internal InstallerPluginSource Source { get; }

        internal UnifiedAnalysisResult Result { get; }

        internal static async Task<Opened> CreateAsync(string header)
        {
            var root = Path.GetDirectoryName(header)!;
            var before = DiscFiles(root);
            var plan = ExploreSourcePlanner.Create(header, CancellationToken.None);
            var source = Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
            var result = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(source.Identity, source.OpenRead);
            return new Opened(header, source, result, root, before);
        }

        internal void AssertDiscUnchanged() => Assert.Equal(_before, DiscFiles(_root));

        private static string[] DiscFiles(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .Select(file => $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}")
            .Order(StringComparer.Ordinal).ToArray();
    }
}
