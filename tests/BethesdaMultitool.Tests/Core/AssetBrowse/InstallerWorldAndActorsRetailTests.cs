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
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class InstallerWorldAndActorsRetailTests
{
    private const string Morrowind = "The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)";
    private const string Oblivion = "The Elder Scrolls IV - Oblivion (2006-5-4, PC - Final)";

    private static readonly Dictionary<string, Task<Opened>> Cache = new(StringComparer.Ordinal);
    private static readonly Lock CacheGate = new();

    /// <summary>
    ///     Every actor of the 2002 CD's master is counted and every tenth, in record order, is built from the installer
    ///     mount's meshes (building all 2,935 took 9 min 47 s; the Steam master's MorrowindActorSceneRetailTests builds
    ///     them all from an install).
    /// </summary>
    [Fact]
    public async Task EveryTenthMorrowindActorOnThe2002CdBuildsFromTheInstallerMount()
    {
        var opened = await OpenAsync(Morrowind);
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
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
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
        opened.AssertDiscUnchanged();
    }

    [Theory]
    [InlineData("ordinator wander", 26)]
    [InlineData("huleeya", 19)]
    public async Task AMorrowindActorFromThe2002CdLoadsEveryTextureItNames(string actorId, int textureCount)
    {
        var opened = await OpenAsync(Morrowind);
        var records = opened.Result.Records;
        var token = TestContext.Current.CancellationToken;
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
        AssertTexturesLoad(scene, discovery, textureCount);
        opened.AssertDiscUnchanged();
    }

    [Fact]
    public async Task AnOblivionActorOnThe2006DvdBuildsWithItsTexturesThroughTheActorsTabsRoute()
    {
        var opened = await OpenAsync(Oblivion);
        var token = TestContext.Current.CancellationToken;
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
        AssertTexturesLoad(scene, discovery, null);
        opened.AssertDiscUnchanged();
    }

    [Theory]
    [InlineData(Morrowind, -3, -3, 1, 1_390, "Wilderness")]
    [InlineData(Oblivion, 0, 0, 57, 28_489, "Tamriel")]
    public async Task TheMapsViewReadsTheDiscsLandAndTheWorldPreviewDrawsIt(string build, int x, int y, int worldCount,
        int landCount, string largest)
    {
        var opened = await OpenAsync(build);
        var records = opened.Result.Records;
        var token = TestContext.Current.CancellationToken;
        var worlds = records.Worldspaces.Where(world => world.Cells.Count > 0).ToList();
        var index = WorldRenderCache.BuildExteriorCellIndex(worlds);
        var world = worlds.MaxBy(candidate => candidate.Cells.Count)!;

        var preview = WorldPreviewCommand.Render(records, world, x, y, 4, HeightmapColorScheme.Green, true, token);

        Assert.Equal((worldCount, landCount, largest, 16), (worlds.Count,
            index.Count(pair => pair.Value.Heightmap is not null), world.EditorId ?? "", preview.CellCount));
        opened.AssertDiscUnchanged();
    }

    [Fact]
    public async Task TheAssetsPanePreviewsAModelFromInsideThe2006DvdsCabinets()
    {
        var opened = await OpenAsync(Oblivion);
        var token = TestContext.Current.CancellationToken;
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
        opened.AssertDiscUnchanged();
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
    private static void AssertTexturesLoad(BethesdaViewerScene scene, BsaDiscoveryResult discovery, int? expectedCount)
    {
        using var textures = new NifTextureResolver(Assert.IsType<AssetSourcePlan>(discovery.TexturePlan));
        var named = scene.MeshParts.Select(part => part.Submesh.DiffuseTexturePath)
            .Where(path => !string.IsNullOrEmpty(path)).Select(path => path!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var missing = named.Where(path => !scene.GeneratedTextures.ContainsKey(NifTexturePathUtility.Normalize(path))
            && textures.GetTexture(path) is null).ToList();
        Assert.NotEmpty(named);
        Assert.True(missing.Count == 0, "Not loaded: " + string.Join("; ", missing.Take(10)));
        if (expectedCount is { } count) { Assert.Equal(count, named.Count); }
    }

    private static Task<Opened> OpenAsync(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", build, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage(build));
        lock (CacheGate)
        {
            if (!Cache.TryGetValue(build, out var task))
            {
                task = Opened.CreateAsync(header);
                Cache[build] = task;
            }

            return task;
        }
    }

    /// <summary>One disc's mounted master, analyzed once for the class (the cache owns it; never disposed).</summary>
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
